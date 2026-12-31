using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Xml;

namespace MBHelper
{
    /// <summary>
    /// 风扇曲线与闭环写入（先探测、后写入）。
    /// 读：Bios.GetFanRpm(0x0802) 已验证；写：FAN_SET 未验证，候选 0x0302/0x0402/0x0702/0x0902。
    /// 铁律：Probe() 没命中（且 settings.ini 里没有已验证的 FanWriteCmd）时 Apply() 一律拒绝写入。
    /// 曲线数据源：荣耀 HunterCampSmartFan.xml，或 settings.ini 的 FanCurve（"70:1600,75:2200,..."）。
    /// </summary>
    static class FanControl
    {
        /// <summary>曲线点：温度（℃）+ 转速（RPM，与 Bios.GetFanRpm 同单位）。</summary>
        public struct Point
        {
            public int Temp;
            public int Rpm;
        }

        public const string HonorXml = @"C:\Program Files\HONOR\HunterCamp\Xml\HunterCampSmartFan.xml";
        public const string ConfigKeyCurve = "FanCurve";
        public const string ConfigKeyWriteCmd = "FanWriteCmd";
        public const string ConfigKeyEnabled = "FanCurveEnabled";

        static readonly uint[] Candidates = new uint[] { 0x00000302, 0x00000402, 0x00000702, 0x00000902 };

        // ---- 闭环状态 ----
        static Timer timer;
        static List<Point> curve;
        static int lastTarget = -1;
        static DateTime lastWrite = DateTime.MinValue;
        static int strikes;
        static bool running;
        static int floorRpm = 1200;
        static int ceilRpm = 5600;
        static uint probedCmd = 0;

        public static string LastError = null;

        /// <summary>已验证的风扇写命令字（0 = 未验证）。</summary>
        public static uint ProbedCmd { get { return probedCmd; } }

        public static bool IsRunning() { return running; }

        // ================= 曲线工具 =================

        /// <summary>用 "温度:转速" 文本解析曲线（逗号、分号或换行分隔均可），按温度升序。</summary>
        public static List<Point> FromConfig(string text)
        {
            var list = new List<Point>();
            if (string.IsNullOrEmpty(text)) return list;
            string norm = text.Replace("\r", ",").Replace("\n", ",").Replace(";", ",").Replace(" ", "");
            string[] parts = norm.Split(',');
            for (int i = 0; i < parts.Length; i++)
            {
                string[] kv = parts[i].Split(':');
                if (kv.Length != 2) continue;
                int t, r;
                if (!int.TryParse(kv[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out t)) continue;
                if (!int.TryParse(kv[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out r)) continue;
                Point p = new Point();
                p.Temp = t;
                p.Rpm = r;
                list.Add(p);
            }
            list.Sort(delegate (Point a, Point b) { return a.Temp.CompareTo(b.Temp); });
            return list;
        }

        /// <summary>曲线序列化回 "70:1600,75:2200" 形式（settings.ini / 导出文件共用）。</summary>
        public static string ToConfig(List<Point> pts)
        {
            if (pts == null || pts.Count == 0) return "";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < pts.Count; i++)
            {
                if (sb.Length > 0) sb.Append(',');
                sb.Append(pts[i].Temp).Append(':').Append(pts[i].Rpm);
            }
            return sb.ToString();
        }

        /// <summary>读取荣耀出厂曲线（HunterCampSmartFan.xml）。fanIndex 0 = CPU，1 = GPU。</summary>
        public static List<Point> LoadHonor(int fanIndex, out string info)
        {
            var points = new List<Point>();
            info = "";
            try
            {
                if (!File.Exists(HonorXml))
                {
                    info = "未安装 HunterCamp";
                    return points;
                }
                var doc = new XmlDocument();
                doc.Load(HonorXml);
                XmlElement root = doc.DocumentElement;
                XmlElement smart = root.SelectSingleNode("SmartFan") as XmlElement;
                if (smart != null)
                    info = string.Format("IsEnable={0} CustomFanEnable={1} FanLevelLast={2}",
                        smart.GetAttribute("IsEnable"), smart.GetAttribute("CustomFanEnable"), smart.GetAttribute("FanLevelLast"));
                string tempAttr = fanIndex == 0 ? "CpuDts" : "GpuVrNtc";
                string fanAttr = fanIndex == 0 ? "CpuFan" : "GpuFan";
                foreach (XmlNode node in root.SelectNodes("*[starts-with(name(), 'Point')]"))
                {
                    var e = node as XmlElement;
                    if (e == null) continue;
                    string ts = e.GetAttribute(tempAttr);
                    string fs = e.GetAttribute(fanAttr);
                    if (ts.Length == 0 || fs.Length == 0) continue;
                    int t, r;
                    if (!int.TryParse(ts, NumberStyles.Integer, CultureInfo.InvariantCulture, out t)) continue;
                    if (!int.TryParse(fs, NumberStyles.Integer, CultureInfo.InvariantCulture, out r)) continue;
                    Point p = new Point();
                    p.Temp = t;
                    p.Rpm = r;
                    points.Add(p);
                }
                points.Sort(delegate (Point a, Point b) { return a.Temp.CompareTo(b.Temp); });
                if (points.Count < 2) info = "荣耀曲线点数不足";
                return points;
            }
            catch (Exception ex)
            {
                Log.Write("FanControl.LoadHonor: " + ex.Message);
                info = ex.Message;
                return new List<Point>();
            }
        }

        /// <summary>线性插值、两端平直（与荣耀曲线的形状一致）。空曲线返回 -1。</summary>
        public static int Target(List<Point> pts, int temp)
        {
            if (pts == null || pts.Count == 0) return -1;
            if (temp <= pts[0].Temp) return pts[0].Rpm;
            for (int i = 1; i < pts.Count; i++)
            {
                if (temp <= pts[i].Temp)
                {
                    Point a = pts[i - 1];
                    Point b = pts[i];
                    int span = b.Temp - a.Temp;
                    if (span <= 0) return b.Rpm;
                    return a.Rpm + (int)((b.Rpm - a.Rpm) * (double)(temp - a.Temp) / span);
                }
            }
            return pts[pts.Count - 1].Rpm;
        }

        /// <summary>当前生效的曲线：settings.ini 的 FanCurve 优先，没有则用荣耀曲线。</summary>
        public static List<Point> CurrentCurve()
        {
            try
            {
                List<Point> pts = FromConfig(Config.Load().Get(ConfigKeyCurve));
                if (pts.Count >= 2) return pts;
            }
            catch (Exception ex) { Log.Write("FanControl.CurrentCurve config: " + ex.Message); }
            string info;
            List<Point> honor = LoadHonor(0, out info);
            if (honor.Count >= 2) return honor;
            return new List<Point>();
        }

        // ================= 写入探针（必须先跑） =================

        /// <summary>
        /// 探测风扇写命令：对 0x0302/0x0402/0x0702/0x0902 逐个发「保持原转速」，
        /// 未变再抬到 2200 回读，转速随目标移动即命中，命中后立刻回写原值，并把命令字存进 FanWriteCmd。
        /// </summary>
        public static bool Probe(out string error)
        {
            uint hit;
            return Probe(out hit, out error);
        }

        /// <summary>同 Probe(out error)，额外返回命中的命令字。</summary>
        public static bool Probe(out uint workingCmd, out string error)
        {
            workingCmd = 0;
            error = null;
            int before;
            try { before = Bios.GetFanRpm(0); }
            catch (Exception ex)
            {
                error = "读取风扇转速异常: " + ex.Message;
                Log.Write("FanControl.Probe: " + ex.Message);
                return false;
            }
            if (before <= 0)
            {
                error = "读取风扇转速失败（0x0802 无响应）";
                Log.Write("FanControl.Probe: " + error);
                return false;
            }

            for (int ci = 0; ci < Candidates.Length; ci++)
            {
                uint cmd = Candidates[ci];
                bool hit = false;
                try
                {
                    // 第 1 步：以 16 位形态写回原值，命令存在则无害
                    if (!StatusOk(Bios.RawQuery(cmd, before & 0xFF, (before >> 8) & 0xFF)))
                    {
                        Log.Write("FanControl.Probe: {0:X4} status rejected", cmd);
                        continue;
                    }
                    Thread.Sleep(300);
                    int mid = Bios.GetFanRpm(0);
                    if (mid == before)
                    {
                        // 第 2 步：抬到 2200 RPM，看 EC 是否跟随
                        if (StatusOk(Bios.RawQuery(cmd, 2200 & 0xFF, (2200 >> 8) & 0xFF)))
                        {
                            Thread.Sleep(1000);
                            int after = Bios.GetFanRpm(0);
                            if (after > before + 200)
                            {
                                hit = true;
                                Log.Write("FanControl.Probe: {0:X4} HIT {1} -> {2} RPM", cmd, before, after);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("FanControl.Probe {0:X4}: {1}", cmd, ex.Message);
                }
                // 无论命中与否都尽量恢复原转速
                try { Bios.RawQuery(cmd, before & 0xFF, (before >> 8) & 0xFF); }
                catch (Exception ex) { Log.Write("FanControl.Probe restore: " + ex.Message); }

                if (hit)
                {
                    workingCmd = cmd;
                    probedCmd = cmd;
                    try
                    {
                        Config cfg = Config.Load();
                        cfg.Set(ConfigKeyWriteCmd, cmd.ToString("X4"));
                    }
                    catch (Exception ex) { Log.Write("FanControl.Probe save: " + ex.Message); }
                    return true;
                }
            }
            error = "候选命令字 0x0302/0x0402/0x0702/0x0902 均未改变转速";
            Log.Write("FanControl.Probe: " + error);
            return false;
        }

        static bool StatusOk(byte[] r)
        {
            return r != null && r.Length > 0 && r[0] == 0;
        }

        /// <summary>写命令是否可用：内存里的已验证命令 → settings.ini 的 FanWriteCmd → 拒绝。</summary>
        public static bool WriteSupported(out string why)
        {
            why = null;
            if (probedCmd != 0) return true;
            try
            {
                string saved = Config.Load().Get(ConfigKeyWriteCmd);
                uint cmd;
                if (!string.IsNullOrEmpty(saved) &&
                    uint.TryParse(saved.Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out cmd) && cmd != 0)
                {
                    probedCmd = cmd;
                    Log.Write("FanControl: 使用已验证命令字 {0:X4}", cmd);
                    return true;
                }
            }
            catch (Exception ex) { Log.Write("FanControl.WriteSupported: " + ex.Message); }
            why = "风扇写命令未验证（先跑 MBHelper.exe --diag-fan 探测）";
            return false;
        }

        // ================= 写入 =================

        /// <summary>写风扇转速（16 位形态）并回读校验；未经探测成功一律拒绝。</summary>
        public static bool Apply(int fanIndex, int rpm, out string error)
        {
            error = null;
            string why;
            if (!WriteSupported(out why))
            {
                error = why;
                Log.Write("FanControl.Apply refused: " + why);
                return false;
            }
            if (fanIndex < 0 || fanIndex > 1) { error = "风扇序号越界: " + fanIndex; return false; }
            if (rpm < 0 || rpm > 0xFFFF) { error = "转速越界: " + rpm; return false; }
            try
            {
                byte[] r = Bios.RawQuery(probedCmd, rpm & 0xFF, (rpm >> 8) & 0xFF);
                if (!StatusOk(r)) { error = "状态字节非 0"; Log.Write("FanControl.Apply: " + error); return false; }
                Thread.Sleep(300);
                int now = Bios.GetFanRpm(fanIndex);
                if (now > 0 && Math.Abs(now - rpm) > 400)
                {
                    error = string.Format("回读不符: 目标 {0} / 实际 {1}", rpm, now);
                    Log.Write("FanControl.Apply: " + error);
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = "写风扇异常: " + ex.Message;
                Log.Write("FanControl.Apply: " + ex.Message);
                return false;
            }
        }

        /// <summary>按曲线与给定温度算目标转速并写入（先 clamp 到曲线首末点）。</summary>
        public static bool ApplyAt(int fanIndex, int temp, out string error)
        {
            error = null;
            string why;
            if (!WriteSupported(out why)) { error = why; return false; }
            List<Point> pts = CurrentCurve();
            if (pts.Count < 2) { error = "没有可用曲线"; return false; }
            int target = Target(pts, temp);
            if (target < 0) { error = "曲线无法算出目标转速"; return false; }
            int lo = pts[0].Rpm, hi = pts[pts.Count - 1].Rpm;
            if (target < lo) target = lo;
            if (target > hi) target = hi;
            return Apply(fanIndex, target, out error);
        }

        // ================= 曲线文件（--fan-curve dump|apply FILE） =================

        /// <summary>把当前曲线导出到文件（每行 "温度:转速"，最后一行是紧凑的 settings.ini 形式）。</summary>
        public static bool DumpCurve(string path, out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(path)) { error = "缺少导出文件路径"; return false; }
                List<Point> pts = CurrentCurve();
                if (pts.Count == 0) { error = "没有可用曲线（荣耀 XML 与 FanCurve 均为空）"; return false; }
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("# fanIndex 0 = CPU / 1 = GPU; 单位: 温度℃ : 转速RPM");
                for (int i = 0; i < pts.Count; i++)
                    sb.AppendLine(pts[i].Temp + ":" + pts[i].Rpm);
                sb.AppendLine("# config=" + ToConfig(pts));
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(true));
                Log.Write("FanControl.DumpCurve: {0} 点 -> {1}", pts.Count, path);
                return true;
            }
            catch (Exception ex)
            {
                error = "导出曲线失败: " + ex.Message;
                Log.Write("FanControl.DumpCurve: " + ex.Message);
                return false;
            }
        }

        /// <summary>从文件读入曲线，校验后立即按当前 CPU 温度下发一次，并写入 settings.ini 的 FanCurve。</summary>
        public static bool ApplyCurve(string path, out string error)
        {
            error = null;
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) { error = "曲线文件不存在: " + path; return false; }
                string[] rawLines = File.ReadAllLines(path);
                var cleaned = new System.Text.StringBuilder();
                for (int i = 0; i < rawLines.Length; i++)
                {
                    string line = rawLines[i].Trim();
                    if (line.Length == 0 || line[0] == '#') continue;
                    if (cleaned.Length > 0) cleaned.Append(',');
                    cleaned.Append(line);
                }
                List<Point> pts = FromConfig(cleaned.ToString());
                if (pts.Count < 2) { error = "曲线至少需要 2 个点（温度:转速）"; return false; }
                for (int i = 0; i < pts.Count; i++)
                {
                    if (pts[i].Temp < 0 || pts[i].Temp > 120) { error = "温度越界: " + pts[i].Temp; return false; }
                    if (pts[i].Rpm < 0 || pts[i].Rpm > 0xFFFF) { error = "转速越界: " + pts[i].Rpm; return false; }
                }
                string why;
                if (!WriteSupported(out why))
                {
                    error = why;      // 没探测过写命令：拒绝，不落配置
                    return false;
                }
                Config cfg = Config.Load();
                cfg.Set(ConfigKeyCurve, ToConfig(pts));
                curve = pts;
                int temp = Sensors.Cpu();
                if (temp <= 0) { error = "读不到 CPU 温度，曲线已保存但未下发"; return false; }
                int target = Target(pts, temp);
                if (target < pts[0].Rpm) target = pts[0].Rpm;
                if (target > pts[pts.Count - 1].Rpm) target = pts[pts.Count - 1].Rpm;
                bool ok = Apply(0, target, out error);
                Log.Write("FanControl.ApplyCurve: {0} 点, temp={1}, target={2}, ok={3}", pts.Count, temp, target, ok);
                return ok;
            }
            catch (Exception ex)
            {
                error = "应用曲线失败: " + ex.Message;
                Log.Write("FanControl.ApplyCurve: " + ex.Message);
                return false;
            }
        }

        // ================= 闭环控制（1 Hz tick，3℃ 死区，2 s 限速，3 次失败自动停） =================

        public static bool Start(out string error)
        {
            error = null;
            if (running) return true;
            string why;
            if (!WriteSupported(out why)) { error = why; return false; }
            List<Point> pts = CurrentCurve();
            if (pts.Count < 2)
            {
                error = "没有可用曲线（settings.ini 的 FanCurve 为空且读不到荣耀曲线）";
                return false;
            }
            curve = pts;
            floorRpm = curve[0].Rpm;
            ceilRpm = curve[curve.Count - 1].Rpm;
            strikes = 0;
            lastTarget = -1;
            running = true;
            timer = new Timer(Tick, null, 1000, 1000);
            Log.Write("FanControl.Start: {0} 点, {1}..{2} RPM", curve.Count, floorRpm, ceilRpm);
            return true;
        }

        public static void Stop()
        {
            running = false;
            if (timer != null)
            {
                try { timer.Dispose(); } catch { }
                timer = null;
            }
            try
            {
                // 交还 EC：写回当前读数，而不是写 0
                int now = Bios.GetFanRpm(0);
                if (now > 0 && probedCmd != 0)
                {
                    string err;
                    Apply(0, now, out err);
                }
            }
            catch (Exception ex) { Log.Write("FanControl.Stop: " + ex.Message); }
        }

        static void Tick(object state)
        {
            if (!running) return;
            try
            {
                int temp = Sensors.Cpu();
                if (temp <= 0) return;
                int target = Target(curve, temp);
                if (target < 0) return;
                if (target < floorRpm) target = floorRpm;
                if (target > ceilRpm) target = ceilRpm;
                if (lastTarget >= 0 && Math.Abs(target - lastTarget) < 150) return;        // 死区
                if ((DateTime.UtcNow - lastWrite).TotalSeconds < 2) return;                 // 限速
                string err;
                if (Apply(0, target, out err))
                {
                    lastTarget = target;
                    lastWrite = DateTime.UtcNow;
                    strikes = 0;
                }
                else
                {
                    strikes++;
                    LastError = err;
                    Log.Write("FanControl.Tick: 写 {0} RPM 失败({1}) 第 {2} 次", target, err, strikes);
                    if (strikes >= 3)
                    {
                        Stop();
                        LastError = "连续 3 次写入失败，已交还 EC";
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("FanControl.Tick: " + ex.Message);
                strikes++;
                if (strikes >= 3) Stop();
            }
        }

        /// <summary>诊断用一行描述：探测状态 + 当前曲线 + 当前转速。</summary>
        public static string Describe()
        {
            string why;
            bool sup = WriteSupported(out why);
            List<Point> pts = CurrentCurve();
            int rpm = -1;
            try { rpm = Bios.GetFanRpm(0); } catch { }
            return string.Format("writeSupported={0} cmd={1:X4} why={2} curvePoints={3} rpm={4} running={5}",
                sup, probedCmd, why, pts.Count, rpm, running);
        }
    }
}
