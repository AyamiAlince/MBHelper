using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Management;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("MBHelper")]
[assembly: System.Reflection.AssemblyProduct("MBHelper")]
[assembly: System.Reflection.AssemblyDescription("MagicBook 笔记本的轻量 PC Manager 替代品：OSD、电源模式、充电限制")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace MBHelper
{
    static class Program
    {
        static Mutex single;

        [STAThread]
        static int Main(string[] args)
        {
            Config.InitPaths();

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            string cmd = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            switch (cmd)
            {
                case "--diag": return Diag.Run(args.Length > 1 && args[1] == "--quiet");
                case "--diag-fan": return Diag.RunFan(args.Length > 1 && args[1] == "--quiet");
                case "--osd-preview": return OsdPreview(args.Length > 1 ? args[1] : Config.Dir);
                case "--install-autostart": return Autostart.Install(Application.ExecutablePath) ? 0 : 1;
                case "--remove-autostart": return Autostart.Remove() ? 0 : 1;
                case "--honor-disable": return HonorCli(0);
                case "--honor-keep-magic": return HonorCli(1);
                case "--honor-restore": return HonorCli(2);
            }

            bool created;
            single = new Mutex(true, "Local\\MBHelper.SingleInstance", out created);
            if (!created)
            {
                // already running in the tray: just open its window
                if (!Ipc.Signal(Ipc.ShowSettings))
                    MessageBox.Show("MBHelper 已在运行（托盘图标）。", "MBHelper", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }

            Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { Log.Write("UI exception: " + e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { Log.Write("fatal: " + e.ExceptionObject); };

            var cfg = Config.Load();
            bool openWindow = cmd != "--tray"; // the autostart task passes --tray
            try { Application.Run(new TrayApp(cfg, openWindow)); }
            finally { ReleaseSingleInstance(); }
            return 0;
        }

        /// <summary>CLI helper: 0 = disable all, 1 = disable all except Magic 视界 (and its autostart), 2 = restore.</summary>
        static int HonorCli(int mode)
        {
            string report;
            bool ok;
            if (mode == 2) ok = HonorServices.Restore(out report);
            else if (mode == 1) ok = HonorServices.DisableKeepMagicView(out report);
            else ok = HonorServices.Disable(out report);
            try { System.IO.File.WriteAllText(System.IO.Path.Combine(Config.Dir, "honor-cli.txt"), report ?? "", System.Text.Encoding.UTF8); } catch { }
            return ok ? 0 : 1;
        }

        public static void ReleaseSingleInstance()
        {
            if (single == null) return;
            try { single.ReleaseMutex(); } catch { }
            single.Dispose();
            single = null;
        }

        /// <summary>Renders every OSD variant to PNG files (no hardware is touched).</summary>
        static int OsdPreview(string dir)
        {
            Directory.CreateDirectory(dir);
            var items = new[]
            {
                new OsdItem { Icon = Glyph.Volume2, Level = 48 },
                new OsdItem { Icon = Glyph.Mute, Level = 0 },
                new OsdItem { Icon = Glyph.Mic, Text = "麦克风已关闭", Crossed = true },
                new OsdItem { Icon = Glyph.Camera, Text = "摄像头已开启" },
                new OsdItem { Icon = Glyph.Wifi, Text = "Wi-Fi 已关闭", Crossed = true },
                new OsdItem { Icon = Glyph.Lightning, Text = "性能模式已开启", Accent = Color.FromArgb(230, 130, 20) },
                new OsdItem { Icon = Glyph.Leaf, Text = "节能" },
                new OsdItem { Icon = Glyph.Gauge, Text = "平衡" },
                new OsdItem { Icon = Glyph.Keyboard, Text = "低", Level = 50 },
                new OsdItem { Icon = Glyph.Touchpad, Text = "触控板已关闭", Crossed = true },
                new OsdItem { Icon = Glyph.Windows, Text = "Windows 键已锁定", Crossed = true },
                new OsdItem { Icon = Glyph.Charging, Text = "充至 90%（70% 起补电）" },
                new OsdItem { Icon = Glyph.Warning, Text = "USB-C：电源协商 (PD) 错误" },
                new OsdItem { Icon = Glyph.Monitor, Text = "刷新率 120 Hz" },
                new OsdItem { Icon = Glyph.Lock, Text = "Fn-Lock 已开启" },
            };
            // a busy synthetic "desktop" so the acrylic blur is visible in the preview
            using (var bg = new Bitmap(1000, 160))
            {
                using (var g = Graphics.FromImage(bg))
                using (var lg = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 1000, 160), Color.FromArgb(40, 70, 140), Color.FromArgb(150, 60, 110), 0f))
                {
                    g.FillRectangle(lg, 0, 0, 1000, 160);
                    var rnd = new Random(7);
                    for (int k = 0; k < 40; k++)
                        using (var b = new SolidBrush(Color.FromArgb(255, rnd.Next(256), rnd.Next(256), rnd.Next(256))))
                            g.FillEllipse(b, rnd.Next(0, 1000), rnd.Next(-20, 150), rnd.Next(20, 90), rnd.Next(20, 90));
                    using (var f = new Font("Segoe UI", 22, FontStyle.Bold))
                        g.DrawString("Desktop text behind the OSD", f, Brushes.White, 30, 60);
                }
                using (var w = new OsdWindow())
                    for (int i = 0; i < items.Length; i++)
                        w.SavePreview(items[i], Path.Combine(dir, "osd_" + i.ToString("00") + ".png"), bg);
            }
            return 0;
        }
    }

    /// <summary>Read-only self check. Writes diag.txt; nothing on the machine is changed.</summary>
    static class Diag
    {
        public static int RunFan(bool quiet)
        {
            var sb = new StringBuilder();
            Action<string> w = delegate (string s) { sb.AppendLine(s); };
            w("MBHelper fan diag " + DateTime.Now);
            w("Elevated: " + Autostart.IsElevated());
            int rpm0 = -1, rpm1 = -1;
            try { rpm0 = Bios.GetFanRpm(0); rpm1 = Bios.GetFanRpm(1); } catch { }
            w("fan0=" + rpm0 + " rpm, fan1=" + rpm1 + " rpm");
            w("before: " + FanControl.Describe());
            string err = null;
            uint cmd = 0;
            bool hit = false;
            try { hit = FanControl.Probe(out cmd, out err); }
            catch (Exception ex) { err = ex.Message; }
            w("probe: " + (hit ? "HIT cmd=0x" + cmd.ToString("X4") : "no usable write command: " + (err ?? "?")));
            try { rpm0 = Bios.GetFanRpm(0); rpm1 = Bios.GetFanRpm(1); } catch { }
            w("after: fan0=" + rpm0 + " rpm, fan1=" + rpm1 + " rpm");
            w("after: " + FanControl.Describe());
            string path = Path.Combine(Config.Dir, "diag-fan.txt");
            try { File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true)); } catch { }
            if (!quiet) { try { Process.Start("notepad.exe", "\"" + path + "\""); } catch { } }
            return hit ? 0 : 1;
        }

        public static int Run(bool quiet)
        {
            var sb = new StringBuilder();
            Action<string> w = delegate (string s) { sb.AppendLine(s); };
            w("MBHelper diag " + DateTime.Now);
            w("OS: " + Environment.OSVersion + ", 64-bit: " + Environment.Is64BitProcess);
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
                    foreach (ManagementObject mo in s.Get()) w("Model: " + mo["Manufacturer"] + " " + mo["Model"]);
                using (var s = new ManagementObjectSearcher("SELECT SMBIOSBIOSVersion FROM Win32_BIOS"))
                    foreach (ManagementObject mo in s.Get()) w("BIOS: " + mo["SMBIOSBIOSVersion"]);
            }
            catch (Exception ex) { w("WMI CIMV2 error: " + ex.Message); }
            w("Elevated: " + Autostart.IsElevated());

            string err;
            bool bios = Bios.IsAvailable(out err);
            w("BIOS WMI (OemWMIMethod): " + (bios ? "OK" : "不可用：" + err));
            if (bios)
            {
                try
                {
                    byte[] r = Bios.Call(Bios.BATTERY_THRESH_GET, -1, -1);
                    w("  BATTERY_THRESH_GET raw[0..15]: " + Bios.Hex(r, 16));
                    int a, b;
                    if (Bios.GetChargeThreshold(out a, out b)) w("  充电限制：start=" + a + " end=" + b);
                    r = Bios.Call(Bios.FN_LOCK_GET, -1, -1);
                    w("  FN_LOCK_GET raw[0..15]: " + Bios.Hex(r, 16) + " => " + Bios.GetFnLock());
                    r = Bios.Call(Bios.CHARGE_TURBO_GET, -1, -1);
                    int turbo = Bios.GetChargeTurbo();
                    w("  CHARGE_TURBO_GET raw[0..15]: " + Bios.Hex(r, 16) + " => " + (turbo == 1 ? "快充已开启" : turbo == 0 ? "关" : "不支持"));
                    r = Bios.Call(Bios.PERF_MODE_GET, -1, -1);
                    w("  PERF_MODE_GET raw[0..15]: " + Bios.Hex(r, 16) + " => " + Bios.LaptopModeName(Bios.GetLaptopMode()));
                    r = Bios.Call(Bios.PERF_SUPPORT_GET, -1, -1);
                    w("  PERF_SUPPORT_GET raw[0..15]: " + Bios.Hex(r, 16) + " => 水平 " + Bios.GetPerfSupportLevel());
                    foreach (var s in new[] { new { Id = Bios.SENSOR_CPU, Name = "CPU" }, new { Id = Bios.SENSOR_GPU, Name = "核显" }, new { Id = Bios.SENSOR_BATTERY, Name = "电池" } })
                    {
                        int t = Bios.GetTemperature(s.Id);
                        w("  温度 (" + s.Name + "，传感器 " + s.Id + "): " + (t == int.MinValue ? "否" : t + " °C"));
                    }
                    for (int fan = 0; fan < 2; fan++)
                    {
                        int rpm = Bios.GetFanRpm(fan);
                        w("  风扇 " + (fan + 1) + ": " + (rpm < 0 ? "否" : rpm + " rpm"));
                    }
                    int lid = Bios.GetLidPowerOn();
                    w("  开盖自动开机：" + (lid == 1 ? "开" : lid == 0 ? "关" : "不支持"));

                    // Read-only probes for opcodes discovered in Honor PC Manager v19/v20
                    r = Bios.RawQuery(Bios.KBD_BL_GET, -1, -1);
                    w("  KBD_BL_GET (0x1306) raw[0..15]: " + Bios.Hex(r, 16) + " => " + Bios.GetKeyboardBacklightMode());
                    r = Bios.RawQuery(Bios.OS_RECOVERY_GET, -1, -1);
                    w("  OS_RECOVERY_GET (0x2E06) raw[0..15]: " + Bios.Hex(r, 16) + " => " + Bios.GetOsAutoRecovery());
                    r = Bios.RawQuery(Bios.AC_STATUS_GET, -1, -1);
                    w("  AC_STATUS_GET (0x3C06) raw[0..15]: " + Bios.Hex(r, 16) + " => " + Bios.GetAcConnectStatus());
                    r = Bios.RawQuery(Bios.CAM_STATUS_GET, -1, -1);
                    int camSt, camDir;
                    bool camOk = Bios.GetCameraPhysicalStatus(out camSt, out camDir);
                    w("  CAM_STATUS_GET (0x3706) raw[0..15]: " + Bios.Hex(r, 16) + (camOk ? " => storage=" + camSt + " dir=" + camDir : " => 不支持"));
                    r = Bios.GetAmdPowerLimit(-1);
                    w("  AMD_PL_GET (0x0607) raw[0..15]: " + Bios.Hex(r, 16));
                    r = Bios.GetBootInfo();
                    w("  BOOT_INFO_GET (0x0E06) raw[0..31]: " + Bios.Hex(r, 32));
                    r = Bios.RawQuery(Bios.EAG_STATUS_GET, -1, -1);
                    w("  EAG_STATUS_GET (0x1202) raw[0..15]: " + Bios.Hex(r, 16) + " => " + Bios.GetEagStatus());
                    r = Bios.RawQuery(Bios.ESL_STATUS_GET, -1, -1);
                    w("  ESL_STATUS_GET (0x1302) raw[0..15]: " + Bios.Hex(r, 16) + " => " + Bios.GetEslStatus());
                    r = Bios.RawQuery(Bios.SMART_CHARGE_1203, -1, -1);
                    w("  SMART_CHARGE_1203 (0x1203) raw[0..15]: " + Bios.Hex(r, 16));
                    r = Bios.RawQuery(Bios.SMART_CHARGE_1403, -1, -1);
                    w("  SMART_CHARGE_1403 (0x1403) raw[0..15]: " + Bios.Hex(r, 16));
                    r = Bios.RawQuery(Bios.SMART_CHARGE_1603, -1, -1);
                    w("  SMART_CHARGE_1603 (0x1603) raw[0..15]: " + Bios.Hex(r, 16));
                }
                catch (Exception ex) { w("  BIOS call error: " + ex.Message); }
            }

            try
            {
                var hk = new HotkeyWatcher();
                hk.Start();
                hk.Stop();
                w("订阅 OemWMIEvent：OK");
            }
            catch (Exception ex) { w("订阅 OemWMIEvent：错误：" + ex.Message); }

            w("电源计划「平衡」：" + PowerMode.IsBalancedPlanActive());
            w("Windows 电源模式：" + PowerMode.Get());
            try { bool muted; w("音量：" + Audio.ChangeVolume(0, out muted) + "%, mute=" + muted); } catch (Exception ex) { w("Audio error: " + ex.Message); }
            try { w("所有麦克风已关闭：" + Audio.AreMicsMuted()); } catch (Exception ex) { w("Mic error: " + ex.Message); }
            try { w("Wi-Fi radio: " + WifiRadio.GetState()); } catch (Exception ex) { w("Wi-Fi error: " + ex.Message); }
            w("摄像头存在：" + Camera.IsPresent());
            bool ac, ch;
            w("电池：" + Battery.Percent(out ac, out ch) + "%，外接电源=" + ac + "，充电中=" + ch);

            string[] honor = { "OSD_Daemon", "MBAMessageCenter", "PCManager", "PCManagerTray", "HnPerfPowerNexus", "PCManagerMainService", "qaxdefender" };
            foreach (var n in honor)
                if (Process.GetProcessesByName(n).Length > 0) w("警告：正在运行 " + n + ".exe — PC Manager 会并行处理按键");

            string path = Path.Combine(Config.Dir, "diag.txt");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            if (!quiet) Process.Start("notepad.exe", "\"" + path + "\"");
            return 0;
        }
    }
}
