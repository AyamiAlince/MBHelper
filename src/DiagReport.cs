using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace MBHelper
{
    /// <summary>
    /// Plain-text diagnostic report for the "反馈问题" button and the --report CLI path.
    /// Everything is read-only and every section is guarded: a failing probe becomes one
    /// "读取失败" line, never a missing report.
    /// </summary>
    public static class DiagReport
    {
        static readonly object saveSync = new object();
        static string lastPath;

        // ---- public API ----

        /// <summary>Builds the report text. Never throws.</summary>
        public static string Build()
        {
            StringBuilder sb = new StringBuilder(8192);
            try
            {
                sb.AppendLine("MBHelper 诊断报告");
                sb.AppendLine("生成时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
                sb.AppendLine("主机名:   " + SafeHostName());
                sb.AppendLine("进程:     " + SafeExeName());
                bool elevated = false;
                try { elevated = Autostart.IsElevated(); } catch { }
                sb.AppendLine("管理员:   " + (elevated ? "是" : "否"));
                sb.AppendLine();

                Section(sb, "1. 系统信息", delegate(StringBuilder o) { WriteSystemInfo(o); });
                Section(sb, "2. 电池健康", delegate(StringBuilder o) { WriteBattery(o); });
                Section(sb, "3. BIOS 探针", delegate(StringBuilder o) { WriteBios(o); });
                Section(sb, "4. 传感器", delegate(StringBuilder o) { WriteSensors(o); });
                Section(sb, "5. 独立显卡（NVML）", delegate(StringBuilder o) { WriteNvml(o); });
                Section(sb, "6. 设备问题", delegate(StringBuilder o) { WriteDevices(o); });
                Section(sb, "7. 启动项", delegate(StringBuilder o) { WriteStartup(o); });
                Section(sb, "8. 一键体检", delegate(StringBuilder o) { WriteCheckup(o); });
                Section(sb, "9. 驱动概况", delegate(StringBuilder o) { WriteDrivers(o); });
                Section(sb, "10. 配置", delegate(StringBuilder o) { WriteConfig(o); });
                Section(sb, "11. MBHelper 日志（末 40 行）", delegate(StringBuilder o) { WriteLogTail(o, 40); });
                sb.AppendLine();
                sb.AppendLine("—— 报告结束 ——");
            }
            catch (Exception ex)
            {
                sb.AppendLine();
                sb.AppendLine("（报告生成中断: " + ex.Message + "）");
            }
            return sb.ToString();
        }

        /// <summary>
        /// Writes report-YYYYMMDD-HHmmss.txt into %LOCALAPPDATA%\MBHelper (Config.Dir).
        /// Returns the full path, or "" when the write failed.
        /// </summary>
        public static string Save()
        {
            string dir = null;
            try { dir = Config.Dir; } catch { }
            if (string.IsNullOrEmpty(dir)) dir = DefaultDir();
            return WriteFile(dir, "report-");
        }

        /// <summary>
        /// Writes diag-report-YYYYMMDD-HHMMSS.txt into <paramref name="dir"/> (null/empty → Config.Dir).
        /// Returns the full path, or "" when the write failed.
        /// </summary>
        public static string Save(string dir)
        {
            if (string.IsNullOrEmpty(dir))
            {
                try { dir = Config.Dir; } catch { }
            }
            if (string.IsNullOrEmpty(dir)) dir = DefaultDir();
            return WriteFile(dir, "diag-report-");
        }

        /// <summary>Opens the report folder in Explorer, selecting the newest report. False when Explorer could not start.</summary>
        public static bool OpenFolder()
        {
            try
            {
                string dir = null;
                try { dir = Config.Dir; } catch { }
                if (string.IsNullOrEmpty(dir)) dir = DefaultDir();
                Directory.CreateDirectory(dir);
                string path = null;
                lock (saveSync) { path = lastPath; }
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) path = NewestReport(dir);
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe");
                psi.UseShellExecute = true;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                    psi.Arguments = "/select,\"" + path + "\"";
                else
                    psi.Arguments = "\"" + dir + "\"";
                Process p = Process.Start(psi);
                return p != null;
            }
            catch (Exception ex)
            {
                Log.Write("report: open folder: " + ex.Message);
                return false;
            }
        }

        /// <summary>Path of the most recent report written in this session ("" when none yet).</summary>
        public static string LastPath()
        {
            lock (saveSync) { return lastPath == null ? "" : lastPath; }
        }

        // ---- file writing ----

        static string DefaultDir()
        {
            string root = null;
            try { root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); }
            catch { }
            if (string.IsNullOrEmpty(root)) root = Path.GetTempPath();
            return Path.Combine(root, "MBHelper");
        }

        static string WriteFile(string dir, string prefix)
        {
            try
            {
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, prefix + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                File.WriteAllText(path, Build(), new UTF8Encoding(true));
                lock (saveSync) { lastPath = path; }
                Log.Write("report: saved " + path);
                return path;
            }
            catch (Exception ex)
            {
                Log.Write("report: save failed: " + ex.Message);
                return "";
            }
        }

        static string NewestReport(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return null;
                string best = null;
                DateTime bestTime = DateTime.MinValue;
                string[] files = Directory.GetFiles(dir, "*.txt");
                foreach (string f in files)
                {
                    string n = Path.GetFileName(f);
                    if (n == null) continue;
                    if (n.IndexOf("report-", StringComparison.OrdinalIgnoreCase) != 0 &&
                        n.IndexOf("diag-report-", StringComparison.OrdinalIgnoreCase) != 0) continue;
                    DateTime t = File.GetLastWriteTime(f);
                    if (t > bestTime) { bestTime = t; best = f; }
                }
                return best;
            }
            catch { return null; }
        }

        // ---- formatting helpers ----

        delegate void Writer(StringBuilder sb);

        static string SafeHostName()
        {
            try { return Environment.MachineName; } catch { return "?"; }
        }

        static string SafeExeName()
        {
            try
            {
                string p = Process.GetCurrentProcess().MainModule.FileName;
                return p == null ? "" : p;
            }
            catch { return ""; }
        }

        static void Section(StringBuilder sb, string title, Writer w)
        {
            sb.AppendLine("=== " + title + " ===");
            try { w(sb); }
            catch (Exception ex)
            {
                sb.AppendLine("  读取失败: " + ex.Message);
                Log.Write("report section " + title + ": " + ex.Message);
            }
            sb.AppendLine();
        }

        // ---- sections ----

        static void WriteSystemInfo(StringBuilder o)
        {
            List<KeyValuePair<string, string>> kv = SysInfo.Collect();
            if (kv == null || kv.Count == 0) { o.AppendLine("  （无数据）"); return; }
            foreach (KeyValuePair<string, string> p in kv)
                o.AppendLine("  " + p.Key + ": " + (p.Value == null ? "" : p.Value));
        }

        static void WriteBattery(StringBuilder o)
        {
            BatteryHealthInfo b = SysInfo.BatteryHealth();
            o.AppendLine(string.Format("  设计容量:   {0} mWh", b.Design));
            o.AppendLine(string.Format("  满充容量:   {0} mWh", b.Full));
            o.AppendLine(string.Format("  健康度:     {0:0.0}%", b.HealthPercent));
            o.AppendLine(string.Format("  循环次数:   {0}", b.Cycles));
            try
            {
                bool ac, ch;
                int pct = Battery.Percent(out ac, out ch);
                o.AppendLine(string.Format("  当前电量:   {0}%（{1}{2}）", pct,
                    ac ? "外接电源" : "电池供电", ch ? "，充电中" : ""));
            }
            catch (Exception ex) { o.AppendLine("  当前电量:   读取失败 " + ex.Message); }
            try
            {
                int a, e;
                if (Bios.GetChargeThreshold(out a, out e))
                    o.AppendLine(string.Format("  充电限制:   起始 {0}% / 停止 {1}%", a, e));
            }
            catch { }
        }

        static void WriteBios(StringBuilder o)
        {
            string err;
            bool avail = false;
            try { avail = Bios.IsAvailable(out err); }
            catch (Exception ex) { err = ex.Message; }
            if (!avail)
            {
                o.AppendLine("  OemWMIMethod 不可用: " + (err == null ? "未知原因" : err));
                return;
            }
            o.AppendLine("  OemWMIMethod: 可用");
            try
            {
                int cpu = Bios.GetTemperature(Bios.SENSOR_CPU);
                int gpu = Bios.GetTemperature(Bios.SENSOR_GPU);
                int bat = Bios.GetTemperature(Bios.SENSOR_BATTERY);
                o.AppendLine("  温度: CPU " + TempText(cpu) + " / 核显 " + TempText(gpu) + " / 电池 " + TempText(bat));
            }
            catch (Exception ex) { o.AppendLine("  温度: 读取失败 " + ex.Message); }
            try
            {
                int f0 = Bios.GetFanRpm(0);
                int f1 = Bios.GetFanRpm(1);
                o.AppendLine("  风扇: " + FanText(f0) + " / " + FanText(f1));
            }
            catch (Exception ex) { o.AppendLine("  风扇: 读取失败 " + ex.Message); }
            try
            {
                int a, e;
                if (Bios.GetChargeThreshold(out a, out e))
                    o.AppendLine(string.Format("  充电限制: 起始 {0}% / 停止 {1}%", a, e));
            }
            catch { }
            try
            {
                int turbo = Bios.GetChargeTurbo();
                o.AppendLine("  快充: " + (turbo == 1 ? "已开启" : turbo == 0 ? "关闭" : "不支持"));
            }
            catch { }
            try { o.AppendLine("  性能模式: " + Bios.LaptopModeName(Bios.GetLaptopMode())); }
            catch { }
            try
            {
                int fn = Bios.GetFnLock();
                o.AppendLine("  Fn-Lock: " + (fn == 1 ? "开" : fn == 0 ? "关" : "不支持"));
            }
            catch { }
        }

        static string TempText(int t)
        {
            if (t == int.MinValue) return "不支持";
            return t + " °C";
        }

        static string FanText(int rpm)
        {
            if (rpm < 0) return "不支持";
            return rpm + " rpm";
        }

        static void WriteSensors(StringBuilder o)
        {
            string s = null;
            try { s = Sensors.Summary(); }
            catch (Exception ex) { o.AppendLine("  Sensors.Summary 失败: " + ex.Message); return; }
            if (string.IsNullOrEmpty(s)) { o.AppendLine("  （无数据）"); return; }
            string[] lines = s.Replace("\r", "").Split('\n');
            foreach (string l in lines)
                if (l.Trim().Length > 0) o.AppendLine("  " + l.TrimEnd());
        }

        static void WriteNvml(StringBuilder o)
        {
            bool avail = false;
            try { avail = Nvml.Available(); }
            catch (Exception ex) { o.AppendLine("  NVML 探测失败: " + ex.Message); return; }
            if (!avail) { o.AppendLine("  无独立显卡或 NVML 不可用"); return; }
            try
            {
                string d = Nvml.Describe();
                if (!string.IsNullOrEmpty(d))
                {
                    string[] lines = d.Replace("\r", "").Split('\n');
                    foreach (string l in lines)
                        if (l.Trim().Length > 0) o.AppendLine("  " + l.TrimEnd());
                }
            }
            catch (Exception ex) { o.AppendLine("  NVML: 读取失败 " + ex.Message); }
        }

        static void WriteDevices(StringBuilder o)
        {
            List<DeviceIssue> list = DeviceDiag.ProblemDevices();
            if (list == null || list.Count == 0)
            {
                o.AppendLine("  无异常设备（ConfigManagerErrorCode 全部为 0）");
                return;
            }
            o.AppendLine(string.Format("  共 {0} 个异常设备:", list.Count));
            int i = 0;
            foreach (DeviceIssue d in list)
            {
                i++;
                o.AppendLine(string.Format("  {0}. {1}", i, d.Pipe()));
            }
        }

        static void WriteStartup(StringBuilder o)
        {
            try
            {
                List<StartupEntry> list = StartupItems.List();
                if (list == null) { o.AppendLine("  （无数据）"); return; }
                int user = 0, machine = 0;
                foreach (StartupEntry e in list)
                {
                    if (e == null) continue;
                    if (e.Scope == "machine") machine++; else user++;
                }
                o.AppendLine(string.Format("  共 {0} 项（用户 {1} / 系统 {2}）", list.Count, user, machine));
                int n = 0;
                foreach (StartupEntry e in list)
                {
                    if (e == null) continue;
                    n++;
                    if (n > 15) { o.AppendLine("  …（仅列前 15 项）"); break; }
                    o.AppendLine(string.Format("  - [{0}] {1} → {2}", e.Enabled ? "启用" : "禁用", e.Name, Shorten(e.Command, 100)));
                }
            }
            catch (Exception ex) { o.AppendLine("  读取失败: " + ex.Message); }
        }

        static string Shorten(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.Length <= max) return s;
            return s.Substring(0, max) + "…";
        }

        static void WriteCheckup(StringBuilder o)
        {
            List<CheckItem> items = SysCheck.RunAll();
            int score = SysCheck.Score(items);
            o.AppendLine("  " + SysCheck.Summary(items));
            o.AppendLine(string.Format("  总分: {0} / {1}（{2}）", score, SysCheck.TotalMax, SysCheck.Grade(score)));
            foreach (CheckItem it in items)
                o.AppendLine("  " + it.Line());
        }

        static void WriteDrivers(StringBuilder o)
        {
            List<DriverInfo> all = DeviceDiag.Drivers();
            List<DriverInfo> tp = new List<DriverInfo>();
            if (all != null)
            {
                foreach (DriverInfo d in all)
                    if (!DeviceDiag.IsMicrosoft(d)) tp.Add(d);
            }
            o.AppendLine(string.Format("  已注册驱动 {0} 个，其中第三方 {1} 个", all == null ? 0 : all.Count, tp.Count));
            int n = 0;
            foreach (DriverInfo d in tp)
            {
                n++;
                if (n > 20) { o.AppendLine("  …（仅列前 20 条）"); break; }
                o.AppendLine("  - " + d.Line());
            }
        }

        static void WriteConfig(StringBuilder o)
        {
            string[] keys = new string[]
            {
                "PowerMode", "ChargeLimit", "ChargeTurbo", "ReapplyChargeLimitOnStart",
                "EyeCareMode", "OsdSeconds", "OsdPosition", "VolumeStep",
                "FloatNetX", "FloatNetY", "GpuModeLast", "FnPMode", "FnPTime",
                "SyncPowerModeWithFnP", "ShowUnknownKeys"
            };
            Config cfg = null;
            try { cfg = Config.Load(); } catch (Exception ex) { o.AppendLine("  配置读取失败: " + ex.Message); }
            if (cfg == null) { o.AppendLine("  （无配置）"); return; }
            foreach (string k in keys)
            {
                string v = null;
                try { v = cfg.Get(k); } catch { }
                o.AppendLine("  " + k + " = " + (v == null ? "（默认）" : v));
            }
            try { o.AppendLine("  配置文件: " + (Config.FilePath == null ? "" : Config.FilePath)); } catch { }
        }

        static void WriteLogTail(StringBuilder o, int count)
        {
            string path = null;
            try { path = Log.FilePath; } catch { }
            if (string.IsNullOrEmpty(path))
            {
                try
                {
                    string dir = Config.Dir;
                    if (!string.IsNullOrEmpty(dir)) path = Path.Combine(dir, "log.txt");
                }
                catch { }
            }
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                o.AppendLine("  （无日志文件）");
                return;
            }
            try
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                int start = lines.Length > count ? lines.Length - count : 0;
                if (start == 0) o.AppendLine(string.Format("  （共 {0} 行）", lines.Length));
                else o.AppendLine(string.Format("  （共 {0} 行，显示末 {1} 行）", lines.Length, lines.Length - start));
                for (int i = start; i < lines.Length; i++)
                    o.AppendLine("  " + lines[i]);
            }
            catch (Exception ex) { o.AppendLine("  读取日志失败: " + ex.Message); }
        }
    }
}
