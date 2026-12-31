using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace MBHelper
{
    static class Log
    {
        static readonly object sync = new object();
        public static string FilePath;

        public static void Write(string fmt, params object[] args)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + (args.Length > 0 ? string.Format(fmt, args) : fmt);
            lock (sync)
            {
                try
                {
                    if (FilePath == null) return;
                    var fi = new FileInfo(FilePath);
                    if (fi.Exists && fi.Length > 1024 * 1024)
                    {
                        File.Copy(FilePath, FilePath + ".old", true);
                        File.Delete(FilePath);
                    }
                    File.AppendAllText(FilePath, line + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
        }
    }

    /// <summary>Plain key=value settings file in %LOCALAPPDATA%\MBHelper\settings.ini.</summary>
    class Config
    {
        public static string Dir;
        public static string FilePath;

        /// <summary>%LOCALAPPDATA%\MBHelper\settings.ini and log.txt (shared by the tray core and the settings window).</summary>
        public static void InitPaths()
        {
            Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MBHelper");
            Directory.CreateDirectory(Dir);
            FilePath = Path.Combine(Dir, "settings.ini");
            Log.FilePath = Path.Combine(Dir, "log.txt");
        }

        readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // defaults: key, value, comment
        static readonly string[][] Defaults =
        {
            new[] { "Language", "zh-CN", "设置窗口界面语言：zh-CN / en / ru / zh-TW" },
            new[] { "VolumeStep", "2", "音量步进，%" },
            new[] { "SyncPowerModeWithFnP", "true", "Fn+P 同时切换 Windows 电源模式（AMD PMF 会调整 CPU 功耗限制）" },
            new[] { "PowerMode", "", "上次选择的模式 (Eco/Balanced/Performance)；留空 = 启动时不修改" },
            new[] { "ChargeLimit", "", "上次充电限制「起-止」，例如 70-90；留空 = 不修改" },
            new[] { "ChargeTurbo", "", "上次快充状态 (on/off)；留空 = 不修改" },
            new[] { "ReapplyChargeLimitOnStart", "true", "启动时重新将充电限制和快充写入 BIOS" },
            new[] { "BatteryResetQuirk", "false", "取消限制前先将阈值重置为 0-0（部分型号需要）" },
            new[] { "OsdSeconds", "1.6", "OSD 显示秒数" },
            new[] { "OsdPosition", "bottom", "bottom / top / center" },
            new[] { "ShowUnknownKeys", "false", "未知按键时显示带代码的 OSD（调试用）" },
            new[] { "EyeCareMode", "off", "护眼（蓝光过滤）：off / low / medium / high" },
            new[] { "FnPMode", "", "内部：最近已知的 Fn+P 状态 (on/off/hunter)，程序自动写入" },
            new[] { "FnPTime", "", "内部：上次按下 Fn+P 的时间" },
            new[] { "SeenKeys", "", "内部：此笔记本上报过的 Fn 键（id 以逗号分隔）" },
            // ---- 硬件 / 固件层（06b）----
            new[] { "GpuMode", "", "上次的 GPU 模式 (inte/dual/disk)；留空 = 启动时不修改" },
            new[] { "GpuModeOnStart", "false", "启动时重新应用 GPU 模式（需要 BIOS/厂商工具支持）" },
            new[] { "FanCurveEnabled", "false", "启用自定义风扇曲线（不支持写入的机型会自动关闭）" },
            new[] { "FanCurveFile", "", "风扇曲线文件路径；留空 = 使用内置默认曲线" },
            new[] { "BrightnessSelfAdjust", "true", "F1/F2 由 MBHelper 直接写面板亮度（false = 仅显示数值）" },
            new[] { "BrightnessStep", "5", "亮度调节步进，%" },
            new[] { "AutoBrightness", "", "上次的自适应亮度状态 (on/off)；留空 = 不修改" },
            new[] { "MonitorRefreshRate", "", "固定刷新率（Hz）；留空 = 由 Windows 管理" },
            new[] { "HdrOnStart", "", "启动时的 HDR 状态 (on/off)；留空 = 不修改" },
            new[] { "EyeCareKelvin", "6500", "护眼色温，2000-6500 K；6500 = 关闭" },
            new[] { "MicGainStep", "10", "麦克风增益步进，%" },
            new[] { "SensorsInterval", "1000", "传感器采样间隔，毫秒（最小 500）" },
            new[] { "SensorsInTray", "false", "在托盘悬浮提示中显示温度与风扇" },
            new[] { "OledGuardCeiling", "60", "OLED 防护的亮度上限，%" },
            new[] { "IccWriteEnabled", "false", "允许设置页写入 ICC 色域配置（实验功能）" },
            new[] { "GpuModeLast", "", "内部：最近一次成功写入的 GPU 模式" },
            new[] { "FanCurveApplied", "", "内部：风扇曲线是否已下发" },
            new[] { "HdrLast", "", "内部：最近一次 HDR 状态" },
            // ---- 系统工具（06c）----
            new[] { "FloatNet", "off", "桌面网速悬浮窗：off/on" },
            new[] { "FloatNetX", "-1", "悬浮窗 X 坐标，-1=自动（屏幕右下）" },
            new[] { "FloatNetY", "-1", "悬浮窗 Y 坐标，-1=自动" },
            new[] { "CleanRecycle", "off", "清理时使用回收站（on，仅用户目录）或直接删除（off）" },
            new[] { "CleanDirectOnly", "on", "临时文件/缓存直接删除（on）以避免回收站被海量小文件拖慢" },
            new[] { "CleanBigFileMin", "100", "大文件阈值（MB）" },
            new[] { "CleanOldDays", "0", "仅清理 N 天前的临时文件，0=不限" },
            new[] { "CheckupLast", "", "上次体检时间（ISO 8601）" },
            new[] { "CheckupScore", "", "上次体检得分" },
            new[] { "PopupGuard", "off", "弹窗拦截：off/on" },
            new[] { "PopupRules", "", "弹窗拦截规则文件路径，空=默认 rules.txt" },
            new[] { "CleanWhitelist", "", "清理白名单目录，分号分隔" },
            new[] { "PendingPage", "", "设置器打开时跳转的页面 Tag，读后清空" },
        };

        // Older versions had one flag per feature; now every key has its own Key.<id> action.
        static readonly string[][] Legacy =
        {
            new[] { "HandleVolumeKeys", "284,285,286" },
            new[] { "HandleMicKey", "287" },
            new[] { "HandleWifiKey", "289" },
            new[] { "HandleRefreshRateKey", "2A7" },
            new[] { "ScreenshotKeyAction", "28E" },
        };

        static bool IsDefaultKey(string key)
        {
            foreach (var d in Defaults) if (string.Equals(d[0], key, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static Config Load()
        {
            var c = new Config();
            foreach (var d in Defaults) c.values[d[0]] = d[1];
            bool dirty = false;
            Locked(delegate
            {
                var fromFile = ReadFile();
                if (fromFile == null) dirty = true;
                else
                {
                    foreach (var kv in fromFile) c.values[kv.Key] = kv.Value;
                    foreach (var d in Defaults) if (!fromFile.ContainsKey(d[0])) dirty = true; // new setting in this version
                }

                foreach (var l in Legacy)
                {
                    string v;
                    if (!c.values.TryGetValue(l[0], out v)) continue;
                    c.values.Remove(l[0]);
                    dirty = true;
                    if (v.ToLowerInvariant() != "false") continue;
                    foreach (var id in l[1].Split(','))
                        if (c.Get("Key." + id) == "") c.values["Key." + id] = "none";
                }
                if (dirty) c.WriteFile();
            });
            return c;
        }

        // ---- the file is shared by the tray core and the settings window ----

        static Mutex fileLock;

        /// <summary>Serializes settings.ini access between MBHelper.exe and MBHelper.Settings.exe.</summary>
        static void Locked(Action action)
        {
            bool owned = false;
            try
            {
                if (fileLock == null) fileLock = new Mutex(false, @"Local\MBHelper.ConfigLock");
                try { owned = fileLock.WaitOne(3000); }
                catch (AbandonedMutexException) { owned = true; }
            }
            catch (Exception ex) { Log.Write("config lock unavailable: " + ex.Message); }
            try { action(); }
            finally { if (owned) fileLock.ReleaseMutex(); }
        }

        /// <summary>Key/value pairs from settings.ini, or null if there is no file yet.</summary>
        static Dictionary<string, string> ReadFile()
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (!File.Exists(FilePath)) return null;
                    var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line[0] == '#' || line[0] == ';' || line[0] == '[') continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                    }
                    return d;
                }
                catch (IOException ex)
                {
                    if (attempt >= 5) { Log.Write("config read error: " + ex.Message); return new Dictionary<string, string>(); }
                    Thread.Sleep(40);
                }
            }
        }

        public void Save()
        {
            Locked(WriteFile);
        }

        void WriteFile()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("# MBHelper 设置。建议在 MBHelper 窗口中修改；手动修改后请从托盘菜单选择「重启」。");
                foreach (var d in Defaults)
                {
                    sb.AppendLine("# " + d[2]);
                    sb.AppendLine(d[0] + "=" + Get(d[0]));
                }
                var extra = new List<string>();
                foreach (var kv in values) if (!IsDefaultKey(kv.Key)) extra.Add(kv.Key);
                if (extra.Count > 0)
                {
                    extra.Sort(StringComparer.OrdinalIgnoreCase);
                    sb.AppendLine("# 按键动作：Key.<代码>=default / none / mbhelper / screenshot / playpause / next / prev / run:<程序或链接>|<参数>");
                    foreach (var k in extra) sb.AppendLine(k + "=" + values[k]);
                }
                Directory.CreateDirectory(Dir);
                for (int attempt = 0; ; attempt++)
                {
                    try { File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(true)); break; }
                    catch (IOException) { if (attempt >= 5) throw; Thread.Sleep(40); }
                }
            }
            catch (Exception ex) { Log.Write("config write error: " + ex.Message); }
        }

        public string Get(string key)
        {
            string v;
            return values.TryGetValue(key, out v) ? v : "";
        }

        /// <summary>Re-reads the file first, so a value the other process just wrote is not overwritten with a stale copy.</summary>
        public void Set(string key, string value)
        {
            Locked(delegate
            {
                var fromFile = ReadFile();
                if (fromFile != null) foreach (var kv in fromFile) values[kv.Key] = kv.Value;
                values[key] = value;
                WriteFile();
            });
        }

        /// <summary>Action for a key id ("default" when nothing is set).</summary>
        public string KeyAction(string id)
        {
            string v = Get("Key." + id);
            return v == "" ? "default" : v;
        }

        public bool Bool(string key)
        {
            string v = Get(key).ToLowerInvariant();
            return v == "true" || v == "1" || v == "yes" || v == "是";
        }

        public double Num(string key, double def)
        {
            double r;
            return double.TryParse(Get(key).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out r) ? r : def;
        }
    }
}
