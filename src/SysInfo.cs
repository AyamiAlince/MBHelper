using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MBHelper
{
    /// <summary>
    /// Battery design capacity, full-charge capacity and cycle count (root\WMI).
    /// Capacities are mWh. Values stay 0 when the battery does not implement the class.
    /// </summary>
    public sealed class BatteryHealthInfo
    {
        public long Design;
        public long Full;
        public long Cycles;
        public double HealthPercent;
    }

    /// <summary>
    /// One read-only snapshot of this machine. Every field is a plain value so the
    /// settings window can bind to it directly; nothing here allocates handles.
    /// </summary>
    public sealed class SysInfoSnapshot
    {
        public string CpuName = "";
        public int CpuCores;
        public int CpuThreads;
        public int CpuClockMhz;

        public long RamTotalBytes;
        public long RamFreeBytes;
        public long RamUsedBytes;

        public string DiskName = "";
        public long DiskTotalBytes;
        public long DiskFreeBytes;

        public List<string> Gpus = new List<string>();
        public string GpuNames = "";

        public string OsName = "";
        public string OsDisplayVersion = "";
        public string OsBuild = "";

        public string MachineManufacturer = "";
        public string MachineModel = "";

        public string BiosVersion = "";
        public string BiosDate = "";

        public TimeSpan Uptime = TimeSpan.Zero;

        public BatteryHealthInfo Batt = new BatteryHealthInfo();
        public int BatteryPercent = -1;
        public bool OnAc;
        public bool Charging;

        /// <summary>Full-charge capacity as a percentage of design capacity (84.7 on this machine); 0 when unknown.</summary>
        public double HealthPercent()
        {
            if (Batt == null || Batt.Design <= 0 || Batt.Full <= 0) return 0.0;
            double p = Batt.Full * 100.0 / Batt.Design;
            return p > 100.0 ? 100.0 : p;
        }

        /// <summary>"3 天 4 小时 12 分" / "4 小时 12 分" / "12 分".</summary>
        public string UptimeText()
        {
            long days = (long)Uptime.TotalDays;
            int hours = Uptime.Hours, minutes = Uptime.Minutes;
            if (days > 0) return string.Format("{0} 天 {1} 小时 {2} 分", days, hours, minutes);
            if (hours > 0) return string.Format("{0} 小时 {1} 分", hours, minutes);
            return string.Format("{0} 分", minutes);
        }

        /// <summary>"已用 6.1 GB / 共 15.4 GB（可用 9.3 GB）".</summary>
        public string RamText()
        {
            double total = RamTotalBytes / 1073741824.0;
            double free = RamFreeBytes / 1073741824.0;
            double used = RamUsedBytes / 1073741824.0;
            return string.Format("已用 {0:0.0} GB / 共 {1:0.0} GB（可用 {2:0.0} GB）", used, total, free);
        }

        /// <summary>"29.1 GB 可用 / 476.9 GB".</summary>
        public string DiskText()
        {
            double free = DiskFreeBytes / 1073741824.0;
            double total = DiskTotalBytes / 1073741824.0;
            return string.Format("{0} {1:0.0} GB 可用 / {2:0.0} GB", DiskName, free, total);
        }
    }

    /// <summary>
    /// Machine inventory + battery health. Every entry point is static, read-only,
    /// safe to call from Task.Run, and swallows its own exceptions.
    /// </summary>
    public static class SysInfo
    {
        const long KB = 1024L;
        const double GB = 1073741824.0;

        [DllImport("kernel32.dll")]
        static extern long GetTickCount64();

        // ---- WMI helpers: one property at a time ----
        // The root\WMI battery classes reject WQL that names several properties at once
        // ("invalid query"), so every caller asks for exactly the property it needs.

        static object WmiOne(string ns, string query, string prop)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(ns, query))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        try
                        {
                            object v = mo[prop];
                            if (v == null) continue;
                            if (v is DBNull) continue;
                            return v;
                        }
                        finally { mo.Dispose(); }
                    }
                }
            }
            catch (Exception ex) { Log.Write("sysinfo wmi (" + ns + "): " + ex.Message); }
            return null;
        }

        static string WmiStr(string ns, string query, string prop)
        {
            object v = WmiOne(ns, query, prop);
            if (v == null) return "";
            string s = Convert.ToString(v, CultureInfo.InvariantCulture);
            return s == null ? "" : s.Trim();
        }

        static long WmiLong(string ns, string query, string prop)
        {
            object v = WmiOne(ns, query, prop);
            if (v == null) return 0;
            try { return Convert.ToInt64(v, CultureInfo.InvariantCulture); }
            catch { return 0; }
        }

        /// <summary>WMI CIM datetime ("20230915000000.000000+000") to "2023-09-15"; empty when unparsable.</summary>
        static string WmiDate(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            try
            {
                if (raw.Length >= 8)
                {
                    int y, m, d;
                    if (int.TryParse(raw.Substring(0, 4), out y) &&
                        int.TryParse(raw.Substring(4, 2), out m) &&
                        int.TryParse(raw.Substring(6, 2), out d))
                        return new DateTime(y, m, d).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                }
            }
            catch { }
            return raw;
        }

        /// <summary>
        /// Battery design / full-charge capacity and cycle count. Class/field access needs no
        /// admin on this machine; when a class is absent or blocked the field stays 0.
        /// </summary>
        public static BatteryHealthInfo BatteryHealth()
        {
            BatteryHealthInfo b = new BatteryHealthInfo();
            try
            {
                b.Design = WmiLong(@"root\WMI", "SELECT DesignedCapacity FROM BatteryStaticData", "DesignedCapacity");
                b.Full = WmiLong(@"root\WMI", "SELECT FullChargedCapacity FROM BatteryFullChargedCapacity", "FullChargedCapacity");
                b.Cycles = WmiLong(@"root\WMI", "SELECT CycleCount FROM BatteryCycleCount", "CycleCount");
                if (b.Design > 0 && b.Full > 0)
                {
                    double p = b.Full * 100.0 / b.Design;
                    b.HealthPercent = p > 100.0 ? 100.0 : p;
                }
            }
            catch (Exception ex) { Log.Write("sysinfo battery: " + ex.Message); }
            return b;
        }

        /// <summary>Physical memory in KB from Win32_OperatingSystem; false when unreadable.</summary>
        public static bool MemoryKb(out long totalKb, out long freeKb)
        {
            totalKb = 0;
            freeKb = 0;
            try
            {
                totalKb = WmiLong(@"root\cimv2", "SELECT TotalVisibleMemorySize FROM Win32_OperatingSystem", "TotalVisibleMemorySize");
                freeKb = WmiLong(@"root\cimv2", "SELECT FreePhysicalMemory FROM Win32_OperatingSystem", "FreePhysicalMemory");
                return totalKb > 0;
            }
            catch (Exception ex)
            {
                Log.Write("sysinfo memory: " + ex.Message);
                return false;
            }
        }

        static long UptimeTicks()
        {
            try
            {
                long t = GetTickCount64();
                if (t > 0) return t;
            }
            catch { }
            try { return Environment.TickCount; } catch { return 0; }
        }

        /// <summary>Full snapshot. Never throws; unreadable fields stay empty/0.</summary>
        public static SysInfoSnapshot Snapshot()
        {
            SysInfoSnapshot s = new SysInfoSnapshot();

            try
            {
                s.CpuName = WmiStr(@"root\cimv2", "SELECT Name FROM Win32_Processor", "Name");
                s.CpuCores = (int)WmiLong(@"root\cimv2", "SELECT NumberOfCores FROM Win32_Processor", "NumberOfCores");
                s.CpuThreads = (int)WmiLong(@"root\cimv2", "SELECT NumberOfLogicalProcessors FROM Win32_Processor", "NumberOfLogicalProcessors");
                s.CpuClockMhz = (int)WmiLong(@"root\cimv2", "SELECT MaxClockSpeed FROM Win32_Processor", "MaxClockSpeed");
            }
            catch (Exception ex) { Log.Write("sysinfo cpu: " + ex.Message); }

            try
            {
                long totalKb = WmiLong(@"root\cimv2", "SELECT TotalVisibleMemorySize FROM Win32_OperatingSystem", "TotalVisibleMemorySize");
                long freeKb = WmiLong(@"root\cimv2", "SELECT FreePhysicalMemory FROM Win32_OperatingSystem", "FreePhysicalMemory");
                s.RamTotalBytes = totalKb * KB;
                s.RamFreeBytes = freeKb * KB;
                s.RamUsedBytes = s.RamTotalBytes - s.RamFreeBytes;
                if (s.RamUsedBytes < 0) s.RamUsedBytes = 0;
                s.OsName = WmiStr(@"root\cimv2", "SELECT Caption FROM Win32_OperatingSystem", "Caption");
                s.OsBuild = WmiStr(@"root\cimv2", "SELECT BuildNumber FROM Win32_OperatingSystem", "BuildNumber");
            }
            catch (Exception ex) { Log.Write("sysinfo memory: " + ex.Message); }

            try
            {
                string root = null;
                try { root = Path.GetPathRoot(Environment.SystemDirectory); }
                catch { }
                if (string.IsNullOrEmpty(root)) root = Path.GetPathRoot(Path.GetTempPath());
                if (!string.IsNullOrEmpty(root))
                {
                    DriveInfo d = new DriveInfo(root);
                    s.DiskName = d.Name;
                    s.DiskTotalBytes = d.TotalSize;
                    s.DiskFreeBytes = d.AvailableFreeSpace;
                }
            }
            catch (Exception ex) { Log.Write("sysinfo disk: " + ex.Message); }

            try
            {
                using (ManagementObjectSearcher q = new ManagementObjectSearcher(@"root\cimv2", "SELECT Name FROM Win32_VideoController"))
                using (ManagementObjectCollection col = q.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        try
                        {
                            string n = Convert.ToString(mo["Name"]);
                            if (string.IsNullOrEmpty(n)) continue;
                            n = n.Trim();
                            s.Gpus.Add(n);
                            s.GpuNames = s.GpuNames.Length == 0 ? n : s.GpuNames + "; " + n;
                        }
                        finally { mo.Dispose(); }
                    }
                }
            }
            catch (Exception ex) { Log.Write("sysinfo gpu: " + ex.Message); }

            try
            {
                s.MachineManufacturer = WmiStr(@"root\cimv2", "SELECT Manufacturer FROM Win32_ComputerSystem", "Manufacturer");
                s.MachineModel = WmiStr(@"root\cimv2", "SELECT Model FROM Win32_ComputerSystem", "Model");
            }
            catch (Exception ex) { Log.Write("sysinfo model: " + ex.Message); }

            try
            {
                s.BiosVersion = WmiStr(@"root\cimv2", "SELECT SMBIOSBIOSVersion FROM Win32_BIOS", "SMBIOSBIOSVersion");
                s.BiosDate = WmiDate(WmiStr(@"root\cimv2", "SELECT ReleaseDate FROM Win32_BIOS", "ReleaseDate"));
            }
            catch (Exception ex) { Log.Write("sysinfo bios: " + ex.Message); }

            // OS marketing name (DisplayVersion) only lives in the registry.
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (k != null)
                    {
                        object dv = k.GetValue("DisplayVersion");
                        if (dv != null) s.OsDisplayVersion = Convert.ToString(dv).Trim();
                        if (string.IsNullOrEmpty(s.OsName))
                        {
                            object pn = k.GetValue("ProductName");
                            if (pn != null) s.OsName = Convert.ToString(pn).Trim();
                        }
                        if (string.IsNullOrEmpty(s.OsBuild))
                        {
                            object cb = k.GetValue("CurrentBuild");
                            if (cb != null) s.OsBuild = Convert.ToString(cb).Trim();
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("sysinfo os: " + ex.Message); }

            try
            {
                long ticks = UptimeTicks();
                if (ticks > 0) s.Uptime = TimeSpan.FromMilliseconds(ticks);
            }
            catch { }

            try
            {
                s.Batt = BatteryHealth();
                bool ac, charging;
                int pct = Battery.Percent(out ac, out charging);
                s.BatteryPercent = pct;
                s.OnAc = ac;
                s.Charging = charging;
            }
            catch (Exception ex) { Log.Write("sysinfo battery live: " + ex.Message); }

            return s;
        }

        /// <summary>
        /// Key/value lines for the settings window's "系统信息" page. Ordered as displayed.
        /// </summary>
        public static List<KeyValuePair<string, string>> Collect()
        {
            List<KeyValuePair<string, string>> r = new List<KeyValuePair<string, string>>();
            try
            {
                SysInfoSnapshot s = Snapshot();

                r.Add(new KeyValuePair<string, string>("CPU", s.CpuName.Length == 0 ? "—" : s.CpuName));
                string core = s.CpuCores > 0 || s.CpuThreads > 0
                    ? string.Format("{0} 核 / {1} 线程", s.CpuCores, s.CpuThreads)
                    : "—";
                if (s.CpuClockMhz > 0) core += string.Format("，{0:0.0} GHz", s.CpuClockMhz / 1000.0);
                r.Add(new KeyValuePair<string, string>("核心/线程", core));

                r.Add(new KeyValuePair<string, string>("内存", s.RamTotalBytes > 0 ? s.RamText() : "—"));
                r.Add(new KeyValuePair<string, string>("显卡", s.GpuNames.Length == 0 ? "—" : s.GpuNames));

                string board = (s.MachineManufacturer + " " + s.MachineModel).Trim();
                r.Add(new KeyValuePair<string, string>("机型", board.Length == 0 ? "—" : board));

                string bios = s.BiosVersion.Length == 0 ? "—" : s.BiosVersion;
                if (s.BiosDate.Length > 0) bios += " / " + s.BiosDate;
                r.Add(new KeyValuePair<string, string>("BIOS", bios));

                string os = s.OsName.Length == 0 ? "—" : s.OsName;
                if (s.OsDisplayVersion.Length > 0) os += " " + s.OsDisplayVersion;
                if (s.OsBuild.Length > 0) os += " (Build " + s.OsBuild + ")";
                r.Add(new KeyValuePair<string, string>("系统", os));

                r.Add(new KeyValuePair<string, string>("运行时长", s.UptimeText()));

                // every fixed drive, not just the system one
                try
                {
                    foreach (DriveInfo d in DriveInfo.GetDrives())
                    {
                        try
                        {
                            if (!d.IsReady) continue;
                            if (d.DriveType != DriveType.Fixed) continue;
                            r.Add(new KeyValuePair<string, string>("磁盘 " + d.Name,
                                string.Format("{0:0.0} GB 可用 / {1:0.0} GB", d.AvailableFreeSpace / GB, d.TotalSize / GB)));
                        }
                        catch { }
                    }
                }
                catch { }

                BatteryHealthInfo b = s.Batt;
                string bh = "—";
                if (s.HealthPercent() > 0)
                {
                    bh = string.Format("{0:0.0}%（满充 {1} mWh / 设计 {2} mWh", s.HealthPercent(), b.Full, b.Design);
                    bh += b.Cycles > 0 ? string.Format("，循环 {0} 次）", b.Cycles) : "）";
                }
                r.Add(new KeyValuePair<string, string>("电池健康", bh));

                if (s.BatteryPercent >= 0)
                {
                    string live = string.Format("{0}%（{1}{2}）", s.BatteryPercent,
                        s.OnAc ? "外接电源" : "电池供电", s.Charging ? "，充电中" : "");
                    r.Add(new KeyValuePair<string, string>("电池电量", live));
                }
            }
            catch (Exception ex) { Log.Write("sysinfo collect: " + ex.Message); }
            return r;
        }
    }
}
