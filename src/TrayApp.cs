using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace MBHelper
{
    sealed class TrayApp : ApplicationContext
    {
        // Hotkey codes reported by the BIOS in OemWMIEvent.Force (same table HONOR's OSD_Daemon uses).
        const int KEY_BRIGHTNESS_DOWN = 0x281, KEY_BRIGHTNESS_UP = 0x282, KEY_TOUCHPAD_ON = 0x283;
        const int KEY_MUTE = 0x284, KEY_VOL_DOWN = 0x285, KEY_VOL_UP = 0x286, KEY_MIC = 0x287;
        const int KEY_CAMERA = 0x288, KEY_WIFI = 0x289, KEY_PCMANAGER = 0x28A;
        const int KEY_WIN_ON = 0x28C, KEY_WIN_OFF = 0x28D, KEY_SCREENSHOT = 0x28E, KEY_F11_LONG = 0x28F;
        const int EVT_TBT_ERROR = 0x290, EVT_TBT_HIGH_POWER = 0x291, EVT_PD_ERROR = 0x293, EVT_VIDEO_OUT_ERROR = 0x294;
        const int EVT_BAD_CHARGER = 0x296;
        const int EVT_PERF_OFF = 0x2A0, EVT_PERF_ON = 0x2A1, KEY_TOUCHPAD_OFF = 0x2A3;
        const int EVT_PERF_FAIL_CHARGER = 0x2A5, EVT_PERF_FAIL = 0x2A6, KEY_REFRESH_RATE = 0x2A7, EVT_PERF_HUNTER = 0x2A8;
        // same mapping as HONOR's OSD: 0x2B1 Off, 0x2B2 Low, 0x2B3 High, 0x2B4 Auto
        const int EVT_KBD_OFF = 0x2B1, EVT_KBD_LOW = 0x2B2, EVT_KBD_HIGH = 0x2B3, EVT_KBD_AUTO = 0x2B4;
        const int EVT_CAM_OUT = 0x2E0, EVT_CAM_IN = 0x2E1;

        static readonly Color Green = Color.FromArgb(16, 160, 80), Orange = Color.FromArgb(230, 130, 20), Red = Color.FromArgb(220, 50, 50);

        Config cfg;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly EventWaitHandle[] ipcEvents;
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly OsdWindow osd = new OsdWindow();
        readonly HotkeyWatcher hotkeys = new HotkeyWatcher();
        readonly System.Windows.Forms.Timer statusTimer = new System.Windows.Forms.Timer();
        readonly SynchronizationContext ui;
        readonly bool biosOk;
        Icon trayIcon;

        ToolStripMenuItem miStatus, miEco, miBalanced, miPerf, miLaptop, miCharge, miTurbo, miFnLock, miEyeCare, miAutostart;
        // the firmware may report a mode we set ourselves as an Fn+P event; don't show its OSD twice
        int ownModeChangeTick, ownModeChangeCode;
        static readonly int[][] ChargePresets = { new[] { 0, 100 }, new[] { 70, 90 }, new[] { 50, 80 }, new[] { 40, 70 } };

        public TrayApp(Config cfg, bool openWindow)
        {
            this.cfg = cfg;
            ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            osd.Configure(cfg.Num("OsdSeconds", 1.6), cfg.Get("OsdPosition"));

            string err;
            biosOk = Bios.IsAvailable(out err);
            Log.Write("start: elevated={0} bios={1} {2}", Autostart.IsElevated(), biosOk, err ?? "");

            // first run of this version: learn which keys this laptop has from earlier log entries
            if (cfg.Get("SeenKeys") == "")
            {
                var ids = KeyInfo.FromLog(Log.FilePath);
                if (ids.Count > 0) cfg.Set("SeenKeys", string.Join(",", ids.ToArray()));
            }

            BuildMenu();
            Win11Menu.Attach(menu);
            tray.ContextMenuStrip = menu;
            tray.MouseUp += delegate (object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) OpenSettings(); };
            tray.Visible = true;

            // requests from a second MBHelper.exe launch and from the settings window
            ipcEvents = new[] { Ipc.Create(Ipc.ShowSettings), Ipc.Create(Ipc.ReloadConfig), Ipc.Create(Ipc.OsdDemo) };
            Ipc.Listen(ipcEvents, delegate (int i)
            {
                ui.Post(delegate
                {
                    if (i == 0) OpenSettings();
                    else if (i == 1) ReloadConfig();
                    else OsdDemo();
                }, null);
            });

            hotkeys.KeyPressed += delegate (int code) { ui.Post(delegate { OnKey(code); }, null); };
            hotkeys.Failed += delegate (string why) { Log.Write("hotkey watcher stopped: " + why); ui.Post(delegate { RestartWatcherLater(5000); }, null); };
            StartWatcher();

            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            statusTimer.Interval = 30000;
            statusTimer.Tick += delegate { UpdateStatus(); };
            statusTimer.Start();

            ApplyStartupSettings();
            UpdateStatus();

            if (!Autostart.IsElevated())
                tray.ShowBalloonTip(5000, "MBHelper", "未以管理员权限运行：Fn 按键和 BIOS 功能不可用。", ToolTipIcon.Warning);
            if (openWindow) OpenSettings();
        }

        // ------------------------------------------------------------------ settings window (WinUI 3, separate process)

        public static string SettingsExe
        {
            get { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.ExecutablePath), "settings", "MBHelper.Settings.exe"); }
        }

        /// <summary>
        /// Returns settings\MBHelper.Settings.exe if present (slim build), otherwise extracts the embedded
        /// SettingsPayload.gz once into %LOCALAPPDATA%\MBHelper\runtime\ (true single-EXE portable build).
        /// </summary>
        static string ResolveSettingsExe()
        {
            string local = SettingsExe;
            if (System.IO.File.Exists(local)) return local;

            try
            {
                var asm = System.Reflection.Assembly.GetExecutingAssembly();
                using (var res = asm.GetManifestResourceStream("SettingsPayload.gz"))
                {
                    if (res == null) return null;
                    string tag = res.Length.ToString() + "-" + System.IO.File.GetLastWriteTimeUtc(Application.ExecutablePath).Ticks.ToString();
                    string dir = System.IO.Path.Combine(Config.Dir, "runtime", tag);
                    string target = System.IO.Path.Combine(dir, "MBHelper.Settings.exe");
                    if (System.IO.File.Exists(target) && new System.IO.FileInfo(target).Length > 0)
                        return target;

                    System.IO.Directory.CreateDirectory(dir);
                    string tmp = target + ".tmp";
                    using (var gz = new System.IO.Compression.GZipStream(res, System.IO.Compression.CompressionMode.Decompress))
                    using (var fs = System.IO.File.Create(tmp))
                        gz.CopyTo(fs);
                    if (System.IO.File.Exists(target)) System.IO.File.Delete(target);
                    System.IO.File.Move(tmp, target);
                    return target;
                }
            }
            catch (Exception ex)
            {
                Log.Write("extract embedded settings failed: " + ex.Message);
                return null;
            }
        }

        void OpenSettings() { OpenSettings(null); }

        void OpenSettings(string page)
        {
            if (!string.IsNullOrEmpty(page))
            {
                try { Config.Load().Set("PendingPage", page); } catch (Exception ex) { Log.Write("pending page failed: " + ex.Message); }
            }
            string exe = ResolveSettingsExe();
            if (string.IsNullOrEmpty(exe) || !System.IO.File.Exists(exe)) { ShowMenuAtCursor(); return; }
            try
            {
                Native.AllowSetForegroundWindow(Native.ASFW_ANY);
                // a running window activates itself and the new process exits
                Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = System.IO.Path.GetDirectoryName(exe) });
            }
            catch (Exception ex) { Log.Write("open settings failed: " + ex.Message); ShowMenuAtCursor(); }
        }

        void ReloadConfig()
        {
            cfg = Config.Load();
            osd.Configure(cfg.Num("OsdSeconds", 1.6), cfg.Get("OsdPosition"));
            EyeCare.ApplyConfigured(cfg);
            ApplyOptionalTools();
            UpdateStatus();
            Log.Write("settings reloaded");
        }

        /// <summary>Float speed widget and popup guard: both are driven by settings.ini and applied here on the tray UI thread.</summary>
        void ApplyOptionalTools()
        {
            try
            {
                if (cfg.Bool("FloatNet"))
                {
                    FloatWindow f = FloatWindow.Current;
                    if (f == null) f = FloatWindow.Instance;
                    if (f != null) f.ShowWidget();
                }
                else
                {
                    FloatWindow f = FloatWindow.Current;
                    if (f != null) f.CloseWidget();
                }
            }
            catch (Exception ex) { Log.Write("float net apply: " + ex.Message); }
            try
            {
                if (cfg.Bool("PopupGuard"))
                {
                    if (!PopupGuard.Running) PopupGuard.Start();
                }
                else if (PopupGuard.Running)
                {
                    PopupGuard.Stop();
                }
            }
            catch (Exception ex) { Log.Write("popup guard apply: " + ex.Message); }
            try
            {
                string ab = cfg.Get("AutoBrightness").ToLowerInvariant();
                if (ab == "on" || ab == "off")
                {
                    bool want = ab == "on";
                    int cur = AutoBrightness.Get();
                    if (cur >= 0 && (cur == 1) != want) AutoBrightness.Set(want);
                }
            }
            catch (Exception ex) { Log.Write("auto brightness apply: " + ex.Message); }
            try
            {
                string hdr = cfg.Get("HdrOnStart").ToLowerInvariant();
                if (hdr == "on" || hdr == "off")
                {
                    bool want = hdr == "on";
                    if (Display.HdrEnabled() != (want ? 1 : 0))
                    {
                        string herr = null;
                        Display.SetHdr(want, out herr);
                    }
                }
            }
            catch (Exception ex) { Log.Write("hdr apply: " + ex.Message); }
            try
            {
                if (cfg.Bool("FanCurveEnabled"))
                {
                    string ferr = null;
                    if (!FanControl.IsRunning() && !FanControl.Start(out ferr))
                    {
                        Log.Write("fan curve not started: " + (ferr ?? ""));
                        cfg.Set("FanCurveEnabled", "false");
                    }
                }
                else if (FanControl.IsRunning()) FanControl.Stop();
            }
            catch (Exception ex) { Log.Write("fan curve apply: " + ex.Message); }
        }

        void OsdDemo()
        {
            var m = PowerMode.Get();
            var items = new[]
            {
                new OsdItem { Icon = Glyph.Volume2, Level = 60 },
                new OsdItem { Icon = Glyph.Mic, Text = "麦克风已关闭", Crossed = true },
                new OsdItem { Icon = m == PerfMode.Performance ? Glyph.Lightning : m == PerfMode.Eco ? Glyph.Leaf : Glyph.Gauge, Text = PowerMode.Name(m),
                              Accent = m == PerfMode.Performance ? Orange : m == PerfMode.Eco ? Green : Color.Empty },
            };
            int n = 0;
            osd.ShowItem(items[n++]);
            var t = new System.Windows.Forms.Timer { Interval = 1100 };
            t.Tick += delegate
            {
                if (n >= items.Length) { t.Stop(); t.Dispose(); return; }
                osd.ShowItem(items[n++]);
            };
            t.Start();
        }

        static void NotifyWindow() { Ipc.Signal(Ipc.StateChanged); }

        // ------------------------------------------------------------------ startup / power events

        void StartWatcher()
        {
            try { hotkeys.Start(); Log.Write("hotkey watcher started"); }
            catch (Exception ex) { Log.Write("hotkey watcher failed: " + ex.Message); RestartWatcherLater(10000); }
        }

        void RestartWatcherLater(int ms)
        {
            var t = new System.Windows.Forms.Timer { Interval = ms };
            t.Tick += delegate { t.Stop(); t.Dispose(); StartWatcher(); };
            t.Start();
        }

        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
                ui.Post(delegate
                {
                    Log.Write("resume");
                    RestartWatcherLater(3000);
                    var t = new System.Windows.Forms.Timer { Interval = 4000 };
                    t.Tick += delegate { t.Stop(); t.Dispose(); SyncMicLed(); UpdateStatus(); };
                    t.Start();
                }, null);
            else if (e.Mode == PowerModes.StatusChange)
                ui.Post(delegate { UpdateStatus(); }, null);
        }

        void ApplyStartupSettings()
        {
            PerfMode saved;
            if (Enum.TryParse(cfg.Get("PowerMode"), true, out saved) && saved != PerfMode.Unknown && PowerMode.Get() != saved)
                PowerMode.Set(saved);

            if (biosOk && cfg.Bool("ReapplyChargeLimitOnStart"))
            {
                int a, b;
                if (ParseRange(cfg.Get("ChargeLimit"), out a, out b))
                {
                    int ca, cb;
                    bool read = Safe(delegate { return Bios.GetChargeThreshold(out ca, out cb) && (ca != a || cb != b); }, false);
                    if (read) SetCharge(a, b, false);
                }
                string turbo = cfg.Get("ChargeTurbo").ToLowerInvariant();
                if (turbo == "on" || turbo == "off")
                {
                    bool want = turbo == "on";
                    int cur = Safe(delegate { return Bios.GetChargeTurbo(); }, -1);
                    if (cur >= 0 && (cur == 1) != want) SetTurbo(want, false);
                }
            }
            SyncMicLed();
            EyeCare.ApplyConfigured(cfg);
            ApplyOptionalTools();
        }

        static bool ParseRange(string s, out int a, out int b)
        {
            a = b = -1;
            if (string.IsNullOrEmpty(s)) return false;
            var p = s.Split('-');
            return p.Length == 2 && int.TryParse(p[0].Trim(), out a) && int.TryParse(p[1].Trim(), out b) && a >= 0 && b <= 100 && a < b;
        }

        delegate T Fn<T>();
        static T Safe<T>(Fn<T> f, T fallback)
        {
            try { return f(); }
            catch (Exception ex) { Log.Write("error: " + ex.Message); return fallback; }
        }

        // ------------------------------------------------------------------ hotkeys

        void Show(string icon, string text, bool crossed = false, int level = -1, Color accent = default(Color))
        {
            osd.ShowItem(new OsdItem { Icon = icon, Text = text, Crossed = crossed, Level = level, Accent = accent });
        }

        void OnKey(int code)
        {
            Log.Write("key 0x{0:X3}", code);
            string id = KeyInfo.IdOf(code);
            try
            {
                RememberKey(id);
                var def = KeyInfo.Find(code);
                string act = cfg.KeyAction(id);
                if (act == "none") return; // turned off on the Keys page
                if (act != "default" && (def == null || def.Rebindable)) { RunAction(act, id); return; }
                HandleKey(code);
            }
            catch (Exception ex) { Log.Write("key 0x{0:X3} failed: {1}", code, ex); }
        }

        /// <summary>The Keys page lists only keys this laptop has sent; an open window also highlights the pressed one.</summary>
        void RememberKey(string id)
        {
            var seen = KeyInfo.ParseSeen(cfg.Get("SeenKeys"));
            if (!seen.Contains(id))
            {
                seen.Add(id);
                cfg.Set("SeenKeys", string.Join(",", seen.ToArray()));
            }
            Mutex m;
            if (Mutex.TryOpenExisting(@"Local\MBHelper.Settings.SingleInstance", out m))
            {
                m.Dispose();
                KeyInfo.WriteLastKey(id);
                Ipc.Signal(Ipc.KeyPressed);
            }
        }

        void RunAction(string act, string id)
        {
            switch (act)
            {
                case "mbhelper": OpenSettings(); break;
                case "screenshot": Launcher.Run("ms-screenclip:", ""); break;
                case "playpause": MediaKey(0xB3); break;
                case "next": MediaKey(0xB0); break;
                case "prev": MediaKey(0xB1); break;
                default:
                    if (act.StartsWith("key:", StringComparison.OrdinalIgnoreCase))
                    {
                        string combo = act.Substring(4).Trim();
                        Log.Write("hotkey {0} -> {1}", id, combo);
                        InputSend.SendCombo(combo);
                    }
                    else if (act.StartsWith("macro:", StringComparison.OrdinalIgnoreCase))
                    {
                        string spec = act.Substring(6).Trim();
                        Log.Write("macro {0} -> {1}", id, spec);
                        InputSend.RunMacro(spec);
                    }
                    else if (act.StartsWith("run:", StringComparison.OrdinalIgnoreCase))
                    {
                        string spec = act.Substring(4);
                        int bar = spec.IndexOf('|');
                        string target = bar >= 0 ? spec.Substring(0, bar) : spec;
                        string args = bar >= 0 ? spec.Substring(bar + 1) : "";
                        if (!Launcher.Run(target, args))
                            Show(Glyph.Warning, "启动失败 " + System.IO.Path.GetFileName(target.Trim('"')), false, -1, Red);
                    }
                    else Log.Write("unknown action '{0}' for key {1}", act, id);
                    break;
            }
        }

        static void MediaKey(byte vk)
        {
            const int KEYEVENTF_EXTENDEDKEY = 1, KEYEVENTF_KEYUP = 2;
            Native.keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY, UIntPtr.Zero);
            Native.keybd_event(vk, 0, KEYEVENTF_EXTENDEDKEY | KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        void HandleKey(int code)
        {
            switch (code)
            {
                case KEY_BRIGHTNESS_DOWN:
                case KEY_BRIGHTNESS_UP:
                    // Windows changes the brightness itself (ACPI video) but shows nothing on this laptop
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        Thread.Sleep(120);
                        int level = Brightness.Get();
                        if (level >= 0) ui.Post(delegate { Show(Glyph.Brightness, null, false, level); }, null);
                    });
                    break;

                case KEY_MUTE:
                    {
                        int vol;
                        bool muted = Audio.ToggleSpeakerMute(out vol);
                        ShowVolume(vol, muted);
                    }
                    break;

                case KEY_VOL_DOWN:
                case KEY_VOL_UP:
                    {
                        int step = (int)Math.Max(1, Math.Min(25, cfg.Num("VolumeStep", 2)));
                        bool muted;
                        int vol = Audio.ChangeVolume(code == KEY_VOL_UP ? step : -step, out muted);
                        ShowVolume(vol, muted);
                    }
                    break;

                case KEY_MIC:
                    {
                        bool mute = !Audio.AreMicsMuted();
                        int n = Audio.SetMicsMuted(mute);
                        if (biosOk) Safe(delegate { return Bios.SetMicLed(mute); }, false);
                        if (n == 0) Show(Glyph.Mic, "未找到麦克风", true);
                        else Show(Glyph.Mic, mute ? "麦克风已关闭" : "麦克风已开启", mute);
                    }
                    break;

                case KEY_CAMERA:
                    // With PC Manager running, its OSD_Daemon cuts the camera's power through a HONOR service:
                    // only report the result. Without it, switch the camera device off/on in Windows ourselves.
                    bool honorHandles = Process.GetProcessesByName("OSD_Daemon").Length > 0;
                    ThreadPool.QueueUserWorkItem(delegate
                    {
                        int st;
                        if (honorHandles) { Thread.Sleep(1200); st = Camera.State(); }
                        else st = Camera.Toggle();
                        ui.Post(delegate
                        {
                            if (st == 1) Show(Glyph.Camera, "摄像头已开启");
                            else if (st == 0) Show(Glyph.Camera, "摄像头已关闭", true);
                            else Show(Glyph.Camera, honorHandles ? "摄像头已关闭" : "摄像头已断电，Windows 无法识别", true);
                        }, null);
                    });
                    break;

                case KEY_WIFI:
                    {
                        int st = WifiRadio.GetState();
                        if (st < 0) { Show(Glyph.Wifi, "未找到 Wi-Fi 适配器", true); break; }
                        bool on = st == 0;
                        bool ok = WifiRadio.SetState(on);
                        if (!ok) Show(Glyph.Wifi, "切换 Wi-Fi 失败", true, -1, Red);
                        else Show(Glyph.Wifi, on ? "Wi-Fi 已开启" : "Wi-Fi 已关闭", !on);
                    }
                    break;

                case KEY_PCMANAGER:
                    OpenSettings();
                    break;

                case KEY_WIN_ON: Show(Glyph.Windows, "Windows 键已启用"); break;
                case KEY_WIN_OFF: Show(Glyph.Windows, "Windows 键已锁定", true); break;

                case KEY_SCREENSHOT:
                    Launcher.Run("ms-screenclip:", "");
                    break;

                case KEY_TOUCHPAD_ON: Show(Glyph.Touchpad, "触控板已开启"); break;
                case KEY_TOUCHPAD_OFF: Show(Glyph.Touchpad, "触控板已关闭", true); break;

                case EVT_TBT_ERROR: Show(Glyph.Warning, "USB4/Thunderbolt：设备受限运行", false, -1, Orange); break;
                case EVT_TBT_HIGH_POWER: Show(Glyph.Warning, "USB4/Thunderbolt：设备功耗过大", false, -1, Orange); break;
                case EVT_PD_ERROR: Show(Glyph.Warning, "USB-C：电源协商 (PD) 错误", false, -1, Orange); break;
                case EVT_VIDEO_OUT_ERROR: Show(Glyph.Warning, "USB-C：此端口不支持视频输出", false, -1, Orange); break;
                case EVT_BAD_CHARGER: Show(Glyph.Charging, "非标准电源适配器 — 充电可能较慢", false, -1, Orange); break;

                case EVT_PERF_ON: if (!IsEchoOfOwnModeChange(code)) OnFnPerf("on", PerfMode.Performance, "性能模式已开启"); break;
                case EVT_PERF_HUNTER: if (!IsEchoOfOwnModeChange(code)) OnFnPerf("hunter", PerfMode.Performance, "Hunter 模式（最大性能）"); break;
                case EVT_PERF_OFF: if (!IsEchoOfOwnModeChange(code)) OnFnPerf("off", PerfMode.Balanced, "性能模式已关闭"); break;
                case EVT_PERF_FAIL_CHARGER: Show(Glyph.Lightning, "性能模式不可用：需要原装电源适配器", true, -1, Orange); break;
                case EVT_PERF_FAIL: Show(Glyph.Lightning, "切换性能模式失败", true, -1, Red); break;

                case KEY_REFRESH_RATE:
                    {
                        int before;
                        int hz = RefreshRate.Toggle(out before);
                        Show(Glyph.Monitor, hz > 0 ? "刷新率 " + hz + " Hz" : "切换刷新率失败");
                    }
                    break;

                case EVT_KBD_OFF: Show(Glyph.Keyboard, "背光已关闭", true); break;
                case EVT_KBD_LOW: Show(Glyph.Keyboard, "低", false, 50); break;
                case EVT_KBD_HIGH: Show(Glyph.Keyboard, "高", false, 100); break;
                case EVT_KBD_AUTO: Show(Glyph.Keyboard, "背光：自动"); break;

                case KEY_F11_LONG:
                    // Rebindable in KeyInfo (id "28F"); default action is none.
                    break;

                case EVT_CAM_OUT: Show(Glyph.Camera, "摄像头已升起"); break;
                case EVT_CAM_IN: Show(Glyph.Camera, "摄像头已收回", true); break;

                default:
                    if (cfg.Bool("ShowUnknownKeys")) Show(Glyph.Info, "按键 0x" + code.ToString("X3"));
                    break;
            }
        }

        void ShowVolume(int vol, bool muted)
        {
            if (vol < 0) { Show(Glyph.Mute, "没有音频输出设备", true); return; }
            string icon = muted || vol == 0 ? Glyph.Mute : vol < 34 ? Glyph.Volume1 : vol < 67 ? Glyph.Volume2 : Glyph.Volume3;
            Show(icon, null, false, muted ? 0 : vol);
        }

        void OnFnPerf(string firmwareState, PerfMode mode, string text)
        {
            // remembered for the window's fallback when the BIOS does not answer PERF_MODE_GET
            cfg.Set("FnPMode", firmwareState);
            cfg.Set("FnPTime", DateTime.Now.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
            if (cfg.Bool("SyncPowerModeWithFnP") && PowerMode.Get() != mode)
            {
                PowerMode.Set(mode);
                cfg.Set("PowerMode", mode.ToString());
            }
            Show(mode == PerfMode.Performance ? Glyph.Lightning : Glyph.Gauge, text, false, -1, mode == PerfMode.Performance ? Orange : Color.Empty);
            UpdateStatus();
            NotifyWindow();
        }

        void SyncMicLed()
        {
            if (!biosOk || cfg.KeyAction("287") != "default") return;
            Safe(delegate { return Bios.SetMicLed(Audio.AreMicsMuted()); }, false);
        }

        static void Start(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex) { Log.Write("start '{0}' failed: {1}", target, ex.Message); }
        }

        // ------------------------------------------------------------------ menu

        void BuildMenu()
        {
            var miOpen = new ToolStripMenuItem("打开 MBHelper", null, delegate { OpenSettings(); });
            miOpen.Font = new Font(miOpen.Font, FontStyle.Bold);
            menu.Items.Add(miOpen);

            var miTools = new ToolStripMenuItem("工具箱");
            miTools.DropDownItems.Add(new ToolStripMenuItem("系统工具", null, delegate { OpenSettings("tools"); }));
            miTools.DropDownItems.Add(new ToolStripMenuItem("清理", null, delegate { OpenSettings("cleanup"); }));
            miTools.DropDownItems.Add(new ToolStripMenuItem("启动项", null, delegate { OpenSettings("startup"); }));
            miTools.DropDownItems.Add(new ToolStripMenuItem("软件管理", null, delegate { OpenSettings("apps"); }));
            miTools.DropDownItems.Add(new ToolStripMenuItem("系统信息", null, delegate { OpenSettings("sysinfo"); }));
            miTools.DropDownItems.Add(new ToolStripMenuItem("设备与驱动", null, delegate { OpenSettings("device"); }));
            miTools.DropDownItems.Add(new ToolStripMenuItem("硬件调节", null, delegate { OpenSettings("hw"); }));
            miTools.DropDownItems.Add(new ToolStripMenuItem("荣耀服务", null, delegate { OpenSettings("honor"); }));
            menu.Items.Add(miTools);
            miStatus = new ToolStripMenuItem("MBHelper") { Enabled = false };
            menu.Items.Add(miStatus);
            menu.Items.Add(new ToolStripSeparator());

            miEco = new ToolStripMenuItem("节能", null, delegate { SetMode(PerfMode.Eco); });
            miBalanced = new ToolStripMenuItem("平衡", null, delegate { SetMode(PerfMode.Balanced); });
            miPerf = new ToolStripMenuItem("性能", null, delegate { SetMode(PerfMode.Performance); });
            menu.Items.Add(miEco);
            menu.Items.Add(miBalanced);
            menu.Items.Add(miPerf);

            miLaptop = new ToolStripMenuItem("笔记本模式 (Fn+P)");
            foreach (int m in new[] { Bios.MODE_NORMAL, Bios.MODE_PERFORMANCE, Bios.MODE_HUNTER })
            {
                int mode = m;
                miLaptop.DropDownItems.Add(new ToolStripMenuItem(Bios.LaptopModeName(mode), null, delegate { SetLaptopMode(mode); }) { Tag = mode });
            }
            miLaptop.Enabled = biosOk;
            menu.Items.Add(miLaptop);
            menu.Items.Add(new ToolStripSeparator());

            miCharge = new ToolStripMenuItem("电池充电限制");
            foreach (var p in ChargePresets)
            {
                int a = p[0], b = p[1];
                string label = a == 0 && b == 100 ? "不限制（充至 100%）" : "开始充电于 " + a + "% 充到 " + b + "%";
                miCharge.DropDownItems.Add(new ToolStripMenuItem(label, null, delegate { SetCharge(a, b, true); }) { Tag = p });
            }
            miCharge.Enabled = biosOk;
            menu.Items.Add(miCharge);

            miTurbo = new ToolStripMenuItem("快充", null, delegate { ToggleTurbo(); });
            miTurbo.Enabled = biosOk;
            menu.Items.Add(miTurbo);

            miFnLock = new ToolStripMenuItem("Fn-Lock（F1–F12 无需 Fn）", null, delegate { ToggleFnLock(); });
            miFnLock.Enabled = biosOk;
            menu.Items.Add(miFnLock);

            miEyeCare = new ToolStripMenuItem("护眼");
            foreach (var ec in new[] { new[] { "off", "关" }, new[] { "low", "柔和" }, new[] { "medium", "暖色" }, new[] { "high", "阅读" } })
            {
                string mode = ec[0];
                miEyeCare.DropDownItems.Add(new ToolStripMenuItem(ec[1], null, delegate { SetEyeCare(mode); }) { Tag = mode });
            }
            menu.Items.Add(miEyeCare);
            menu.Items.Add(new ToolStripSeparator());

            miAutostart = new ToolStripMenuItem("登录 Windows 时启动", null, delegate { ToggleAutostart(); });
            menu.Items.Add(miAutostart);
            menu.Items.Add(new ToolStripMenuItem("设置 (settings.ini)", null, delegate { OpenInNotepad(Config.FilePath); }));
            menu.Items.Add(new ToolStripMenuItem("日志", null, delegate { OpenInNotepad(Log.FilePath); }));
            menu.Items.Add(new ToolStripMenuItem("重启", null, delegate { Restart(); }));
            menu.Items.Add(new ToolStripMenuItem("退出", null, delegate { ExitThread(); }));

            menu.Opening += delegate { RefreshMenu(); };
        }

        static void OpenInNotepad(string path)
        {
            try { Process.Start("notepad.exe", "\"" + path + "\""); } catch { }
        }

        void ShowMenuAtCursor()
        {
            // NotifyIcon.ShowContextMenu makes the tray window foreground first, so the menu closes
            // when the user clicks elsewhere (works both from the tray and from the Fn hotkey).
            var mi = typeof(NotifyIcon).GetMethod("ShowContextMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (mi != null) mi.Invoke(tray, null);
            else menu.Show(Cursor.Position);
        }

        void RefreshMenu()
        {
            var m = PowerMode.Get();
            miEco.Checked = m == PerfMode.Eco;
            miBalanced.Checked = m == PerfMode.Balanced;
            miPerf.Checked = m == PerfMode.Performance;
            bool balancedPlan = PowerMode.IsBalancedPlanActive();
            miEco.Enabled = miBalanced.Enabled = miPerf.Enabled = balancedPlan;
            if (!balancedPlan) miStatus.Text = "仅在使用「平衡」电源计划时可用";

            if (biosOk)
            {
                int a = -1, b = -1;
                bool ok = Safe(delegate { return Bios.GetChargeThreshold(out a, out b); }, false);
                foreach (ToolStripMenuItem it in miCharge.DropDownItems)
                {
                    var p = (int[])it.Tag;
                    it.Checked = ok && ((p[0] == a && p[1] == b) || (p[0] == 0 && p[1] == 100 && (b == 0 || b == 100) && a == 0));
                }
                miCharge.Text = ok ? "电池充电限制：" + (b == 0 || b == 100 ? "否" : a + "–" + b + "%") : "电池充电限制（读取错误）";

                int lm = Safe(delegate { return Bios.GetLaptopMode(); }, -1);
                int level = lm < 0 ? -1 : Safe(delegate { return Bios.GetPerfSupportLevel(); }, -1);
                miLaptop.Enabled = lm >= 0;
                miLaptop.Text = lm >= 0 ? "笔记本模式 (Fn+P)：" + Bios.LaptopModeName(lm).ToLowerInvariant() : "笔记本模式 (Fn+P)（BIOS 无响应）";
                foreach (ToolStripMenuItem it in miLaptop.DropDownItems)
                {
                    int itemMode = (int)it.Tag;
                    it.Checked = itemMode == lm;
                    it.Visible = true; // Hunter 始终列出，BIOS 不支持时由调用结果提示
                }

                int turbo = Safe(delegate { return Bios.GetChargeTurbo(); }, -1);
                miTurbo.Enabled = turbo >= 0;
                miTurbo.Checked = turbo == 1;
                miTurbo.Text = turbo >= 0 ? "快充" : "快充（不支持）";

                int fn = Safe(delegate { return Bios.GetFnLock(); }, -1);
                miFnLock.Enabled = fn >= 0;
                miFnLock.Checked = fn == 1;
            }
            string eyeMode = EyeCare.Normalize(cfg.Get("EyeCareMode"));
            foreach (ToolStripMenuItem it in miEyeCare.DropDownItems)
                it.Checked = string.Equals((string)it.Tag, eyeMode, StringComparison.OrdinalIgnoreCase);

            miAutostart.Checked = Autostart.IsInstalled();
            miAutostart.Enabled = Autostart.IsElevated();
        }

        void SetMode(PerfMode m)
        {
            if (PowerMode.Set(m))
            {
                cfg.Set("PowerMode", m.ToString());
                Show(m == PerfMode.Performance ? Glyph.Lightning : m == PerfMode.Eco ? Glyph.Leaf : Glyph.Gauge, PowerMode.Name(m), false, -1,
                    m == PerfMode.Performance ? Orange : m == PerfMode.Eco ? Green : Color.Empty);
            }
            else Show(Glyph.Lightning, "切换模式失败", true, -1, Red);
            UpdateStatus();
            NotifyWindow();
        }

        /// <summary>Same as pressing Fn+P: switches the firmware's own mode, then follows with the Windows power mode.</summary>
        void SetLaptopMode(int mode)
        {
            if (mode != Bios.MODE_NORMAL && SystemInformation.PowerStatus.PowerLineStatus != PowerLineStatus.Online)
            {
                // PC Manager refuses this too (PerfModeSdk: dc_mode_not_ac_online)
                Show(Glyph.Lightning, "「" + Bios.LaptopModeName(mode) + "」模式仅支持外接电源", true, -1, Orange);
                return;
            }
            bool ok = Safe(delegate { return Bios.SetLaptopMode(mode); }, false);
            Log.Write("laptop mode {0}: {1}", mode, ok ? "ok" : "failed");
            if (!ok) { Show(Glyph.Lightning, "BIOS 拒绝了模式「" + Bios.LaptopModeName(mode) + "」", true, -1, Red); return; }
            ownModeChangeTick = Environment.TickCount;
            ownModeChangeCode = mode == Bios.MODE_NORMAL ? EVT_PERF_OFF : mode == Bios.MODE_PERFORMANCE ? EVT_PERF_ON : EVT_PERF_HUNTER;
            OnFnPerf(mode == Bios.MODE_NORMAL ? "off" : mode == Bios.MODE_PERFORMANCE ? "on" : "hunter",
                     mode == Bios.MODE_NORMAL ? PerfMode.Balanced : PerfMode.Performance,
                     mode == Bios.MODE_NORMAL ? "性能模式已关闭" : "笔记本模式：" + Bios.LaptopModeName(mode));
        }

        bool IsEchoOfOwnModeChange(int code)
        {
            return code == ownModeChangeCode && unchecked(Environment.TickCount - ownModeChangeTick) < 3000;
        }

        void SetCharge(int a, int b, bool showOsd)
        {
            bool ok = Safe(delegate { return Bios.SetChargeThreshold(a, b, cfg.Bool("BatteryResetQuirk")); }, false);
            Log.Write("charge limit {0}-{1}: {2}", a, b, ok ? "ok" : "failed");
            if (ok) cfg.Set("ChargeLimit", a == 0 && b == 100 ? "" : a + "-" + b);
            if (showOsd)
            {
                if (!ok) Show(Glyph.Battery, "BIOS 拒绝了充电限制", true, -1, Red);
                else if (a == 0 && b == 100) Show(Glyph.Charging, "充电限制已取消：充至 100%");
                else Show(Glyph.Charging, "充电至 " + b + "%（从 " + a + "%)", false, -1, Green);
            }
            UpdateStatus();
            NotifyWindow();
        }

        void ToggleTurbo()
        {
            int cur = Safe(delegate { return Bios.GetChargeTurbo(); }, -1);
            if (cur < 0) { Show(Glyph.Charging, "不支持快充", true, -1, Red); return; }
            SetTurbo(cur == 0, true);
        }

        void SetTurbo(bool on, bool showOsd)
        {
            bool ok = Safe(delegate { return Bios.SetChargeTurbo(on); }, false);
            Log.Write("charge turbo {0}: {1}", on ? "on" : "off", ok ? "ok" : "failed");
            if (ok) cfg.Set("ChargeTurbo", on ? "on" : "off");
            if (showOsd)
            {
                if (!ok) Show(Glyph.Charging, "BIOS 拒绝了快充", true, -1, Red);
                else if (on) Show(Glyph.Charging, "快充已开启", false, -1, Green);
                else Show(Glyph.Charging, "快充已关闭", true);
            }
            NotifyWindow();
        }

        void ToggleFnLock()
        {
            int cur = Safe(delegate { return Bios.GetFnLock(); }, -1);
            if (cur < 0) return;
            bool on = cur == 0;
            bool ok = Safe(delegate { return Bios.SetFnLock(on); }, false);
            if (ok) Show(on ? Glyph.Lock : Glyph.Unlock, on ? "Fn-Lock 已开启：F1–F12 无需按 Fn" : "Fn-Lock 已关闭：多媒体键无需按 Fn");
            else Show(Glyph.Lock, "切换 Fn-Lock 失败", true, -1, Red);
            NotifyWindow();
        }

        void SetEyeCare(string mode)
        {
            string norm = EyeCare.Normalize(mode);
            bool ok = EyeCare.Apply(norm);
            if (ok)
            {
                cfg.Set("EyeCareMode", norm);
                Show(Glyph.Monitor, norm == "off" ? "护眼已关闭" : "护眼：" + EyeCare.ModeName(norm), norm == "off");
            }
            else Show(Glyph.Monitor, "更改色温失败", true, -1, Red);
            NotifyWindow();
        }

        void ToggleAutostart()
        {
            bool ok = Autostart.IsInstalled() ? Autostart.Remove() : Autostart.Install(Application.ExecutablePath);
            if (!ok) MessageBox.Show("修改计划任务失败。详情见日志。", "MBHelper", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        void Restart()
        {
            tray.Visible = false;
            hotkeys.Stop();
            Program.ReleaseSingleInstance();
            try { Process.Start(Application.ExecutablePath, "--tray"); } catch (Exception ex) { Log.Write("restart failed: " + ex.Message); }
            ExitThread();
        }

        // ------------------------------------------------------------------ tray icon / status

        void UpdateStatus()
        {
            var m = PowerMode.Get();
            bool ac, charging;
            int pct = Battery.Percent(out ac, out charging);
            string limit = cfg.Get("ChargeLimit");
            string line = PowerMode.Name(m) + (pct >= 0 ? " · " + pct + "%" + (charging ? " ⚡" : ac ? " (外接电源)" : "") : "") +
                          (string.IsNullOrEmpty(limit) ? "" : " · 限制 " + limit.Replace("-", "–") + "%");
            miStatus.Text = line;
            string tip = "MBHelper\n" + line;
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
            SetTrayIcon(m);
        }

        void SetTrayIcon(PerfMode m)
        {
            int size = 16;
            using (var g0 = Graphics.FromHwnd(IntPtr.Zero)) size = Math.Max(16, (int)Math.Round(16 * g0.DpiX / 96f));
            float s = size / 256f;

            // Signature HonorFree broken-ring Fluent 2 tray icons (see fluent-ring-icons skill)
            Color arcA, arcB, innerA, innerB;
            if (m == PerfMode.Performance)
            {
                arcA = Color.FromArgb(255, 179, 107); arcB = Color.FromArgb(232, 83, 73);
                innerA = Color.FromArgb(255, 224, 130); innerB = Color.FromArgb(255, 138, 101);
            }
            else if (m == PerfMode.Eco)
            {
                arcA = Color.FromArgb(107, 242, 222); arcB = Color.FromArgb(0, 178, 148);
                innerA = Color.FromArgb(110, 240, 170); innerB = Color.FromArgb(0, 150, 120);
            }
            else
            {
                arcA = Color.FromArgb(96, 205, 255); arcB = Color.FromArgb(0, 103, 192);
                innerA = Color.FromArgb(0, 183, 195); innerB = Color.FromArgb(96, 205, 255);
            }

            using (var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.Clear(Color.Transparent);

                    // Broken ring (thickened for 16-24 px tray legibility)
                    using (var br = new LinearGradientBrush(new PointF(28 * s, 28 * s), new PointF(228 * s, 228 * s), arcA, arcB))
                    using (var pen = new Pen(br, 26f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                        g.DrawArc(pen, 28 * s, 28 * s, 200 * s, 200 * s, 60, 225);

                    if (m == PerfMode.Performance)
                    {
                        // Bold bolt breaking out
                        var pts = new[] {
                            new PointF(146 * s, 52 * s),
                            new PointF(92 * s, 136 * s),
                            new PointF(128 * s, 136 * s),
                            new PointF(112 * s, 204 * s),
                            new PointF(172 * s, 118 * s),
                            new PointF(134 * s, 118 * s)
                        };
                        using (var br = new LinearGradientBrush(new PointF(100 * s, 52 * s), new PointF(160 * s, 204 * s), innerA, innerB))
                            g.FillPolygon(br, pts);
                    }
                    else if (m == PerfMode.Eco)
                    {
                        // Clean Fluent leaf droplet
                        using (var p = new GraphicsPath())
                        {
                            p.AddBezier(88 * s, 174 * s, 88 * s, 108 * s, 136 * s, 68 * s, 206 * s, 58 * s);
                            p.AddBezier(206 * s, 58 * s, 198 * s, 132 * s, 154 * s, 174 * s, 88 * s, 174 * s);
                            p.CloseFigure();
                            using (var br = new LinearGradientBrush(new PointF(88 * s, 174 * s), new PointF(206 * s, 58 * s), innerB, innerA))
                                g.FillPath(br, p);
                        }
                    }
                    else
                    {
                        // Balanced: mini soaring bird wing matching F3-D app icon
                        using (var p = new GraphicsPath())
                        {
                            p.AddBezier(58 * s, 114 * s, 96 * s, 62 * s, 134 * s, 90 * s, 138 * s, 146 * s);
                            p.AddBezier(138 * s, 146 * s, 106 * s, 126 * s, 80 * s, 126 * s, 58 * s, 114 * s);
                            p.CloseFigure();
                            using (var b = new SolidBrush(Color.FromArgb(0, 120, 212))) g.FillPath(b, p);
                        }
                        using (var p = new GraphicsPath())
                        {
                            p.AddBezier(226 * s, 52 * s, 162 * s, 56 * s, 128 * s, 98 * s, 118 * s, 184 * s);
                            p.AddBezier(118 * s, 184 * s, 154 * s, 140 * s, 188 * s, 118 * s, 226 * s, 52 * s);
                            p.CloseFigure();
                            using (var br = new LinearGradientBrush(new PointF(118 * s, 184 * s), new PointF(226 * s, 52 * s), innerA, innerB))
                                g.FillPath(br, p);
                        }
                    }
                }
                IntPtr h = bmp.GetHicon();
                var icon = Icon.FromHandle(h);
                tray.Icon = icon;
                if (trayIcon != null) { Native.DestroyIcon(trayIcon.Handle); trayIcon.Dispose(); }
                trayIcon = icon;
            }
        }

        protected override void ExitThreadCore()
        {
            try { EyeCare.Restore(); } catch { }
            try { SystemEvents.PowerModeChanged -= OnPowerModeChanged; } catch { }
            try { statusTimer.Stop(); } catch { }
            try { tray.Visible = false; tray.Dispose(); } catch { }
            try { osd.Dispose(); } catch { }
            // Kill any open settings window too so "Exit" closes the whole app cleanly.
            try
            {
                foreach (var p in Process.GetProcessesByName("MBHelper.Settings"))
                    try { p.Kill(); } catch { }
            }
            catch { }
            // Do not block UI thread on ManagementEventWatcher.Stop() (can hang on WMI COM).
            try { System.Threading.ThreadPool.QueueUserWorkItem(delegate { try { hotkeys.Stop(); } catch { } }); } catch { }
            base.ExitThreadCore();
            Environment.Exit(0);
        }
    }
}
