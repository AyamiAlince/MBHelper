using System;
using System.Management;
using System.Threading;

namespace MBHelper
{
    /// <summary>
    /// BIOS interface of Honor/Huawei laptops: ACPI WMI class root\WMI:OemWMIMethod
    /// (GUID ABBC0F5B-8EA1-11D1-A000-C90629100000), method OemWMIfun(u8Input[64]) -> u8Output[256].
    /// The command layout and codes below are the ones documented by the Linux kernel driver
    /// drivers/platform/x86/huawei-wmi.c: a little-endian 64-bit command whose bytes 2..3 carry arguments;
    /// byte 0 of the output buffer is the status (0 = OK). Requires administrator rights.
    /// </summary>
    static class Bios
    {
        public const uint FN_LOCK_GET = 0x00000604;
        public const uint FN_LOCK_SET = 0x00000704;
        public const uint MICMUTE_LED_SET = 0x00000B04;
        public const uint BATTERY_THRESH_SET = 0x00001003;
        public const uint BATTERY_THRESH_GET = 0x00001103;
        // Not in huawei-wmi: taken from HONOR PC Manager (CommonUIManagePlugin.dll SetChargeTurboStatus /
        // GetChargeTurboStatus, PowerPolicyPlugin.dll WmiGetChargerTurboStatus). Byte 2 of SET = 1 on / 0 off;
        // byte 1 of the GET output = current state.
        public const uint CHARGE_TURBO_SET = 0x00003306;
        public const uint CHARGE_TURBO_GET = 0x00003406;
        // Also from PC Manager (PerfModeSdk.dll PerfModeCore::*Raw, PerfCommonPlugin.dll TurboMode, HardwareSdk.dll
        // HotInterface::GetFanSpeed, MonPowerPlugin.dll MonPowerEvent::*LidOpenPowerOnStatus, UninstallGuide.exe).
        public const uint PERF_MODE_GET = 0x00000E04;     // output[1] = mode
        public const uint PERF_MODE_SET = 0x00000F04;     // byte 2 = mode
        public const uint PERF_SUPPORT_GET = 0x00001004;  // output[1]: 0x0B level 1, 0x1F level 2
        public const uint TEMP_GET = 0x00000202;          // byte 2 = sensor; output[1] != 0 means negative, output[2] = °C
        public const uint FAN_GET = 0x00000802;           // byte 2 = fan index; output[1..2] = RPM
        public const uint LID_POWER_ON_SET = 0x00001D06;  // byte 2 = 1 on / 0 off
        public const uint LID_POWER_ON_GET = 0x00001E06;  // output[1] == 1 means on
        // Reverse-engineered from Honor PC Manager v19/v20 (PowerPolicyPlugin.dll, MonPowerPlugin.dll,
        // CommonUIManagePlugin.dll, SmartChargePlugin.dll, HardwareSdk.dll, HnRSMService\Util.dll).
        public const uint KBD_BL_SET = 0x00001406;        // byte 2 = mode (set keyboard backlight mode, \SKBM)
        public const uint KBD_BL_GET = 0x00001306;        // output[1] = mode (get keyboard backlight mode, \GKBM)
        public const uint KBD_BL_TIMEOUT_GET = 0x00001206; // output[1] | output[2]<<8 = timeout seconds (\GKBT)
        public const uint KBD_BL_TIMEOUT_SET = 0x00001106; // byte 2 = low, byte 3 = high (\SKBT)
        // Keyboard backlight modes (same values as huawei-wmi HWMI_KBD_MODE_* / Honor OSD 0x2B1..0x2B4)
        public const int KBD_MODE_OFF = 0x02;
        public const int KBD_MODE_LOW = 0x03;
        public const int KBD_MODE_HIGH = 0x04;
        public const int KBD_MODE_AUTO = 0x10;
        public const uint OS_RECOVERY_SET = 0x00002D06;   // byte 2 = 1 on / 0 off (BIOS OS Auto Recovery)
        public const uint OS_RECOVERY_GET = 0x00002E06;   // output[1] == 1 means on
        public const uint AC_STATUS_GET = 0x00003C06;     // output[1] = AC connect / adapter status
        public const uint CAM_STATUS_GET = 0x00003706;    // output[1] = storageStatus, output[2] = directionStatus
        public const uint SMART_CHARGE_1203 = 0x00001203; // Smart Charge status/control (verify via --diag)
        public const uint SMART_CHARGE_1303 = 0x00001303; // Smart Charge control (byte 2 = 1 seen in v20; verify via --diag)
        public const uint SMART_CHARGE_1403 = 0x00001403; // Smart Charge status/control (verify via --diag)
        public const uint SMART_CHARGE_1603 = 0x00001603; // Smart Charge extended param (verify via --diag)
        public const uint AMD_PL_GET = 0x00000607;        // byte 2 = param (AMD SPL/SPPT/FPPT power limits, read-only probe)
        public const uint AMD_PL_SET = 0x00000707;        // byte 2..3 = params (do NOT call blindly)
        public const uint SUPER_SAVER_SET = 0x00000F03;   // platform-specific SuperSaver mode (constant only, not called)
        public const uint BOOT_INFO_GET = 0x00000E06;     // 64 B BIOS boot info
        public const uint EAG_STATUS_GET = 0x00001202;    // EAG hardware status
        public const uint ESL_STATUS_GET = 0x00001302;    // ESL hardware status

        public const int MODE_NORMAL = 0, MODE_PERFORMANCE = 1, MODE_HUNTER = 3, MODE_SILENT_HUNTER = 4;
        public const int SENSOR_CPU = 5, SENSOR_GPU = 6, SENSOR_BATTERY = 0x0E;

        static readonly object sync = new object();
        static ManagementObject instance;

        static ManagementObject GetInstance()
        {
            if (instance != null) return instance;
            var cls = new ManagementClass(new ManagementScope(@"root\WMI"), new ManagementPath("OemWMIMethod"), null);
            foreach (ManagementObject mo in cls.GetInstances())
            {
                instance = mo;
                break;
            }
            if (instance == null) throw new InvalidOperationException("OemWMIMethod instance not found");
            return instance;
        }

        public static bool IsAvailable(out string error)
        {
            error = null;
            try
            {
                lock (sync) GetInstance();
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        static byte[] Command(uint cmd, int arg2, int arg3)
        {
            var b = new byte[64];
            b[0] = (byte)cmd;
            b[1] = (byte)(cmd >> 8);
            b[2] = (byte)(cmd >> 16);
            b[3] = (byte)(cmd >> 24);
            if (arg2 >= 0) b[2] = (byte)arg2;
            if (arg3 >= 0) b[3] = (byte)arg3;
            return b;
        }

        /// <summary>Runs one BIOS command (retried once on a non-zero status, like the Linux driver).</summary>
        public static byte[] Call(uint cmd, int arg2, int arg3)
        {
            lock (sync)
            {
                byte[] last = null;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        var inst = GetInstance();
                        var inParams = inst.GetMethodParameters("OemWMIfun");
                        inParams["u8Input"] = Command(cmd, arg2, arg3);
                        var outParams = inst.InvokeMethod("OemWMIfun", inParams, null);
                        last = outParams["u8Output"] as byte[];
                        if (last == null) last = new byte[256];
                        if (last.Length > 0 && last[0] == 0) return last;
                    }
                    catch (ManagementException)
                    {
                        instance = null; // e.g. after resume; re-resolve once
                        if (attempt == 1) throw;
                    }
                }
                return last;
            }
        }

        static bool Ok(byte[] r) { return r != null && r.Length > 0 && r[0] == 0; }

        public static string Hex(byte[] r, int count)
        {
            if (r == null) return "null";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < Math.Min(count, r.Length); i++) sb.Append(r[i].ToString("X2")).Append(' ');
            return sb.ToString().Trim();
        }

        // ---- battery charge thresholds ("smart charging") ----

        public static bool GetChargeThreshold(out int start, out int end)
        {
            start = end = -1;
            byte[] r = Call(BATTERY_THRESH_GET, -1, -1);
            if (!Ok(r) || r.Length < 256) return false;
            // Same parsing as huawei-wmi: the last two non-zero bytes of the buffer are start/end.
            int i = 0xFF;
            while (true)
            {
                start = r[i - 1];
                end = r[i];
                if (!(i > 2 && r[i] == 0)) break;
                i--;
            }
            return true;
        }

        public static bool SetChargeThreshold(int start, int end, bool resetQuirk)
        {
            if (start < 0 || end < 0 || start > 100 || end > 100 || (end != 0 && start >= end)) throw new ArgumentOutOfRangeException();
            if (resetQuirk && start == 0 && end == 100)
            {
                Call(BATTERY_THRESH_SET, 0, 0);
                Thread.Sleep(1000);
            }
            return Ok(Call(BATTERY_THRESH_SET, start, end));
        }

        // ---- charge turbo ("加快充电速度" in PC Manager) ----

        /// <returns>-1 unknown / unsupported, 0 off, 1 on</returns>
        public static int GetChargeTurbo()
        {
            byte[] r = Call(CHARGE_TURBO_GET, -1, -1);
            if (!Ok(r) || r.Length < 2) return -1;
            return r[1] == 1 ? 1 : r[1] == 0 ? 0 : -1;
        }

        public static bool SetChargeTurbo(bool on)
        {
            return Ok(Call(CHARGE_TURBO_SET, on ? 1 : 0, -1));
        }

        // ---- laptop performance mode (what Fn+P switches; "性能模式" in PC Manager) ----

        /// <returns>-1 unknown, otherwise MODE_NORMAL / MODE_PERFORMANCE / MODE_HUNTER / MODE_SILENT_HUNTER / other firmware codes</returns>
        public static int GetLaptopMode()
        {
            byte[] r = Call(PERF_MODE_GET, -1, -1);
            if (!Ok(r) || r.Length < 2) return -1;
            return r[1];
        }

        public static bool SetLaptopMode(int mode)
        {
            if (mode < 0 || mode > 0xFF) throw new ArgumentOutOfRangeException("mode");
            return Ok(Call(PERF_MODE_SET, mode, -1));
        }

        /// <returns>-1 unknown, 0 not supported, 1 normal + performance, 2 extended (Hunter on models with a dGPU)</returns>
        public static int GetPerfSupportLevel()
        {
            byte[] r = Call(PERF_SUPPORT_GET, -1, -1);
            if (!Ok(r) || r.Length < 2) return -1;
            return r[1] == 0x0B ? 1 : r[1] == 0x1F ? 2 : 0;
        }

        public static string LaptopModeName(int mode)
        {
            switch (mode)
            {
                case MODE_NORMAL: return "普通";
                case MODE_PERFORMANCE: return "性能";
                case MODE_HUNTER: return "Hunter";
                case MODE_SILENT_HUNTER: return "静音 Hunter";
                default: return mode < 0 ? "未知" : "模式 " + mode;
            }
        }

        // ---- sensors ----

        /// <returns>°C, or int.MinValue if the sensor is not available</returns>
        public static int GetTemperature(int sensor)
        {
            byte[] r = Call(TEMP_GET, sensor, -1);
            if (!Ok(r) || r.Length < 3) return int.MinValue;
            return r[1] != 0 ? -r[2] : r[2];
        }

        /// <returns>RPM, or -1 if there is no such fan</returns>
        public static int GetFanRpm(int fan)
        {
            byte[] r = Call(FAN_GET, fan, -1);
            if (!Ok(r) || r.Length < 3) return -1;
            return r[1] | (r[2] << 8);
        }

        // ---- power on when the lid is opened ----

        /// <returns>-1 unknown / unsupported, 0 off, 1 on</returns>
        public static int GetLidPowerOn()
        {
            byte[] r = Call(LID_POWER_ON_GET, -1, -1);
            if (!Ok(r) || r.Length < 2) return -1;
            return r[1] == 1 ? 1 : 0;
        }

        public static bool SetLidPowerOn(bool on)
        {
            return Ok(Call(LID_POWER_ON_SET, on ? 1 : 0, -1));
        }

        // ---- Fn-Lock ----

        /// <returns>-1 unknown / unsupported, 0 off, 1 on</returns>
        public static int GetFnLock()
        {
            byte[] r = Call(FN_LOCK_GET, -1, -1);
            if (!Ok(r)) return -1;
            for (int i = 1; i < r.Length; i++)
                if (r[i] != 0) return r[i] - 1;
            return -1;
        }

        public static bool SetFnLock(bool on)
        {
            return Ok(Call(FN_LOCK_SET, on ? 2 : 1, -1));
        }

        // ---- mic mute LED ----

        public static bool SetMicLed(bool on)
        {
            return Ok(Call(MICMUTE_LED_SET, on ? 1 : 0, -1));
        }

        // ---- keyboard backlight mode (WMI 0x1306 / 0x1406) ----

        /// <returns>-1 unknown / unsupported, otherwise firmware keyboard backlight mode</returns>
        public static int GetKeyboardBacklightMode()
        {
            byte[] r = RawQuery(KBD_BL_GET, -1, -1);
            if (!Ok(r) || r.Length < 2) return -1;
            return r[1];
        }

        public static bool SetKeyboardBacklightMode(int mode)
        {
            if (mode < 0 || mode > 0xFF) throw new ArgumentOutOfRangeException("mode");
            try
            {
                byte[] r = Call(KBD_BL_SET, mode, -1);
                if (!Ok(r)) return false;
                // verify by reading the mode back
                int back = GetKeyboardBacklightMode();
                return back == mode || back < 0;
            }
            catch { return false; }
        }

        // ---- keyboard backlight timeout (WMI 0x1206 / 0x1106), seconds ----

        /// <returns>-1 unknown / unsupported, otherwise timeout in seconds</returns>
        public static int GetKeyboardBacklightTimeout()
        {
            byte[] r = RawQuery(KBD_BL_TIMEOUT_GET, -1, -1);
            if (!Ok(r) || r.Length < 3) return -1;
            return r[1] | (r[2] << 8);
        }

        public static bool SetKeyboardBacklightTimeout(int seconds)
        {
            if (seconds < 0 || seconds > 0xFFFF) throw new ArgumentOutOfRangeException("seconds");
            try
            {
                byte[] r = Call(KBD_BL_TIMEOUT_SET, seconds & 0xFF, (seconds >> 8) & 0xFF);
                if (!Ok(r)) return false;
                int back = GetKeyboardBacklightTimeout();
                return back == seconds || back < 0;
            }
            catch { return false; }
        }

        // ---- OS Auto Recovery (WMI 0x2E06 / 0x2D06) ----

        /// <returns>-1 unknown / unsupported, 0 off, 1 on</returns>
        public static int GetOsAutoRecovery()
        {
            byte[] r = RawQuery(OS_RECOVERY_GET, -1, -1);
            if (!Ok(r) || r.Length < 2) return -1;
            return r[1] == 1 ? 1 : 0;
        }

        public static bool SetOsAutoRecovery(bool on)
        {
            try { return Ok(Call(OS_RECOVERY_SET, on ? 1 : 0, -1)); }
            catch { return false; }
        }

        // ---- AC connect / adapter status (WMI 0x3C06) ----

        /// <returns>-1 unknown / unsupported, otherwise raw status byte output[1]</returns>
        public static int GetAcConnectStatus()
        {
            byte[] r = RawQuery(AC_STATUS_GET, -1, -1);
            if (!Ok(r) || r.Length < 2) return -1;
            return r[1];
        }

        // ---- physical retractable/flip camera status (WMI 0x3706) ----

        public static bool GetCameraPhysicalStatus(out int storageStatus, out int directionStatus)
        {
            storageStatus = directionStatus = -1;
            byte[] r = RawQuery(CAM_STATUS_GET, -1, -1);
            if (!Ok(r) || r.Length < 3) return false;
            storageStatus = r[1];
            directionStatus = r[2];
            return true;
        }

        // ---- read-only diagnostic helpers (verify exact bytes on target BIOS via --diag) ----

        /// <summary>Safe wrapper around Call() that catches exceptions and returns null on failure.</summary>
        public static byte[] RawQuery(uint cmd, int arg2, int arg3)
        {
            try { return Call(cmd, arg2, arg3); }
            catch (Exception ex)
            {
                Log.Write("BIOS RawQuery 0x{0:X8} failed: {1}", cmd, ex.Message);
                return null;
            }
        }

        /// <summary>Read-only probe for AMD power limits (WMI 0x0607).</summary>
        public static byte[] GetAmdPowerLimit(int param)
        {
            return RawQuery(AMD_PL_GET, param, -1);
        }

        /// <summary>Read-only probe for BIOS boot info (WMI 0x0E06).</summary>
        public static byte[] GetBootInfo()
        {
            return RawQuery(BOOT_INFO_GET, -1, -1);
        }

        /// <returns>-1 unknown / unsupported, otherwise output[1]</returns>
        public static int GetEagStatus()
        {
            byte[] r = RawQuery(EAG_STATUS_GET, -1, -1);
            if (!Ok(r) || r.Length < 2) return -1;
            return r[1];
        }

        /// <returns>-1 unknown / unsupported, otherwise output[1]</returns>
        public static int GetEslStatus()
        {
            byte[] r = RawQuery(ESL_STATUS_GET, -1, -1);
            if (!Ok(r) || r.Length < 2) return -1;
            return r[1];
        }
    }

    /// <summary>Hotkey events: root\WMI:OemWMIEvent, the key code is in the "Force" property.</summary>
    sealed class HotkeyWatcher : IDisposable
    {
        ManagementEventWatcher watcher;
        public event Action<int> KeyPressed;
        public event Action<string> Failed;

        public void Start()
        {
            Stop();
            watcher = new ManagementEventWatcher(new ManagementScope(@"root\WMI"), new WqlEventQuery("SELECT * FROM OemWMIEvent"));
            watcher.EventArrived += OnEvent;
            watcher.Stopped += OnStopped;
            watcher.Start();
        }

        void OnEvent(object sender, EventArrivedEventArgs e)
        {
            try
            {
                object v = e.NewEvent.Properties["Force"].Value;
                int code = Convert.ToInt32(v);
                var h = KeyPressed;
                if (h != null) h(code);
            }
            catch (Exception ex) { Log.Write("hotkey event error: " + ex.Message); }
        }

        void OnStopped(object sender, StoppedEventArgs e)
        {
            var h = Failed;
            if (h != null && e.Status != ManagementStatus.NoError && e.Status != ManagementStatus.CallCanceled) h(e.Status.ToString());
        }

        public void Stop()
        {
            if (watcher == null) return;
            var w = watcher;
            watcher = null;
            try { w.EventArrived -= OnEvent; w.Stopped -= OnStopped; w.Stop(); } catch { }
            try { w.Dispose(); } catch { }
        }

        public void Dispose() { Stop(); }
    }
}
