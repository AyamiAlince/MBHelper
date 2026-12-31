using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;
using System.Threading;
using Microsoft.Win32;

namespace MBHelper
{
    public sealed class HonorServiceInfo
    {
        public string Name;
        public string DisplayName;
        public string State;      // Running / Stopped / ...
        public string StartMode;  // Auto / Manual / Disabled / ...
        public string PathName;
        public bool Running { get { return string.Equals(State, "Running", StringComparison.OrdinalIgnoreCase); } }
        public bool Disabled { get { return string.Equals(StartMode, "Disabled", StringComparison.OrdinalIgnoreCase); } }
        public string Line() { return Name + "  ·  " + State + " / " + StartMode + "  ·  " + DisplayName; }
    }

    /// <summary>
    /// Lists the HONOR PC Manager family services (PC Manager, HunterCamp, OSD, QiAnXin engine, ...)
    /// and can disable them (stop + start mode Disabled) or restore them from the backup saved in
    /// settings.ini (key HonorSvcBackup). Uses Win32_Service over WMI (System.Management), never throws.
    /// </summary>
    public static class HonorServices
    {
        public const string BackupKey = "HonorSvcBackup";
        /// <summary>「Magic 视界」的服务与启动器（关闭全部荣耀服务时保留）。</summary>
        public const string MagicViewService = "MagicAnimationService";
        public const string MagicViewLauncher = @"C:\Program Files\Honor\MagicAnimation\Launcher.exe";
        public const string MagicViewRunValue = "MBHelperMagicView";
        public const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static readonly string[] MagicViewProcesses =
        {
            "MagicAnimationService", "MagicVisuals", "capturePic", "WinTransMonitor",
            "magictaskbar-srv", "magictaskbar-ui", "MagicControlcenter", "MagicTaskbar.Dock",
            "MagicTaskbar.TopBar", "MagicFunctionHost", "MagicSpaceTurbo", "MagicLink",
            "MagicInputMethod", "RestartAgent", "MagicTaskbarPrivilegedHelper", "HonorDesktop",
            "ZoneHost", "Prelaunch", "Launcher", "dock-search-settings", "DesktopHost",
            "MenuHostNative", "CardMenuHostNative", "DataTrans", "WallpaperHost"
        };

        public static bool IsMagicViewProcess(string name)
        {
            foreach (string n in MagicViewProcesses)
                if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static readonly string[] KnownNames =
        {
            "MBAMainService", "HunterCampService", "HnUpdateService", "MagicAnimationService",
            "GuardService", "OSDServer", "QAXDefender.SDK", "QaxEngManager"
        };

        static readonly string[] KnownPaths =
        {
            "\\HONOR\\", "\\Honor\\", "\\HunterCamp\\", "RPC\\OSD\\osdservice.exe", "\\qianxin\\"
        };

        static readonly string[] HonorProcesses =
        {
            "PCManager", "PCManagerTray", "PCManagerMainService", "MessageCenterUI", "OSD_Daemon",
            "osdservice", "HunterCampService", "HunterCamp", "HnUpdateService", "HnCloudService",
            "HnCloudPopupCenter", "HnPerformanceCenter", "HnPerfPowerNexus", "HnRSMService",
            "HnTrustCircleService", "ControlCenterTrayUI", "MagicControlcenter", "MagicAnimationService",
            "qaxdefender", "QaxEngManager"
        };

        public static bool IsHonor(string name, string path)
        {
            foreach (string n in KnownNames)
                if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return true;
            if (string.IsNullOrEmpty(path)) return false;
            foreach (string p in KnownPaths)
                if (path.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        /// <summary>All HONOR-family services currently registered on this machine.</summary>
        public static List<HonorServiceInfo> List()
        {
            var list = new List<HonorServiceInfo>();
            try
            {
                var searcher = new ManagementObjectSearcher(
                    "SELECT Name,DisplayName,State,StartMode,PathName FROM Win32_Service");
                foreach (ManagementObject mo in searcher.Get())
                {
                    string name = Convert.ToString(mo["Name"]);
                    string path = Convert.ToString(mo["PathName"]);
                    if (!IsHonor(name, path)) continue;
                    var info = new HonorServiceInfo();
                    info.Name = name;
                    info.DisplayName = Convert.ToString(mo["DisplayName"]);
                    info.State = Convert.ToString(mo["State"]);
                    info.StartMode = Convert.ToString(mo["StartMode"]);
                    info.PathName = path;
                    list.Add(info);
                    mo.Dispose();
                }
                searcher.Dispose();
            }
            catch (Exception ex) { Log.Write("honorsvc: list: " + ex.Message); }
            list.Sort(delegate(HonorServiceInfo a, HonorServiceInfo b)
            {
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return list;
        }

        static ManagementObject FindService(string name)
        {
            var searcher = new ManagementObjectSearcher(
                "SELECT Name FROM Win32_Service WHERE Name='" + name.Replace("'", "''") + "'");
            foreach (ManagementObject mo in searcher.Get()) { searcher.Dispose(); return mo; }
            searcher.Dispose();
            return null;
        }

        static uint Invoke(ManagementObject mo, string method, object[] args)
        {
            try
            {
                object ret = mo.InvokeMethod(method, args);
                if (ret is ManagementBaseObject)
                {
                    ManagementBaseObject outParams = (ManagementBaseObject)ret;
                    uint rv0 = Convert.ToUInt32(outParams["ReturnValue"]);
                    outParams.Dispose();
                    return rv0;
                }
                if (ret == null) return 0;
                return Convert.ToUInt32(ret);
            }
            catch (Exception ex) { Log.Write("honorsvc: " + method + "(" + mo["Name"] + "): " + ex.Message); return 999; }
        }

        static string RvText(uint rv)
        {
            switch (rv)
            {
                case 0: return "成功";
                case 1: return "不支持";
                case 2: return "拒绝访问（需要管理员）";
                case 3: return "依赖服务未停止";
                case 5: return "服务已停止";
                case 10: return "服务已启动";
                case 11: return "服务正在运行";
                case 12: return "服务已标记删除";
                default: return "返回码 " + rv;
            }
        }

        /// <summary>
        /// Stop every HONOR-family service, set its start mode to Disabled, then kill leftover
        /// HONOR processes. Saves the previous start mode/state in settings.ini (HonorSvcBackup)
        /// the first time, so Restore() can put everything back.
        /// </summary>
        public static bool Disable(out string report) { return DisableInternal(false, out report); }

        /// <summary>
        /// Same as Disable(), but keeps the 「Magic 视界」 service (MagicAnimationService) running
        /// with start mode Automatic, does not kill Magic 视界 processes, and adds a per-user Run
        /// entry so Magic 视界 comes back at sign-in.
        /// </summary>
        public static bool DisableKeepMagicView(out string report) { return DisableInternal(true, out report); }

        static bool DisableInternal(bool keepMagicView, out string report)
        {
            var lines = new List<string>();
            bool ok = true;
            try
            {
                Config cfg = Config.Load();
                string backup = cfg.Get(BackupKey);
                var backupSb = new System.Text.StringBuilder();
                if (!string.IsNullOrEmpty(backup)) backupSb.Append(backup);

                List<HonorServiceInfo> list = List();
                if (list.Count == 0) { report = "没有发现荣耀相关服务"; return false; }

                // 1) stop first (so dependents can stop cleanly)
                foreach (HonorServiceInfo s in list)
                {
                    if (keepMagicView && string.Equals(s.Name, MagicViewService, StringComparison.OrdinalIgnoreCase)) continue;
                    ManagementObject mo = FindService(s.Name);
                    if (mo == null) continue;
                    if (s.Running)
                    {
                        uint rv = Invoke(mo, "StopService", null);
                        lines.Add("停止 " + s.Name + "：" + RvText(rv));
                        if (rv == 0) WaitState(mo, "Stopped", 15000);
                        else if (rv != 5) ok = false;
                    }
                    mo.Dispose();
                }

                // 2) record backup (only entries not already disabled) and set start mode Disabled
                foreach (HonorServiceInfo s in list)
                {
                    if (keepMagicView && string.Equals(s.Name, MagicViewService, StringComparison.OrdinalIgnoreCase)) continue;
                    ManagementObject mo = FindService(s.Name);
                    if (mo == null) continue;
                    bool alreadyInBackup = backupSb.ToString().IndexOf("|" + s.Name + "|", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!alreadyInBackup && !s.Disabled)
                        backupSb.Append(s.Name).Append("|").Append(s.StartMode).Append("|").Append(s.State).Append(";");
                    if (!s.Disabled)
                    {
                        uint rv = Invoke(mo, "ChangeStartMode", new object[] { "Disabled" });
                        lines.Add("禁用自启 " + s.Name + "：" + RvText(rv));
                        if (rv != 0) ok = false;
                    }
                    else lines.Add("已在禁用状态 " + s.Name);
                    mo.Dispose();
                }
                cfg.Set(BackupKey, backupSb.ToString());

                // 3) kill leftover HONOR processes (tray/OSD daemons survive service stop)
                int killed = 0;
                foreach (string pn in HonorProcesses)
                {
                    if (keepMagicView && (IsMagicViewProcess(pn) || string.Equals(pn, MagicViewService, StringComparison.OrdinalIgnoreCase))) continue;
                    try
                    {
                        foreach (Process p in Process.GetProcessesByName(pn))
                        {
                            try { p.Kill(); killed++; } catch { }
                            p.Dispose();
                        }
                    }
                    catch { }
                }
                lines.Add("结束荣耀进程 " + killed + " 个");

                // 4) keep Magic 视界 alive + autostart
                if (keepMagicView)
                {
                    string mvReport;
                    bool mvOk = EnsureMagicView(out mvReport);
                    if (!string.IsNullOrEmpty(mvReport)) lines.Add(mvReport);
                    if (!mvOk) ok = false;
                }

                report = string.Join(Environment.NewLine, lines.ToArray());
                return ok;
            }
            catch (Exception ex)
            {
                report = "禁用失败：" + ex.Message;
                Log.Write("honorsvc: disable: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// Make the 「Magic 视界」 service Automatic + running and register the per-user Run entry
        /// (Launcher.exe start) so it comes back at sign-in. Safe to call repeatedly.
        /// </summary>
        public static bool EnsureMagicView(out string report)
        {
            var lines = new List<string>();
            bool ok = true;
            try
            {
                ManagementObject mo = FindService(MagicViewService);
                if (mo == null)
                {
                    report = "未找到 Magic 视界 服务 " + MagicViewService;
                    return false;
                }
                mo.Get();
                string mode = Convert.ToString(mo["StartMode"]);
                if (!string.Equals(mode, "Auto", StringComparison.OrdinalIgnoreCase))
                {
                    uint rv = Invoke(mo, "ChangeStartMode", new object[] { "Automatic" });
                    lines.Add("Magic 视界服务设为自动启动：" + RvText(rv));
                    if (rv != 0) ok = false;
                }
                else lines.Add("Magic 视界服务已是自动启动");
                string state = Convert.ToString(mo["State"]);
                if (!string.Equals(state, "Running", StringComparison.OrdinalIgnoreCase))
                {
                    uint rv = Invoke(mo, "StartService", null);
                    lines.Add("启动 Magic 视界服务：" + RvText(rv));
                    if (rv == 0) WaitState(mo, "Running", 15000);
                    else if (rv != 10 && rv != 11) ok = false;
                }
                else lines.Add("Magic 视界服务正在运行");
                mo.Dispose();

                string aerr;
                if (EnsureMagicViewAutostart(out aerr)) lines.Add("已设置 Magic 视界 开机自启动（当前用户登录时运行）");
                else { lines.Add("设置 Magic 视界 自启动失败：" + (aerr ?? "未知")); ok = false; }
                report = string.Join(Environment.NewLine, lines.ToArray());
                return ok;
            }
            catch (Exception ex)
            {
                report = "保留 Magic 视界 失败：" + ex.Message;
                Log.Write("honorsvc: magicview: " + ex.Message);
                return false;
            }
        }

        public static bool EnsureMagicViewAutostart(out string error)
        {
            error = null;
            try
            {
                if (!System.IO.File.Exists(MagicViewLauncher)) { error = "未找到 " + MagicViewLauncher; return false; }
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                {
                    if (k == null) { error = "打不开启动项注册表键"; return false; }
                    string val = "\"" + MagicViewLauncher + "\" start";
                    object cur = k.GetValue(MagicViewRunValue);
                    if (cur != null && string.Equals(Convert.ToString(cur), val, StringComparison.OrdinalIgnoreCase)) return true;
                    k.SetValue(MagicViewRunValue, val, RegistryValueKind.String);
                }
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        public static void RemoveMagicViewAutostart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
                    if (k != null) k.DeleteValue(MagicViewRunValue, false);
            }
            catch { }
        }

        /// <summary>Restore start modes/states from HonorSvcBackup (or defaults when no backup exists).</summary>
        public static bool Restore(out string report)
        {
            var lines = new List<string>();
            bool ok = true;
            try
            {
                Config cfg = Config.Load();
                string backup = cfg.Get(BackupKey);
                var saved = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
                if (!string.IsNullOrEmpty(backup))
                {
                    foreach (string part in backup.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string[] f = part.Split('|');
                        if (f.Length >= 3) saved[f[0]] = f;
                    }
                }

                List<HonorServiceInfo> list = List();
                if (list.Count == 0) { report = "没有发现荣耀相关服务"; return false; }

                foreach (HonorServiceInfo s in list)
                {
                    string mode = "Automatic";
                    bool shouldRun = true;
                    string[] f;
                    if (saved.TryGetValue(s.Name, out f))
                    {
                        mode = f[1];
                        shouldRun = string.Equals(f[2], "Running", StringComparison.OrdinalIgnoreCase);
                    }
                    ManagementObject mo = FindService(s.Name);
                    if (mo == null) continue;

                    string wantMode = NormalizeMode(mode);
                    if (!string.Equals(s.StartMode, mode, StringComparison.OrdinalIgnoreCase)
                        && !string.Equals(s.StartMode, wantMode, StringComparison.OrdinalIgnoreCase))
                    {
                        uint rv = Invoke(mo, "ChangeStartMode", new object[] { wantMode });
                        lines.Add("恢复自启 " + s.Name + " -> " + wantMode + "：" + RvText(rv));
                        if (rv != 0) ok = false;
                    }
                    if (shouldRun && !s.Running)
                    {
                        uint rv = Invoke(mo, "StartService", null);
                        lines.Add("启动 " + s.Name + "：" + RvText(rv));
                        if (rv == 0) WaitState(mo, "Running", 15000);
                        else if (rv != 10 && rv != 11) ok = false;
                    }
                    mo.Dispose();
                }

                cfg.Set(BackupKey, "");
                RemoveMagicViewAutostart();
                lines.Add("已移除本工具添加的 Magic 视界 开机启动项");
                // bring the HONOR tray back if it is not running
                try
                {
                    bool trayRunning = Process.GetProcessesByName("PCManagerTray").Length > 0
                        || Process.GetProcessesByName("PCManager").Length > 0;
                    string trayExe = @"C:\Program Files\HONOR\PCManager\PCManagerTray.exe";
                    if (!trayRunning && System.IO.File.Exists(trayExe))
                    {
                        Process.Start(trayExe);
                        lines.Add("已启动荣耀电脑管家托盘");
                    }
                }
                catch (Exception ex2) { Log.Write("honorsvc: start tray: " + ex2.Message); }
                lines.Add("已恢复原版荣耀服务；如托盘图标未出现，重新登录或手动打开荣耀电脑管家即可。");
                report = string.Join(Environment.NewLine, lines.ToArray());
                return ok;
            }
            catch (Exception ex)
            {
                report = "恢复失败：" + ex.Message;
                Log.Write("honorsvc: restore: " + ex.Message);
                return false;
            }
        }

        /// <summary>True when at least one HONOR-family service is stopped or disabled (i.e. disabled by us).</summary>
        public static bool AnyDisabled()
        {
            try
            {
                foreach (HonorServiceInfo s in List()) if (s.Disabled) return true;
            }
            catch { }
            return false;
        }

        // Win32_Service reports "Auto" while ChangeStartMode expects "Automatic".
        static string NormalizeMode(string mode)
        {
            if (string.Equals(mode, "Auto", StringComparison.OrdinalIgnoreCase)
                || string.Equals(mode, "Automatic", StringComparison.OrdinalIgnoreCase)) return "Automatic";
            if (string.Equals(mode, "Manual", StringComparison.OrdinalIgnoreCase)) return "Manual";
            if (string.Equals(mode, "Disabled", StringComparison.OrdinalIgnoreCase)) return "Disabled";
            return "Automatic";
        }

        static void WaitState(ManagementObject mo, string want, int timeoutMs)
        {
            int waited = 0;
            while (waited < timeoutMs)
            {
                Thread.Sleep(250); waited += 250;
                try
                {
                    mo.Get();
                    string st = Convert.ToString(mo["State"]);
                    if (string.Equals(st, want, StringComparison.OrdinalIgnoreCase)) return;
                }
                catch { return; }
            }
        }
    }
}
