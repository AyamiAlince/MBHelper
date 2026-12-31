using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Text;
using Microsoft.Win32;

namespace MBHelper
{
    /// <summary>
    /// One line of the one-click checkup. <see cref="Score"/>+<see cref="Deduct"/> always equal
    /// <see cref="Max"/>, so the whole run adds up to 100.
    /// </summary>
    public sealed class CheckItem
    {
        public string Name = "";
        public int Score;      // points earned
        public int Max;        // points this check can contribute
        public string Detail = "";
        public string Fix = "";      // what the user should do / which settings page to open
        public string State = "ok";  // "ok" / "warn" / "bad"
        public int Deduct;           // Max - Score
        public string Action = "";   // alias of Fix, kept for the settings page jump

        public string StateText()
        {
            if (State == "bad") return "异常";
            if (State == "warn") return "注意";
            return "正常";
        }

        /// <summary>"[正常] 磁盘空间：C: 剩余 120.4 GB / 476.9 GB（25%）".</summary>
        public string Line()
        {
            return string.Format("[{0}] {1}：{2}", StateText(), Name, Detail);
        }

        /// <summary>"磁盘空间 18/20 分 — 详情".</summary>
        public string ScoreLine()
        {
            return string.Format("{0} {1}/{2} 分 — {3}", Name, Score, Max, Detail);
        }
    }

    /// <summary>
    /// One-click checkup: eight cheap, read-only probes worth 100 points together.
    /// Every probe is wrapped in try/catch, nothing here needs admin, nothing blocks on
    /// a user prompt, and external tools are killed after a short timeout.
    /// </summary>
    public static class SysCheck
    {
        /// <summary>Total of every check's Max.</summary>
        public const int TotalMax = 100;

        // ---- entry points ----

        /// <summary>Runs all eight checks. Never throws; a broken probe degrades to a note.</summary>
        public static List<CheckItem> RunAll()
        {
            List<CheckItem> list = new List<CheckItem>();
            Add(list, "磁盘空间", DiskItem);
            Add(list, "内存占用", MemoryItem);
            Add(list, "电池健康", BatteryItem);
            Add(list, "启动项", StartupItem);
            Add(list, "系统更新", UpdateItem);
            Add(list, "驱动与设备", DeviceItem);
            Add(list, "第三方驱动", DriverItem);
            Add(list, "温度与风扇", ThermalItem);
            return list;
        }

        /// <summary>Alias of <see cref="RunAll"/>.</summary>
        public static List<CheckItem> Run()
        {
            return RunAll();
        }

        /// <summary>Sum of the points earned by every item (0..100).</summary>
        public static int Score(List<CheckItem> items)
        {
            if (items == null) return 0;
            int s = 0;
            foreach (CheckItem it in items)
            {
                if (it == null) continue;
                s += it.Score;
            }
            if (s < 0) s = 0;
            if (s > TotalMax) s = TotalMax;
            return s;
        }

        /// <summary>Alias of <see cref="Score"/>.</summary>
        public static int TotalScore(List<CheckItem> items)
        {
            return Score(items);
        }

        /// <summary>"优秀" / "良好" / "一般" / "差".</summary>
        public static string Grade(int score)
        {
            if (score >= 90) return "优秀";
            if (score >= 75) return "良好";
            if (score >= 60) return "一般";
            return "差";
        }

        /// <summary>"得分 87 分（良好）：正常 5 项，注意 3 项，异常 0 项".</summary>
        public static string Summary(List<CheckItem> items)
        {
            if (items == null || items.Count == 0) return "尚未体检";
            int ok = 0, warn = 0, bad = 0;
            foreach (CheckItem it in items)
            {
                if (it == null) continue;
                if (it.State == "bad") bad++;
                else if (it.State == "warn") warn++;
                else ok++;
            }
            return string.Format("得分 {0} 分（{1}）：正常 {2} 项，注意 {3} 项，异常 {4} 项",
                Score(items), Grade(Score(items)), ok, warn, bad);
        }

        // ---- plumbing ----

        static void Add(List<CheckItem> list, string name, Func<CheckItem> probe)
        {
            try
            {
                CheckItem it = probe();
                if (it == null)
                {
                    it = Item(name, 10, 0, "ok", "无数据", "");
                }
                if (string.IsNullOrEmpty(it.Name)) it.Name = name;
                if (it.Action.Length == 0) it.Action = it.Fix;
                list.Add(it);
            }
            catch (Exception ex)
            {
                Log.Write("checkup: " + name + " 失败: " + ex.Message);
                // a probe that dies is a bug, not a machine fault: keep the points, say why
                list.Add(Item(name, 10, 0, "ok", "检查未完成（" + ex.Message + "）", ""));
            }
        }

        static CheckItem Item(string name, int max, int lost, string state, string detail, string fix)
        {
            CheckItem it = new CheckItem();
            it.Name = name;
            it.Max = max;
            it.Deduct = lost < 0 ? 0 : (lost > max ? max : lost);
            it.Score = max - it.Deduct;
            it.State = state;
            it.Detail = detail;
            it.Fix = fix;
            it.Action = fix;
            return it;
        }

        /// <summary>Runs a console tool with a hard timeout; never hangs the checkup.</summary>
        static string RunTool(string exe, string args, int timeoutMs, out int exitCode)
        {
            exitCode = -1;
            StringBuilder sb = new StringBuilder();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (Process p = new Process())
                {
                    p.StartInfo = psi;
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) lock (sb) { sb.AppendLine(e.Data); }
                    };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                    {
                        if (e.Data != null) lock (sb) { sb.AppendLine(e.Data); }
                    };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        Log.Write("checkup: " + exe + " 超时（" + timeoutMs + " ms），已结束");
                    }
                    p.WaitForExit(2000);
                    try { exitCode = p.ExitCode; } catch { }
                }
            }
            catch (Exception ex)
            {
                Log.Write("checkup: 启动 " + exe + " 失败: " + exe + " " + ex.Message);
            }
            lock (sb) { return sb.ToString(); }
        }

        static bool LooksLikeAdminDenied(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string[] marks = new string[]
            {
                "拒绝访问", "需要提升", "权限不足", "Access is denied", "Access denied",
                "requires elevation", "administrator", "管理员"
            };
            foreach (string m in marks)
                if (text.IndexOf(m, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        // ---- 1. 磁盘空间 (20) ----

        static CheckItem DiskItem()
        {
            const int max = 20;
            try
            {
                string root = null;
                try { root = Path.GetPathRoot(Environment.SystemDirectory); }
                catch { }
                if (string.IsNullOrEmpty(root)) root = Path.GetPathRoot(Path.GetTempPath());
                DriveInfo d = new DriveInfo(root);
                long free = d.AvailableFreeSpace;
                long total = d.TotalSize;
                double freeGb = free / 1073741824.0;
                double totalGb = total / 1073741824.0;
                double pct = total > 0 ? free * 100.0 / total : 0.0;
                string detail = string.Format("{0} 剩余 {1:0.0} GB / {2:0.0} GB（{3:0}%）", d.Name, freeGb, totalGb, pct);
                if (free < 10L * 1024 * 1024 * 1024)
                    return Item("磁盘空间", max, 20, "bad", detail + "，低于 10 GB", "cleanup");
                if (pct < 20.0)
                    return Item("磁盘空间", max, 8, "warn", detail + "，剩余不足 20%", "cleanup");
                return Item("磁盘空间", max, 0, "ok", detail, "cleanup");
            }
            catch (Exception ex)
            {
                return Item("磁盘空间", max, 0, "ok", "无法读取系统盘（" + ex.Message + "）", "cleanup");
            }
        }

        // ---- 2. 内存占用 (10) ----

        static CheckItem MemoryItem()
        {
            const int max = 10;
            try
            {
                long totalKb, freeKb;
                if (!SysInfo.MemoryKb(out totalKb, out freeKb) || totalKb <= 0)
                    return Item("内存占用", max, 0, "ok", "无法读取内存状态", "process");
                double usedPct = (totalKb - freeKb) * 100.0 / totalKb;
                string detail = string.Format("已用 {0:0}%（可用 {1:0.0} GB / 共 {2:0.0} GB）",
                    usedPct, freeKb / 1048576.0, totalKb / 1048576.0);
                if (usedPct >= 90.0)
                    return Item("内存占用", max, 10, "warn", detail + "，高于 90%", "process");
                return Item("内存占用", max, 0, "ok", detail, "process");
            }
            catch (Exception ex)
            {
                return Item("内存占用", max, 0, "ok", "无法读取内存状态（" + ex.Message + "）", "process");
            }
        }

        // ---- 3. 电池健康 (15) ----

        static CheckItem BatteryItem()
        {
            const int max = 15;
            try
            {
                BatteryHealthInfo b = SysInfo.BatteryHealth();
                if (b.Design <= 0 || b.Full <= 0)
                    return Item("电池健康", max, 0, "ok", "无电池容量信息（该机型不支持或需管理员）", "sysinfo");
                string detail = string.Format("健康度 {0:0.0}%（满充 {1} mWh / 设计 {2} mWh", b.HealthPercent, b.Full, b.Design);
                detail += b.Cycles > 0 ? string.Format("，循环 {0} 次）", b.Cycles) : "）";
                if (b.HealthPercent < 70.0)
                    return Item("电池健康", max, 15, "bad", detail + "，低于 70%", "sysinfo");
                if (b.HealthPercent < 85.0)
                    return Item("电池健康", max, 7, "warn", detail + "，低于 85%", "sysinfo");
                return Item("电池健康", max, 0, "ok", detail, "sysinfo");
            }
            catch (Exception ex)
            {
                return Item("电池健康", max, 0, "ok", "无法读取电池容量（" + ex.Message + "）", "sysinfo");
            }
        }

        // ---- 4. 启动项 (10) ----

        static CheckItem StartupItem()
        {
            const int max = 10;
            int user = 0, system = 0, enabledCount = 0;
            int total = -1;
            string extra = "";
            List<string> names = new List<string>();
            try
            {
                // StartupItems is the shared enumerator; fall back to plain registry counting
                // if it ever becomes unavailable.
                List<StartupEntry> entries = StartupItems.List();
                if (entries != null)
                {
                    total = entries.Count;
                    foreach (StartupEntry e in entries)
                    {
                        if (e == null) continue;
                        if (e.Scope == "machine") system++; else user++;
                        if (e.Enabled) enabledCount++;
                        if (names.Count < 6 && !string.IsNullOrEmpty(e.Name)) names.Add(e.Name);
                    }
                }
            }
            catch (Exception ex) { Log.Write("checkup: startup list: " + ex.Message); }
            if (total < 0)
            {
                total = CountStartupFallback(out user, out system);
                enabledCount = total;
                extra = "（注册表统计）";
            }
            string detail = string.Format("共 {0} 项（已启用 {1}，已禁用 {2}；用户 {3} / 系统 {4}）{5}",
                total, enabledCount, total - enabledCount, user, system, extra);
            if (names.Count > 0) detail += "，例如：" + string.Join("、", names.ToArray());
            // only enabled entries actually run at logon; disabled ones are just history
            if (enabledCount > 15)
                return Item("启动项", max, 10, "bad", detail, "startup");
            if (enabledCount > 8)
                return Item("启动项", max, 5, "warn", detail, "startup");
            return Item("启动项", max, 0, "ok", detail, "startup");
        }

        static int CountRunValues(RegistryKey root, string sub)
        {
            try
            {
                using (RegistryKey k = root.OpenSubKey(sub))
                {
                    if (k == null) return 0;
                    return k.ValueCount;
                }
            }
            catch { return 0; }
        }

        static int CountStartupFallback(out int user, out int system)
        {
            user = 0;
            system = 0;
            user += CountRunValues(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run");
            user += CountRunValues(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\RunOnce");
            system += CountRunValues(Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run");
            system += CountRunValues(Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\RunOnce");
            system += CountRunValues(Registry.LocalMachine, @"Software\Wow6432Node\Microsoft\Windows\CurrentVersion\Run");
            try
            {
                string uf = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
                if (!string.IsNullOrEmpty(uf) && Directory.Exists(uf)) user += Directory.GetFiles(uf, "*.lnk").Length;
                string cf = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
                if (!string.IsNullOrEmpty(cf) && Directory.Exists(cf)) system += Directory.GetFiles(cf, "*.lnk").Length;
            }
            catch { }
            return user + system;
        }

        // ---- 5. 系统更新 / 待重启 (8) ----

        static bool PendingReboot()
        {
            try
            {
                string[] subKeys = new string[]
                {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired",
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending",
                };
                foreach (string s in subKeys)
                {
                    try
                    {
                        using (RegistryKey k = Registry.LocalMachine.OpenSubKey(s))
                            if (k != null) return true;
                    }
                    catch { }
                }
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager"))
                {
                    if (k != null)
                    {
                        string[] v = k.GetValue("PendingFileRenameOperations") as string[];
                        if (v != null && v.Length > 0) return true;
                    }
                }
            }
            catch (Exception ex) { Log.Write("checkup: reboot flag: " + ex.Message); }
            return false;
        }

        static CheckItem UpdateItem()
        {
            const int max = 8;
            bool pending = false;
            int qfe = -1;
            string last = "";
            try { pending = PendingReboot(); }
            catch { }
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\cimv2",
                    "SELECT HotFixID, InstalledOn FROM Win32_QuickFixEngineering"))
                using (ManagementObjectCollection col = s.Get())
                {
                    qfe = 0;
                    foreach (ManagementObject mo in col)
                    {
                        try
                        {
                            qfe++;
                            string on = Convert.ToString(mo["InstalledOn"]);
                            if (!string.IsNullOrEmpty(on))
                            {
                                if (last.Length == 0 || string.Compare(on, last, StringComparison.Ordinal) > 0) last = on;
                            }
                        }
                        finally { mo.Dispose(); }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("checkup: qfe: " + ex.Message);
                qfe = -1;
            }

            string detail = pending ? "有待完成的重启（更新或驱动已就绪）" : "无待重启项";
            if (qfe > 0) detail += string.Format("；已安装 {0} 个系统补丁", qfe);
            else if (qfe == 0) detail += "；未读到补丁记录";
            if (last.Length > 0) detail += "，最近 " + last;
            if (pending) return Item("系统更新", max, 8, "warn", detail, "windowsupdate");
            return Item("系统更新", max, 0, "ok", detail, "windowsupdate");
        }

        // ---- 6. 驱动与设备 (12) ----

        static int CountPnpProblems(string output, out bool parsed)
        {
            parsed = false;
            if (string.IsNullOrEmpty(output)) return 0;
            string[] lines = output.Replace("\r", "").Split('\n');
            int n = 0;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("Instance ID:", StringComparison.OrdinalIgnoreCase) ||
                    line.StartsWith("实例 ID:", StringComparison.Ordinal) ||
                    line.StartsWith("实例ID:", StringComparison.Ordinal) ||
                    line.StartsWith("執行個體 ID:", StringComparison.Ordinal))
                {
                    n++;
                    parsed = true;
                }
            }
            if (!parsed)
            {
                if (output.IndexOf("No matching devices", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    output.IndexOf("未找到", StringComparison.Ordinal) >= 0 ||
                    output.IndexOf("找不到", StringComparison.Ordinal) >= 0)
                {
                    parsed = true;
                    n = 0;
                }
            }
            return n;
        }

        static CheckItem DeviceItem()
        {
            const int max = 12;
            int count = -1;
            string source = "";
            int exit;
            string outp = RunTool("pnputil.exe", "/enum-devices /problem", 6000, out exit);
            if (exit == 0 && !LooksLikeAdminDenied(outp))
            {
                bool parsed;
                int n = CountPnpProblems(outp, out parsed);
                if (parsed) { count = n; source = "pnputil"; }
            }
            if (count < 0)
            {
                int wmi = DeviceDiag.CountErrors();
                if (wmi >= 0) { count = wmi; source = "WMI"; }
            }
            if (count < 0)
                return Item("驱动与设备", max, 0, "warn", "需要管理员", "sysinfo");

            // Disabled (22) and not-connected (45) devices show up in the same query but
            // are deliberate states, not faults — only real error codes cost points.
            List<DeviceIssue> issues = DeviceDiag.ProblemDevices();
            int severe = 0, disabled = 0;
            string severeText = "", otherText = "";
            foreach (DeviceIssue d in issues)
            {
                if (d.ErrorCode == 22 || d.ErrorCode == 45)
                {
                    disabled++;
                    if (disabled <= 3) otherText += (otherText.Length == 0 ? "：" : "；") + d.Name + "（" + d.Error + "）";
                    continue;
                }
                severe++;
                if (severe <= 3) severeText += (severe == 1 ? "：" : "；") + d.Line();
            }

            if (severe > 0)
            {
                string detail = string.Format("{0} 个设备异常（{1}）{2}", severe, source, severeText);
                if (disabled > 0) detail += string.Format("；另有 {0} 个已禁用/未连接", disabled);
                return Item("驱动与设备", max, severe >= 3 ? 12 : 8, severe >= 3 ? "bad" : "warn", detail, "sysinfo");
            }
            if (disabled > 0)
                return Item("驱动与设备", max, 0, "ok",
                    string.Format("无异常设备；{0} 个已禁用/未连接{1}", disabled, otherText), "sysinfo");
            return Item("驱动与设备", max, 0, "ok", "设备管理器无异常设备（" + source + "）", "sysinfo");
        }

        // ---- 7. 第三方驱动 (10) ----

        static CheckItem DriverItem()
        {
            const int max = 10;
            try
            {
                List<DriverInfo> tp = DeviceDiag.ThirdPartyDrivers(0);
                if (tp == null) return Item("第三方驱动", max, 0, "ok", "无法读取驱动清单", "sysinfo");
                int n = tp.Count;
                string detail = string.Format("已注册 {0} 个第三方驱动", n);
                int shown = 0;
                foreach (DriverInfo d in tp)
                {
                    if (shown >= 3) break;
                    detail += (shown == 0 ? "：" : "；") + d.Device;
                    shown++;
                }
                if (n > 60) return Item("第三方驱动", max, 10, "bad", detail + "（偏多，注意来源）", "sysinfo");
                if (n > 40) return Item("第三方驱动", max, 5, "warn", detail + "（偏多，注意来源）", "sysinfo");
                return Item("第三方驱动", max, 0, "ok", detail, "sysinfo");
            }
            catch (Exception ex)
            {
                return Item("第三方驱动", max, 0, "ok", "无法读取驱动清单（" + ex.Message + "）", "sysinfo");
            }
        }

        // ---- 8. 温度与风扇 (15) ----

        static CheckItem ThermalItem()
        {
            const int max = 15;
            string err;
            bool bios = false;
            try { bios = Bios.IsAvailable(out err); }
            catch (Exception ex) { err = ex.Message; }
            if (!bios)
            {
                if (LooksLikeAdminDenied(err))
                    return Item("温度与风扇", max, 0, "warn", "需要管理员（BIOS 传感器不可用：" + err.Trim() + "）", "sysinfo");
                return Item("温度与风扇", max, 0, "ok",
                    "BIOS 传感器不可用（" + (err == null ? "未知原因" : err.Trim()) + "）", "sysinfo");
            }

            int cpu = int.MinValue, gpu = int.MinValue, fan0 = -1, fan1 = -1;
            try { cpu = Bios.GetTemperature(Bios.SENSOR_CPU); } catch { }
            try { gpu = Bios.GetTemperature(Bios.SENSOR_GPU); } catch { }
            try { fan0 = Bios.GetFanRpm(0); } catch { }
            try { fan1 = Bios.GetFanRpm(1); } catch { }

            if (cpu == int.MinValue)
                return Item("温度与风扇", max, 0, "ok", "未读到 CPU 温度（该机型未暴露该传感器）", "sysinfo");

            string detail = string.Format("CPU {0} °C", cpu);
            if (gpu != int.MinValue) detail += string.Format("，核显 {0} °C", gpu);
            if (fan0 >= 0) detail += string.Format("，风扇1 {0} rpm", fan0);
            if (fan1 > 0) detail += string.Format("，风扇2 {0} rpm", fan1);

            if (cpu >= 90) return Item("温度与风扇", max, 15, "bad", detail + "（过热）", "fan");
            if (cpu >= 80) return Item("温度与风扇", max, 7, "warn", detail + "（偏高）", "fan");
            return Item("温度与风扇", max, 0, "ok", detail, "fan");
        }
    }
}
