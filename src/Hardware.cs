using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;

namespace MBHelper
{
    enum PerfMode { Unknown, Eco, Balanced, Performance }

    /// <summary>
    /// Windows "Power mode" (power slider overlay). On this AMD laptop the AMD PMF driver maps it to
    /// platform power limits, so it is the real performance switch.
    /// </summary>
    static class PowerMode
    {
        public static readonly Guid EcoGuid = new Guid("961cc777-2547-4f9d-8174-7d86181b8a7a");
        public static readonly Guid BalancedGuid = Guid.Empty;
        public static readonly Guid PerformanceGuid = new Guid("ded574b5-45a0-4f42-8737-46345c09c238");
        static readonly Guid BalancedPlan = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");

        public static PerfMode Get()
        {
            Guid g;
            if (Native.PowerGetEffectiveOverlayScheme(out g) != 0) return PerfMode.Unknown;
            if (g == EcoGuid) return PerfMode.Eco;
            if (g == PerformanceGuid) return PerfMode.Performance;
            if (g == BalancedGuid) return PerfMode.Balanced;
            return PerfMode.Unknown;
        }

        public static bool Set(PerfMode m)
        {
            Guid g = m == PerfMode.Eco ? EcoGuid : m == PerfMode.Performance ? PerformanceGuid : BalancedGuid;
            uint r = Native.PowerSetActiveOverlayScheme(g);
            if (r != 0) Log.Write("PowerSetActiveOverlayScheme({0}) failed: {1}", m, r);
            return r == 0;
        }

        /// <summary>Overlay modes only work with the "Balanced" power plan.</summary>
        public static bool IsBalancedPlanActive()
        {
            IntPtr p;
            if (Native.PowerGetActiveScheme(IntPtr.Zero, out p) != 0) return true;
            try { return ((Guid)Marshal.PtrToStructure(p, typeof(Guid))) == BalancedPlan; }
            finally { Native.LocalFree(p); }
        }

        public static string Name(PerfMode m)
        {
            switch (m)
            {
                case PerfMode.Eco: return "节能";
                case PerfMode.Balanced: return "平衡";
                case PerfMode.Performance: return "性能";
                default: return "未知";
            }
        }
    }

    /// <summary>Software Wi-Fi radio on/off through the native Wi-Fi API.</summary>
    static class WifiRadio
    {
        const int wlan_intf_opcode_radio_state = 4;
        const int dot11_radio_state_on = 1, dot11_radio_state_off = 2;

        [StructLayout(LayoutKind.Sequential)]
        struct WLAN_PHY_RADIO_STATE { public uint dwPhyIndex; public int dot11SoftwareRadioState; public int dot11HardwareRadioState; }

        static List<Guid> Interfaces(IntPtr h)
        {
            var list = new List<Guid>();
            IntPtr p;
            if (Native.WlanEnumInterfaces(h, IntPtr.Zero, out p) != 0) return list;
            try
            {
                int n = Marshal.ReadInt32(p);
                // WLAN_INTERFACE_INFO_LIST: DWORD count, DWORD index, then WLAN_INTERFACE_INFO[n] (GUID + WCHAR[256] + state = 532 bytes)
                for (int i = 0; i < n; i++)
                {
                    IntPtr item = new IntPtr(p.ToInt64() + 8 + i * 532);
                    list.Add((Guid)Marshal.PtrToStructure(item, typeof(Guid)));
                }
            }
            finally { Native.WlanFreeMemory(p); }
            return list;
        }

        /// <summary>Returns 1 = on, 0 = off, -1 = no adapter.</summary>
        public static int GetState()
        {
            IntPtr h; uint ver;
            if (Native.WlanOpenHandle(2, IntPtr.Zero, out ver, out h) != 0) return -1;
            try
            {
                foreach (var g in Interfaces(h))
                {
                    Guid id = g;
                    int size, type; IntPtr data;
                    if (Native.WlanQueryInterface(h, ref id, wlan_intf_opcode_radio_state, IntPtr.Zero, out size, out data, out type) != 0) continue;
                    try
                    {
                        int phys = Marshal.ReadInt32(data);
                        for (int i = 0; i < phys; i++)
                        {
                            var st = (WLAN_PHY_RADIO_STATE)Marshal.PtrToStructure(new IntPtr(data.ToInt64() + 4 + i * 12), typeof(WLAN_PHY_RADIO_STATE));
                            if (st.dot11SoftwareRadioState == dot11_radio_state_on && st.dot11HardwareRadioState == dot11_radio_state_on) return 1;
                        }
                        return 0;
                    }
                    finally { Native.WlanFreeMemory(data); }
                }
                return -1;
            }
            finally { Native.WlanCloseHandle(h, IntPtr.Zero); }
        }

        public static bool SetState(bool on)
        {
            IntPtr h; uint ver;
            if (Native.WlanOpenHandle(2, IntPtr.Zero, out ver, out h) != 0) return false;
            bool any = false;
            try
            {
                foreach (var g in Interfaces(h))
                {
                    Guid id = g;
                    var st = new WLAN_PHY_RADIO_STATE { dwPhyIndex = 0, dot11SoftwareRadioState = on ? dot11_radio_state_on : dot11_radio_state_off, dot11HardwareRadioState = 0 };
                    IntPtr buf = Marshal.AllocHGlobal(12);
                    try
                    {
                        Marshal.StructureToPtr(st, buf, false);
                        int r = Native.WlanSetInterface(h, ref id, wlan_intf_opcode_radio_state, 12, buf, IntPtr.Zero);
                        if (r == 0) any = true; else Log.Write("WlanSetInterface failed: " + r);
                    }
                    finally { Marshal.FreeHGlobal(buf); }
                }
            }
            finally { Native.WlanCloseHandle(h, IntPtr.Zero); }
            return any;
        }
    }

    /// <summary>Toggles the built-in display between its highest and lowest refresh rate at the current resolution.</summary>
    static class RefreshRate
    {
        public static int Toggle(out int before)
        {
            before = -1;
            var cur = NewMode();
            if (!Native.EnumDisplaySettings(null, Native.ENUM_CURRENT_SETTINGS, ref cur)) return -1;
            before = cur.dmDisplayFrequency;
            var rates = new SortedSet<int>();
            for (int i = 0; ; i++)
            {
                var m = NewMode();
                if (!Native.EnumDisplaySettings(null, i, ref m)) break;
                if (m.dmPelsWidth == cur.dmPelsWidth && m.dmPelsHeight == cur.dmPelsHeight && m.dmBitsPerPel == cur.dmBitsPerPel && m.dmDisplayFrequency > 1)
                    rates.Add(m.dmDisplayFrequency);
            }
            if (rates.Count < 2) return before;
            int target = cur.dmDisplayFrequency >= rates.Max ? rates.Min : rates.Max;
            cur.dmDisplayFrequency = target;
            cur.dmFields = Native.DM_DISPLAYFREQUENCY;
            int r = Native.ChangeDisplaySettingsEx(null, ref cur, IntPtr.Zero, Native.CDS_UPDATEREGISTRY, IntPtr.Zero);
            if (r != Native.DISP_CHANGE_SUCCESSFUL) { Log.Write("ChangeDisplaySettingsEx failed: " + r); return before; }
            return target;
        }

        /// <summary>Refresh rates offered at the current resolution (Hz), ascending.</summary>
        public static List<int> Rates()
        {
            var rates = new List<int>();
            var cur = NewMode();
            if (!Native.EnumDisplaySettings(null, Native.ENUM_CURRENT_SETTINGS, ref cur)) return rates;
            var set = new SortedSet<int>();
            for (int i = 0; ; i++)
            {
                var m = NewMode();
                if (!Native.EnumDisplaySettings(null, i, ref m)) break;
                if (m.dmPelsWidth == cur.dmPelsWidth && m.dmPelsHeight == cur.dmPelsHeight && m.dmBitsPerPel == cur.dmBitsPerPel && m.dmDisplayFrequency > 1)
                    set.Add(m.dmDisplayFrequency);
            }
            rates.AddRange(set);
            return rates;
        }

        /// <summary>Current refresh rate (Hz) of the primary display, -1 on failure.</summary>
        public static int Current()
        {
            var cur = NewMode();
            if (!Native.EnumDisplaySettings(null, Native.ENUM_CURRENT_SETTINGS, ref cur)) return -1;
            return cur.dmDisplayFrequency;
        }

        /// <summary>Switch the built-in display to a specific refresh rate at the current resolution.</summary>
        public static bool Set(int hz, out int before)
        {
            before = -1;
            if (hz <= 0) return false;
            var cur = NewMode();
            if (!Native.EnumDisplaySettings(null, Native.ENUM_CURRENT_SETTINGS, ref cur)) return false;
            before = cur.dmDisplayFrequency;
            if (before == hz) return true;
            var rates = new SortedSet<int>();
            for (int i = 0; ; i++)
            {
                var m = NewMode();
                if (!Native.EnumDisplaySettings(null, i, ref m)) break;
                if (m.dmPelsWidth == cur.dmPelsWidth && m.dmPelsHeight == cur.dmPelsHeight && m.dmBitsPerPel == cur.dmBitsPerPel && m.dmDisplayFrequency > 1)
                    rates.Add(m.dmDisplayFrequency);
            }
            if (!rates.Contains(hz)) return false;
            cur.dmDisplayFrequency = hz;
            cur.dmFields = Native.DM_DISPLAYFREQUENCY;
            int r = Native.ChangeDisplaySettingsEx(null, ref cur, IntPtr.Zero, Native.CDS_UPDATEREGISTRY, IntPtr.Zero);
            if (r != Native.DISP_CHANGE_SUCCESSFUL) { Log.Write("ChangeDisplaySettingsEx failed: " + r); return false; }
            return true;
        }

        static Native.DEVMODE NewMode()
        {
            var m = new Native.DEVMODE();
            m.dmSize = (short)Marshal.SizeOf(typeof(Native.DEVMODE));
            return m;
        }
    }

    static class Brightness
    {
        /// <summary>Built-in display brightness 0..100 (root\WMI:WmiMonitorBrightness), -1 if unavailable.</summary>
        public static int Get()
        {
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active=TRUE"))
                    foreach (ManagementObject mo in s.Get())
                        return Convert.ToInt32(mo["CurrentBrightness"]);
            }
            catch (Exception ex) { Log.Write("brightness query error: " + ex.Message); }
            return -1;
        }

        /// <summary>Write built-in display brightness 0..100 through WmiMonitorBrightnessMethods.WmiSetBrightness.</summary>
        public static bool Set(int percent)
        {
            if (percent < 0) percent = 0;
            if (percent > 100) percent = 100;
            try
            {
                bool wrote = false;
                using (var s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"))
                    foreach (ManagementObject mo in s.Get())
                    {
                        var args = mo.GetMethodParameters("WmiSetBrightness");
                        args["Timeout"] = (uint)0;
                        args["Brightness"] = (byte)percent;
                        mo.InvokeMethod("WmiSetBrightness", args, null);
                        wrote = true;
                    }
                if (!wrote) return false;
                // 部分面板 InvokeMethod 返回 null 但写入已生效，回读 CurrentBrightness 校验
                int now = Get();
                return now >= 0 && Math.Abs(now - percent) <= 2;
            }
            catch (Exception ex) { Log.Write("brightness set error: " + ex.Message); }
            return false;
        }

        /// <summary>Step brightness by delta percent, clamped to 1..100. Returns false when the panel rejects the write.</summary>
        public static bool Step(int delta, out int before)
        {
            before = Get();
            if (before < 0) return false;
            int target = before + delta;
            if (target < 1) target = 1;
            if (target > 100) target = 100;
            if (target == before) return true;
            return Set(target);
        }
    }

    static class Camera
    {
        const int CM_PROB_DISABLED = 22;

        /// <summary>
        /// Physical cameras Windows currently sees (software "cameras" like Studio Effects excluded).
        /// With PC Manager, F8 cuts the camera's power and it vanishes from this list.
        /// </summary>
        static List<string> Devices(out bool anyEnabled)
        {
            var ids = new List<string>();
            anyEnabled = false;
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT PNPDeviceID, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE PNPClass='Camera' OR PNPClass='Image'"))
                    foreach (ManagementObject mo in s.Get())
                    {
                        string id = Convert.ToString(mo["PNPDeviceID"]);
                        if (id.StartsWith("SWD\\", StringComparison.OrdinalIgnoreCase)) continue;
                        ids.Add(id);
                        if (Convert.ToInt32(mo["ConfigManagerErrorCode"]) != CM_PROB_DISABLED) anyEnabled = true;
                    }
            }
            catch (Exception ex) { Log.Write("camera query error: " + ex.Message); }
            return ids;
        }

        /// <summary>1 = camera on, 0 = present but disabled in Windows, -1 = no camera (powered off).</summary>
        public static int State()
        {
            bool enabled;
            var ids = Devices(out enabled);
            return ids.Count == 0 ? -1 : enabled ? 1 : 0;
        }

        public static bool IsPresent() { return State() == 1; }

        /// <summary>
        /// Software camera switch for when PC Manager is gone: disables/enables the camera device in Windows
        /// (pnputil, needs admin). Returns the new State().
        /// </summary>
        public static int Toggle()
        {
            bool enabled;
            var ids = Devices(out enabled);
            if (ids.Count == 0) return -1;
            string verb = enabled ? "/disable-device" : "/enable-device";
            foreach (var id in ids)
            {
                try
                {
                    var psi = new System.Diagnostics.ProcessStartInfo("pnputil.exe", verb + " \"" + id + "\"")
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                    using (var p = System.Diagnostics.Process.Start(psi))
                    {
                        string o = p.StandardOutput.ReadToEnd();
                        p.WaitForExit(15000);
                        Log.Write("pnputil {0} {1}: rc={2} {3}", verb, id, p.ExitCode, o.Replace("\r", " ").Replace("\n", " ").Trim());
                    }
                }
                catch (Exception ex) { Log.Write("pnputil failed: " + ex.Message); }
            }
            return State();
        }
    }

    static class Battery
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }

        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

        /// <summary>Live battery power in watts from root\WMI:BatteryStatus (positive = charging, negative = discharging), NaN if unknown.</summary>
        public static double PowerWatts()
        {
            try
            {
                using (var s = new ManagementObjectSearcher(@"root\WMI", "SELECT Charging, Discharging, ChargeRate, DischargeRate FROM BatteryStatus"))
                    foreach (ManagementObject mo in s.Get())
                    {
                        if ((bool)mo["Charging"]) return Convert.ToInt32(mo["ChargeRate"]) / 1000.0;
                        if ((bool)mo["Discharging"]) return -Convert.ToInt32(mo["DischargeRate"]) / 1000.0;
                        return 0;
                    }
            }
            catch { }
            return double.NaN;
        }

        public static int Percent(out bool onAc, out bool charging)
        {
            SYSTEM_POWER_STATUS s;
            onAc = charging = false;
            if (!GetSystemPowerStatus(out s)) return -1;
            onAc = s.ACLineStatus == 1;
            charging = (s.BatteryFlag & 8) != 0;
            return s.BatteryLifePercent == 255 ? -1 : s.BatteryLifePercent;
        }
    }
}
