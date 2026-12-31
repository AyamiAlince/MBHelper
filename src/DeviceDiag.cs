using System;
using System.Collections.Generic;
using System.Management;

namespace MBHelper
{
    /// <summary>One device with a non-zero ConfigManagerErrorCode (yellow mark in Device Manager).</summary>
    public sealed class DeviceIssue
    {
        public string Name = "";
        public string Class = "";
        public string Status = "";
        public string Error = "";
        public int ErrorCode;

        public string Line()
        {
            return string.Format("{0}（{1}，{2}）— {3}", Name, Class, Status, Error);
        }

        /// <summary>"名称 | 类别 | 错误码 | 说明" one-liner for reports.</summary>
        public string Pipe()
        {
            return string.Format("{0} | {1} | {2} | {3}", Name, Class, ErrorCode, Error);
        }
    }

    /// <summary>One installed signed driver row (Win32_PnPSignedDriver subset).</summary>
    public sealed class DriverInfo
    {
        public string Device = "";
        public string Provider = "";
        public string Version = "";
        public string Date = "";
        public string Inf = "";

        public string Line()
        {
            return string.Format("{0} | {1} | {2} | {3}", Device, Provider, Version, Date);
        }
    }

    /// <summary>
    /// Read-only device/driver inventory over WMI (root\cimv2). No admin needed;
    /// never throws out of a public method.
    /// </summary>
    public static class DeviceDiag
    {
        /// <summary>Devices where ConfigManagerErrorCode &lt;&gt; 0. Empty list when the query fails.</summary>
        public static List<DeviceIssue> ProblemDevices()
        {
            List<DeviceIssue> list = new List<DeviceIssue>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\cimv2",
                    "SELECT Name, PNPClass, Status, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        try
                        {
                            int code = 0;
                            try { code = Convert.ToInt32(mo["ConfigManagerErrorCode"]); }
                            catch { }
                            DeviceIssue d = new DeviceIssue();
                            d.Name = Convert.ToString(mo["Name"]);
                            d.Class = Convert.ToString(mo["PNPClass"]);
                            d.Status = Convert.ToString(mo["Status"]);
                            d.ErrorCode = code;
                            d.Error = ErrorText(code);
                            if (d.Name.Length == 0) d.Name = "（未命名设备）";
                            list.Add(d);
                        }
                        finally { mo.Dispose(); }
                    }
                }
                list.Sort(delegate(DeviceIssue a, DeviceIssue b)
                {
                    if (a.ErrorCode != b.ErrorCode) return a.ErrorCode.CompareTo(b.ErrorCode);
                    return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                });
            }
            catch (Exception ex) { Log.Write("devdiag: problem devices: " + ex.Message); }
            return list;
        }

        /// <summary>Count of problem devices; -1 when the WMI query itself failed (treat as unknown).</summary>
        public static int CountErrors()
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\cimv2",
                    "SELECT ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0"))
                using (ManagementObjectCollection col = s.Get())
                {
                    int n = 0;
                    foreach (ManagementObject mo in col)
                    {
                        mo.Dispose();
                        n++;
                    }
                    return n;
                }
            }
            catch (Exception ex)
            {
                Log.Write("devdiag: count: " + ex.Message);
                return -1;
            }
        }

        /// <summary>Signed drivers Windows has registered (one row per device function).</summary>
        public static List<DriverInfo> Drivers()
        {
            List<DriverInfo> list = new List<DriverInfo>();
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(@"root\cimv2",
                    "SELECT DeviceName, DriverProviderName, DriverVersion, DriverDate, InfName FROM Win32_PnPSignedDriver"))
                using (ManagementObjectCollection col = s.Get())
                {
                    foreach (ManagementObject mo in col)
                    {
                        try
                        {
                            string dev = Convert.ToString(mo["DeviceName"]);
                            if (string.IsNullOrEmpty(dev)) continue;
                            DriverInfo d = new DriverInfo();
                            d.Device = dev;
                            d.Provider = Convert.ToString(mo["DriverProviderName"]);
                            d.Version = Convert.ToString(mo["DriverVersion"]);
                            d.Date = Convert.ToString(mo["DriverDate"]);
                            d.Inf = Convert.ToString(mo["InfName"]);
                            if (d.Date.Length >= 8)
                            {
                                string raw = d.Date;
                                d.Date = raw.Substring(0, 4) + "-" + raw.Substring(4, 2) + "-" + raw.Substring(6, 2);
                            }
                            list.Add(d);
                        }
                        finally { mo.Dispose(); }
                    }
                }
                list.Sort(delegate(DriverInfo a, DriverInfo b)
                {
                    return string.Compare(a.Device, b.Device, StringComparison.CurrentCultureIgnoreCase);
                });
            }
            catch (Exception ex) { Log.Write("devdiag: drivers: " + ex.Message); }
            return list;
        }

        /// <summary>True when the provider string looks like a Microsoft inbox driver.</summary>
        public static bool IsMicrosoft(DriverInfo d)
        {
            if (d == null) return false;
            string p = d.Provider;
            if (string.IsNullOrEmpty(p)) return false;
            return p.IndexOf("Microsoft", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Third-party (non-Microsoft) drivers, at most <paramref name="max"/> rows (0 = all).</summary>
        public static List<DriverInfo> ThirdPartyDrivers(int max)
        {
            List<DriverInfo> all = Drivers();
            List<DriverInfo> r = new List<DriverInfo>();
            foreach (DriverInfo d in all)
            {
                if (IsMicrosoft(d)) continue;
                if (d.Device.Length == 0) continue;
                r.Add(d);
                if (max > 0 && r.Count >= max) break;
            }
            return r;
        }

        /// <summary>Human readable ConfigManagerErrorCode.</summary>
        public static string ErrorText(int code)
        {
            switch (code)
            {
                case 0: return "正常";
                case 1: return "设备配置错误";
                case 3: return "驱动损坏";
                case 10: return "无法启动";
                case 12: return "资源不足";
                case 14: return "需重启后才能工作";
                case 18: return "需重新安装驱动";
                case 19: return "注册表配置损坏";
                case 21: return "正在移除";
                case 22: return "已被禁用";
                case 24: return "设备不存在/未安装";
                case 28: return "未安装驱动";
                case 29: return "固件未提供所需资源";
                case 31: return "系统无法加载该设备的驱动";
                case 32: return "驱动启动失败";
                case 37: return "驱动初始化失败";
                case 39: return "驱动损坏或缺失";
                case 43: return "设备已被系统停止（错误 43）";
                case 45: return "当前未连接";
                default: return "错误码 " + code;
            }
        }
    }
}
