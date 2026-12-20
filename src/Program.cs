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
[assembly: System.Reflection.AssemblyDescription("Лёгкая замена PC Manager для ноутбуков MagicBook: OSD, режимы питания, лимит заряда")]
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
                case "--osd-preview": return OsdPreview(args.Length > 1 ? args[1] : Config.Dir);
                case "--install-autostart": return Autostart.Install(Application.ExecutablePath) ? 0 : 1;
                case "--remove-autostart": return Autostart.Remove() ? 0 : 1;
            }

            bool created;
            single = new Mutex(true, "Local\\MBHelper.SingleInstance", out created);
            if (!created)
            {
                // already running in the tray: just open its window
                if (!Ipc.Signal(Ipc.ShowSettings))
                    MessageBox.Show("MBHelper уже запущен (значок в трее).", "MBHelper", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
                new OsdItem { Icon = Glyph.Mic, Text = "Микрофон выключен", Crossed = true },
                new OsdItem { Icon = Glyph.Camera, Text = "Камера включена" },
                new OsdItem { Icon = Glyph.Wifi, Text = "Wi-Fi выключен", Crossed = true },
                new OsdItem { Icon = Glyph.Lightning, Text = "Режим производительности включён", Accent = Color.FromArgb(230, 130, 20) },
                new OsdItem { Icon = Glyph.Leaf, Text = "Экономия энергии" },
                new OsdItem { Icon = Glyph.Gauge, Text = "Сбалансированный" },
                new OsdItem { Icon = Glyph.Keyboard, Text = "Низкая", Level = 50 },
                new OsdItem { Icon = Glyph.Touchpad, Text = "Тачпад выключен", Crossed = true },
                new OsdItem { Icon = Glyph.Windows, Text = "Клавиша Windows заблокирована", Crossed = true },
                new OsdItem { Icon = Glyph.Charging, Text = "Зарядка до 90% (дозаряд с 70%)" },
                new OsdItem { Icon = Glyph.Warning, Text = "USB-C: ошибка согласования питания (PD)" },
                new OsdItem { Icon = Glyph.Monitor, Text = "Частота обновления 120 Гц" },
                new OsdItem { Icon = Glyph.Lock, Text = "Fn-Lock включён" },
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
            w("BIOS WMI (OemWMIMethod): " + (bios ? "OK" : "недоступен: " + err));
            if (bios)
            {
                try
                {
                    byte[] r = Bios.Call(Bios.BATTERY_THRESH_GET, -1, -1);
                    w("  BATTERY_THRESH_GET raw[0..15]: " + Bios.Hex(r, 16));
                    int a, b;
                    if (Bios.GetChargeThreshold(out a, out b)) w("  Лимит заряда: start=" + a + " end=" + b);
                    r = Bios.Call(Bios.FN_LOCK_GET, -1, -1);
                    w("  FN_LOCK_GET raw[0..15]: " + Bios.Hex(r, 16) + " => " + Bios.GetFnLock());
                    r = Bios.Call(Bios.CHARGE_TURBO_GET, -1, -1);
                    int turbo = Bios.GetChargeTurbo();
                    w("  CHARGE_TURBO_GET raw[0..15]: " + Bios.Hex(r, 16) + " => " + (turbo == 1 ? "ускорение зарядки вкл." : turbo == 0 ? "выкл." : "не поддерживается"));
                    r = Bios.Call(Bios.PERF_MODE_GET, -1, -1);
                    w("  PERF_MODE_GET raw[0..15]: " + Bios.Hex(r, 16) + " => " + Bios.LaptopModeName(Bios.GetLaptopMode()));
                    r = Bios.Call(Bios.PERF_SUPPORT_GET, -1, -1);
                    w("  PERF_SUPPORT_GET raw[0..15]: " + Bios.Hex(r, 16) + " => уровень " + Bios.GetPerfSupportLevel());
                    foreach (var s in new[] { new { Id = Bios.SENSOR_CPU, Name = "процессор" }, new { Id = Bios.SENSOR_GPU, Name = "видеоядро" }, new { Id = Bios.SENSOR_BATTERY, Name = "батарея" } })
                    {
                        int t = Bios.GetTemperature(s.Id);
                        w("  Температура (" + s.Name + ", датчик " + s.Id + "): " + (t == int.MinValue ? "нет" : t + " °C"));
                    }
                    for (int fan = 0; fan < 2; fan++)
                    {
                        int rpm = Bios.GetFanRpm(fan);
                        w("  Вентилятор " + (fan + 1) + ": " + (rpm < 0 ? "нет" : rpm + " об/мин"));
                    }
                    int lid = Bios.GetLidPowerOn();
                    w("  Включение при открытии крышки: " + (lid == 1 ? "вкл." : lid == 0 ? "выкл." : "не поддерживается"));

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
                    w("  CAM_STATUS_GET (0x3706) raw[0..15]: " + Bios.Hex(r, 16) + (camOk ? " => storage=" + camSt + " dir=" + camDir : " => не поддерживается"));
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
                w("Подписка на OemWMIEvent: OK");
            }
            catch (Exception ex) { w("Подписка на OemWMIEvent: ошибка: " + ex.Message); }

            w("Схема питания «Сбалансированная»: " + PowerMode.IsBalancedPlanActive());
            w("Режим питания Windows: " + PowerMode.Get());
            try { bool muted; w("Громкость: " + Audio.ChangeVolume(0, out muted) + "%, mute=" + muted); } catch (Exception ex) { w("Audio error: " + ex.Message); }
            try { w("Все микрофоны выключены: " + Audio.AreMicsMuted()); } catch (Exception ex) { w("Mic error: " + ex.Message); }
            try { w("Wi-Fi radio: " + WifiRadio.GetState()); } catch (Exception ex) { w("Wi-Fi error: " + ex.Message); }
            w("Камера присутствует: " + Camera.IsPresent());
            bool ac, ch;
            w("Батарея: " + Battery.Percent(out ac, out ch) + "%, сеть=" + ac + ", заряжается=" + ch);

            string[] honor = { "OSD_Daemon", "MBAMessageCenter", "PCManager", "PCManagerTray", "HnPerfPowerNexus", "PCManagerMainService", "qaxdefender" };
            foreach (var n in honor)
                if (Process.GetProcessesByName(n).Length > 0) w("ВНИМАНИЕ: запущен " + n + ".exe — PC Manager будет обрабатывать клавиши параллельно");

            string path = Path.Combine(Config.Dir, "diag.txt");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
            if (!quiet) Process.Start("notepad.exe", "\"" + path + "\"");
            return 0;
        }
    }
}
