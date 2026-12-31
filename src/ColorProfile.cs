using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace MBHelper
{
    /// <summary>
    /// 自动亮度（电源策略通道优先，WMI ALS 通道兜底）。
    /// 通道 1：电源方案里 ADAPTBRIGHT（显示子组 SUB_VIDEO）；通道 2：WmiSetALSBrightnessState（待实机验证）。
    /// 全部返回 int/bool，内部 try/catch + Log.Write。
    /// </summary>
    static class AutoBrightness
    {
        static readonly Guid SubVideo = new Guid("7516b95f-f776-4464-8c53-06167f40cc99");
        static readonly Guid Adapt = new Guid("fbd9aa66-9553-4097-ba44-ed6e9d65eab8");

        [DllImport("powrprof.dll")]
        static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);
        [DllImport("powrprof.dll")]
        static extern uint PowerReadACValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupGuid, ref Guid powerSettingGuid, out uint valueIndex);
        [DllImport("powrprof.dll")]
        static extern uint PowerReadDCValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupGuid, ref Guid powerSettingGuid, out uint valueIndex);
        [DllImport("powrprof.dll")]
        static extern uint PowerWriteACValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupGuid, ref Guid powerSettingGuid, uint valueIndex);
        [DllImport("powrprof.dll")]
        static extern uint PowerWriteDCValueIndex(IntPtr rootPowerKey, ref Guid schemeGuid, ref Guid subGroupGuid, ref Guid powerSettingGuid, uint valueIndex);
        [DllImport("powrprof.dll")]
        static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid schemeGuid);
        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr hMem);

        /// <summary>当前活动电源方案 GUID。</summary>
        public static bool ActiveScheme(out Guid scheme)
        {
            scheme = Guid.Empty;
            try
            {
                IntPtr p;
                uint r = PowerGetActiveScheme(IntPtr.Zero, out p);
                if (r != 0 || p == IntPtr.Zero) return false;
                scheme = (Guid)Marshal.PtrToStructure(p, typeof(Guid));
                LocalFree(p);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("AutoBrightness.ActiveScheme: " + ex.Message);
                return false;
            }
        }

        /// <summary>自动亮度状态：-1 未知、0 关、1 开（以电源方案的 AC 值为准）。</summary>
        public static int Get()
        {
            try
            {
                Guid scheme;
                if (!ActiveScheme(out scheme)) return -1;
                Guid sub = SubVideo, set = Adapt;
                uint ac = 0;
                uint err = PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, out ac);
                if (err != 0) return -1;
                return ac == 0 ? 0 : 1;
            }
            catch (Exception ex)
            {
                Log.Write("AutoBrightness.Get: " + ex.Message);
                return -1;
            }
        }

        /// <summary>取 AC/DC 两个值：-1 读不到，否则 0/1。</summary>
        public static void GetBoth(out int ac, out int dc)
        {
            ac = -1;
            dc = -1;
            try
            {
                Guid scheme;
                if (!ActiveScheme(out scheme)) return;
                Guid sub = SubVideo, set = Adapt;
                uint va = 0, vd = 0;
                if (PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, out va) == 0) ac = va == 0 ? 0 : 1;
                if (PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, out vd) == 0) dc = vd == 0 ? 0 : 1;
            }
            catch (Exception ex) { Log.Write("AutoBrightness.GetBoth: " + ex.Message); }
        }

        /// <summary>写自动亮度（AC + DC 都写，随后重新激活方案使其生效），然后回读校验。</summary>
        public static bool Set(bool on)
        {
            try
            {
                Guid scheme;
                if (!ActiveScheme(out scheme)) return false;
                Guid sub = SubVideo, set = Adapt;
                uint v = on ? 1u : 0u;
                uint e1 = PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, v);
                uint e2 = PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref set, v);
                PowerSetActiveScheme(IntPtr.Zero, ref scheme);
                Log.Write("AutoBrightness.Set({0}): ac=0x{1:X} dc=0x{2:X}", on, e1, e2);
                if (e1 != 0 && e2 != 0) return false;
                System.Threading.Thread.Sleep(150);
                return Get() == (on ? 1 : 0);
            }
            catch (Exception ex)
            {
                Log.Write("AutoBrightness.Set: " + ex.Message);
                return false;
            }
        }

        /// <summary>WMI ALS 通道（未验证）；成功交给调用方按「对照系统设置」复核。</summary>
        public static bool SetAls(bool on)
        {
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        try
                        {
                            ManagementBaseObject inParams = mo.GetMethodParameters("WmiSetALSBrightnessState");
                            inParams["State"] = on;
                            mo.InvokeMethod("WmiSetALSBrightnessState", inParams, null);
                            Log.Write("AutoBrightness.SetAls({0}): ok", on);
                            return true;
                        }
                        catch (Exception ex) { Log.Write("AutoBrightness.SetAls invoke: " + ex.Message); }
                    }
                }
            }
            catch (Exception ex) { Log.Write("AutoBrightness.SetAls: " + ex.Message); }
            return false;
        }

        public static string Describe()
        {
            int ac, dc;
            GetBoth(out ac, out dc);
            Guid scheme;
            bool ok = ActiveScheme(out scheme);
            return string.Format("PowerScheme={0} AC={1} DC={2}", ok ? scheme.ToString() : "?", ac, dc);
        }
    }

    /// <summary>
    /// ICC 色域切换（需用户先把机型的 ICC 解压到颜色目录）。
    /// 读：HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\ICM\ProfileAssociations\Display 下的关联。
    /// 写：SetICMProfileW；受 settings.ini IccWriteEnabled=true 开关保护（默认关，属 P2 实验项）。
    /// </summary>
    static class ColorProfile
    {
        public const string ColorDir = @"C:\Windows\System32\spool\drivers\color";
        const string AssocKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\ICM\ProfileAssociations\Display";
        public const string ConfigKeyWrite = "IccWriteEnabled";

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateDC(string driver, string device, string port, IntPtr devMode);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        static extern bool SetICMProfileW(IntPtr hdc, string fileName);
        [DllImport("gdi32.dll")]
        static extern bool DeleteDC(IntPtr hdc);

        /// <summary>颜色目录里所有 .icm/.icc 文件（含荣耀解压包）。</summary>
        public static List<string> List()
        {
            var list = new List<string>();
            try
            {
                if (System.IO.Directory.Exists(ColorDir))
                {
                    string[] files = System.IO.Directory.GetFiles(ColorDir, "*.ic*");
                    for (int i = 0; i < files.Length; i++)
                    {
                        string ext = System.IO.Path.GetExtension(files[i]).ToLowerInvariant();
                        if (ext == ".icm" || ext == ".icc") list.Add(files[i]);
                    }
                }
            }
            catch (Exception ex) { Log.Write("ColorProfile.List: " + ex.Message); }
            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        /// <summary>List() 的别名（与设计文档名字对齐）。</summary>
        public static List<string> Profiles() { return List(); }

        /// <summary>当前已关联的 ICC（注册表 ProfileAssociations\Display\&lt;设备&gt;\UsePerUserAssociation 等值；无关联返回空列表）。</summary>
        public static List<string> Associations()
        {
            var list = new List<string>();
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(AssocKey))
                {
                    if (k == null) return list;
                    foreach (string dev in k.GetSubKeyNames())
                    {
                        using (RegistryKey dk = k.OpenSubKey(dev))
                        {
                            if (dk == null) continue;
                            object v = dk.GetValue("");
                            if (v != null) list.Add(dev + " = " + Convert.ToString(v));
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("ColorProfile.Associations: " + ex.Message); }
            return list;
        }

        /// <summary>当前主显示器的 ICC：注册表关联优先；没有则返回 null。</summary>
        public static string Current()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(AssocKey))
                {
                    if (k == null) return null;
                    foreach (string dev in k.GetSubKeyNames())
                    {
                        using (RegistryKey dk = k.OpenSubKey(dev))
                        {
                            if (dk == null) continue;
                            foreach (string name in dk.GetValueNames())
                            {
                                string v = Convert.ToString(dk.GetValue(name));
                                if (!string.IsNullOrEmpty(v) && (v.EndsWith(".icm", StringComparison.OrdinalIgnoreCase) || v.EndsWith(".icc", StringComparison.OrdinalIgnoreCase)))
                                    return v;
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { Log.Write("ColorProfile.Current: " + ex.Message); }
            return null;
        }

        /// <summary>写开关是否打开（settings.ini: IccWriteEnabled）。</summary>
        public static bool WriteEnabled()
        {
            try { return Config.Load().Bool(ConfigKeyWrite); }
            catch (Exception ex) { Log.Write("ColorProfile.WriteEnabled: " + ex.Message); return false; }
        }

        /// <summary>应用 ICC；IccWriteEnabled 未开时直接返回 false + 提示（不写系统状态）。</summary>
        public static bool Apply(string icmPath, out string error)
        {
            error = null;
            try
            {
                if (!WriteEnabled())
                {
                    error = "ICC 写入为实验功能，settings.ini 中设 IccWriteEnabled=true 后启用";
                    return false;
                }
                if (string.IsNullOrEmpty(icmPath) || !System.IO.File.Exists(icmPath))
                {
                    error = "文件不存在: " + icmPath;
                    return false;
                }
                IntPtr hdc = CreateDC("DISPLAY", null, null, IntPtr.Zero);
                if (hdc == IntPtr.Zero) { error = "CreateDC(DISPLAY) 失败"; return false; }
                try
                {
                    bool ok = SetICMProfileW(hdc, icmPath);
                    if (!ok) { error = "SetICMProfileW 返回 false"; Log.Write("ColorProfile.Apply: SetICMProfileW false ({0})", icmPath); return false; }
                    Log.Write("ColorProfile.Apply: {0}", icmPath);
                    return true;
                }
                finally { DeleteDC(hdc); }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Log.Write("ColorProfile.Apply: " + ex.Message);
                return false;
            }
        }

        public static string Describe()
        {
            List<string> all = List();
            string cur = Current();
            return string.Format("Profiles={0} Current={1} WriteEnabled={2}", all.Count, cur == null ? "(none)" : cur, WriteEnabled());
        }
    }

    /// <summary>
    /// OLED 防护：深色主题 + 亮度上限。像素位移不做（需要驱动层），只做开关与提醒。
    /// 亮度写入走 WMI（自带，不依赖 Hardware.Brightness 的 Set）。
    /// </summary>
    static class OledGuard
    {
        const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        public static bool DarkTheme()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(PersonalizeKey))
                    return k != null && Convert.ToInt32(k.GetValue("AppsUseLightTheme", 1)) == 0;
            }
            catch { return false; }
        }

        public static bool SetDarkTheme(bool dark)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(PersonalizeKey, true))
                {
                    if (k == null) return false;
                    k.SetValue("AppsUseLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
                    k.SetValue("SystemUsesLightTheme", dark ? 0 : 1, RegistryValueKind.DWord);
                    return true;
                }
            }
            catch (Exception ex) { Log.Write("OledGuard.SetDarkTheme: " + ex.Message); return false; }
        }

        /// <summary>读当前亮度（WMI，0-100；-1 读不到）。</summary>
        public static int Brightness()
        {
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        object v = mo["CurrentBrightness"];
                        if (v != null) return Convert.ToInt32(v);
                    }
                }
            }
            catch (Exception ex) { Log.Write("OledGuard.Brightness: " + ex.Message); }
            return -1;
        }

        /// <summary>直接写亮度（WMI WmiSetBrightness），返回是否成功。</summary>
        public static bool SetBrightness(int percent)
        {
            if (percent < 0) percent = 0;
            if (percent > 100) percent = 100;
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        ManagementBaseObject inParams = mo.GetMethodParameters("WmiSetBrightness");
                        inParams["Timeout"] = 1;
                        inParams["Brightness"] = (byte)percent;
                        mo.InvokeMethod("WmiSetBrightness", inParams, null);
                        Log.Write("OledGuard.SetBrightness: {0}%", percent);
                        return true;
                    }
                }
            }
            catch (Exception ex) { Log.Write("OledGuard.SetBrightness: " + ex.Message); }
            return false;
        }

        /// <summary>应用防护：开深色主题 + 亮度不超过 ceilingPercent。</summary>
        public static bool Apply(int ceilingPercent, out string error)
        {
            error = null;
            if (ceilingPercent < 0) ceilingPercent = 0;
            if (ceilingPercent > 100) ceilingPercent = 100;
            if (!SetDarkTheme(true)) error = "写主题注册表失败";
            int now = Brightness();
            if (now < 0 || now > ceilingPercent)
            {
                if (!SetBrightness(ceilingPercent)) { if (error == null) error = "写亮度失败"; }
            }
            Log.Write("OledGuard.Apply: ceiling {0}%, dark theme on (error={1})", ceilingPercent, error == null ? "none" : error);
            return error == null;
        }

        public static string Describe()
        {
            return string.Format("DarkTheme={0} Brightness={1}", DarkTheme(), Brightness());
        }
    }
}
