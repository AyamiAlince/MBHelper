using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.Graphics;

namespace MBHelper.Settings
{
    public sealed partial class MainWindow : Window
    {
        Config cfg;
        readonly bool biosOk;
        bool loading;
        readonly DispatcherQueueTimer timer;
        readonly EventWaitHandle stateEvent, activateEvent, keyEvent;
        ToggleSwitch autostartSwitch;

        // In portable builds BaseDirectory points to the temporary extraction directory.
        static readonly string CoreExe = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(Environment.ProcessPath), "..", "MBHelper.exe"));
        TextBlock autostartStatus;
        bool changingAutostart;

        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);

        public MainWindow()
        {
            InitializeComponent();

            ExtendsContentIntoTitleBar = true;
            SetTitleBar(AppTitleBar);
            SetAppIcons();
            AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
            AppWindow.Title = "MBHelper";
            SizeAndCenter(1040, 760);

            cfg = Config.Load();
            Loc.Current = Loc.Normalize(cfg.Get("Language"));
            biosOk = Bios.IsAvailable(out string err);
            if (!biosOk) Log.Write("settings: BIOS unavailable: " + err);

            BuildKeyRows();
            BuildSystemRows();
            BuildToolRows();
            Nav.SelectedItem = NavHome;

            LoadAll();
            RefreshSystem();
            LoadLang();

            timer = DispatcherQueue.CreateTimer();
            timer.Interval = TimeSpan.FromSeconds(3);
            timer.Tick += (s, e) => RefreshLive();
            timer.Start();

            // keeps dynamically written strings in the selected language
            var locTimer = DispatcherQueue.CreateTimer();
            locTimer.Interval = TimeSpan.FromMilliseconds(600);
            locTimer.Tick += (s, e) => { try { ApplyChars(); } catch { } };
            locTimer.Start();
            Closed += (s, e) => locTimer.Stop();

            // the tray core tells us when a hotkey changed the mode; a second launch asks us to come to the front
            stateEvent = Ipc.Create(Ipc.StateChanged);
            activateEvent = Ipc.Create(Ipc.ActivateSettings);
            keyEvent = Ipc.Create(Ipc.KeyPressed);
            Ipc.Listen(new[] { stateEvent, activateEvent, keyEvent }, i => DispatcherQueue.TryEnqueue(() =>
            {
                if (i == 0) { cfg = Config.Load(); LoadAll(); }
                else if (i == 1) { BringToFront(); ApplyPendingPage(); }
                else OnKeyPressed();
            }));

            Closed += (s, e) => timer.Stop();
        }

        // ------------------------------------------------------------------ window helpers

        IntPtr Hwnd => WinRT.Interop.WindowNative.GetWindowHandle(this);

        /// <summary>
        /// Taskbar / Alt+Tab icon and the picture in the custom title bar. Both are embedded resources, so this also works
        /// for the single-file portable build. AppWindow.SetIcon takes a file to get every icon size, so the .ico is
        /// written next to settings.ini.
        /// </summary>
        void SetAppIcons()
        {
            var asm = typeof(MainWindow).Assembly;
            try
            {
                using var ico = asm.GetManifestResourceStream("MBHelper.ico");
                if (ico != null)
                {
                    Directory.CreateDirectory(Config.Dir);
                    string path = Path.Combine(Config.Dir, "MBHelper.ico");
                    if (!File.Exists(path) || new FileInfo(path).Length != ico.Length)
                        using (var f = File.Create(path)) ico.CopyTo(f);
                    AppWindow.SetIcon(path);
                }
            }
            catch (Exception ex) { Log.Write("settings: window icon: " + ex.Message); }
            try
            {
                using var png = asm.GetManifestResourceStream("AppIcon.png");
                if (png != null)
                {
                    var ms = new MemoryStream();
                    png.CopyTo(ms);
                    ms.Position = 0;
                    var bmp = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage();
                    _ = bmp.SetSourceAsync(ms.AsRandomAccessStream());
                    TitleIcon.Source = bmp;
                }
            }
            catch (Exception ex) { Log.Write("settings: title icon: " + ex.Message); }
        }

        void SizeAndCenter(int w, int h)
        {
            double scale = GetDpiForWindow(Hwnd) / 96.0;
            int pw = (int)(w * scale), ph = (int)(h * scale);
            var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
            pw = Math.Min(pw, area.Width); ph = Math.Min(ph, area.Height);
            AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - pw) / 2, area.Y + (area.Height - ph) / 2, pw, ph));
            if (AppWindow.Presenter is OverlappedPresenter op)
            {
                op.PreferredMinimumWidth = Math.Min((int)(920 * scale), area.Width);
                op.PreferredMinimumHeight = Math.Min((int)(640 * scale), area.Height);
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern short GetAsyncKeyState(int vKey);

        static string FormatVirtualKey(Windows.System.VirtualKey key)
        {
            int vk = (int)key;
            if (vk >= 0x41 && vk <= 0x5A) return ((char)vk).ToString();
            if (vk >= 0x30 && vk <= 0x39) return ((char)vk).ToString();
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            switch (vk)
            {
                case 0x0D: return "Enter";
                case 0x09: return "Tab";
                case 0x1B: return "Esc";
                case 0x20: return "Space";
                case 0x08: return "Backspace";
                case 0x2E: return "Delete";
                case 0x2D: return "Insert";
                case 0x24: return "Home";
                case 0x23: return "End";
                case 0x21: return "PgUp";
                case 0x22: return "PgDn";
                case 0x25: return "Left";
                case 0x26: return "Up";
                case 0x27: return "Right";
                case 0x28: return "Down";
                case 0x2C: return "PrintScreen";
                case 0xBD: return "-";
                case 0xBB: return "=";
                case 0xDB: return "[";
                case 0xDD: return "]";
                case 0xDC: return "\\";
                case 0xBA: return ";";
                case 0xDE: return "'";
                case 0xBC: return ",";
                case 0xBE: return ".";
                case 0xBF: return "/";
                case 0xC0: return "`";
                case 0xAD: return "VolumeMute";
                case 0xAE: return "VolumeDown";
                case 0xAF: return "VolumeUp";
                case 0xB0: return "MediaNext";
                case 0xB1: return "MediaPrev";
                case 0xB2: return "MediaStop";
                case 0xB3: return "MediaPlay";
                default: return null;
            }
        }

        static bool IsModifierVk(int vk)
        {
            return vk == 0x10 || vk == 0xA0 || vk == 0xA1 ||
                   vk == 0x11 || vk == 0xA2 || vk == 0xA3 ||
                   vk == 0x12 || vk == 0xA4 || vk == 0xA5 ||
                   vk == 0x5B || vk == 0x5C;
        }

        static string CaptureComboFromEvent(Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
        {
            int vk = (int)e.Key;
            if (IsModifierVk(vk)) return null;
            string name = FormatVirtualKey(e.Key);
            if (name == null) return null;

            var parts = new List<string>();
            if ((GetAsyncKeyState(0x11) & 0x8000) != 0) parts.Add("Ctrl");
            if ((GetAsyncKeyState(0x12) & 0x8000) != 0) parts.Add("Alt");
            if ((GetAsyncKeyState(0x10) & 0x8000) != 0) parts.Add("Shift");
            if ((GetAsyncKeyState(0x5B) & 0x8000) != 0 || (GetAsyncKeyState(0x5C) & 0x8000) != 0) parts.Add("Win");
            parts.Add(name);
            return string.Join("+", parts);
        }

        static Border KeycapPill(string text)
        {
            var res = Application.Current.Resources;
            return new Border
            {
                Background = (Microsoft.UI.Xaml.Media.Brush)res["ControlFillColorSecondaryBrush"],
                BorderBrush = (Microsoft.UI.Xaml.Media.Brush)res["ControlStrokeColorDefaultBrush"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 3, 8, 3),
                Child = new TextBlock { Text = text, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }
            };
        }

        async void CaptureHotkeyDialog(string title, Action<string> onCaptured)
        {
            string captured = null;
            var display = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center, MinHeight = 36 };
            void ShowHint(string msg)
            {
                display.Children.Clear();
                display.Children.Add(new TextBlock { Text = msg, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center });
            }
            void ShowCombo(string combo)
            {
                display.Children.Clear();
                var parts = combo.Split('+');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (i > 0) display.Children.Add(new TextBlock { Text = "+", Opacity = 0.5, VerticalAlignment = VerticalAlignment.Center });
                    display.Children.Add(KeycapPill(parts[i]));
                }
            }
            ShowHint("请按下组合键…");

            var body = new StackPanel { Spacing = 12, MinWidth = 340 };
            body.Children.Add(new Border
            {
                Background = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["CardBackgroundFillColorDefaultBrush"],
                BorderBrush = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["AccentFillColorDefaultBrush"],
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 16, 14, 16),
                Child = display
            });
            body.Children.Add(new TextBlock
            {
                Text = "支持 Ctrl、Alt、Shift、Win + 字母、数字、F1–F24、方向键、Space、Enter 等",
                FontSize = 12, Opacity = 0.65, TextWrapping = TextWrapping.Wrap
            });

            var dlg = new ContentDialog
            {
                XamlRoot = Content.XamlRoot,
                Title = title,
                Content = body,
                PrimaryButtonText = "保存",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Primary,
                IsPrimaryButtonEnabled = false
            };

            dlg.PreviewKeyDown += (s, e) =>
            {
                if ((int)e.Key == 0x1B && (GetAsyncKeyState(0x11) & 0x8000) == 0 && (GetAsyncKeyState(0x12) & 0x8000) == 0 && (GetAsyncKeyState(0x10) & 0x8000) == 0)
                    return; // bare Esc cancels dialog
                string combo = CaptureComboFromEvent(e);
                if (combo == null) { e.Handled = true; return; }
                captured = combo;
                ShowCombo(combo);
                dlg.IsPrimaryButtonEnabled = true;
                e.Handled = true;
            };

            if (await dlg.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrEmpty(captured))
                onCaptured(captured);
        }

        void BringToFront()
        {
            if (AppWindow.Presenter is OverlappedPresenter p && p.State == OverlappedPresenterState.Minimized) p.Restore();
            AppWindow.Show();
            Activate();
            SetForegroundWindow(Hwnd);
        }

        void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
        {
            string tag = (args.SelectedItem as NavigationViewItem)?.Tag as string ?? "home";
            PageHome.Visibility = tag == "home" ? Visibility.Visible : Visibility.Collapsed;
            PageKeys.Visibility = tag == "keys" ? Visibility.Visible : Visibility.Collapsed;
            PageNfc.Visibility = tag == "nfc" ? Visibility.Visible : Visibility.Collapsed;
            PageOsd.Visibility = tag == "osd" ? Visibility.Visible : Visibility.Collapsed;
            PageSystem.Visibility = tag == "system" ? Visibility.Visible : Visibility.Collapsed;
            PageTools.Visibility = tag == "tools" ? Visibility.Visible : Visibility.Collapsed;
            PageCleanup.Visibility = tag == "cleanup" ? Visibility.Visible : Visibility.Collapsed;
            PageStartup.Visibility = tag == "startup" ? Visibility.Visible : Visibility.Collapsed;
            PageApps.Visibility = tag == "apps" ? Visibility.Visible : Visibility.Collapsed;
            PageSysInfo.Visibility = tag == "sysinfo" ? Visibility.Visible : Visibility.Collapsed;
            PageDevice.Visibility = tag == "device" ? Visibility.Visible : Visibility.Collapsed;
            PageHw.Visibility = tag == "hw" ? Visibility.Visible : Visibility.Collapsed;
            PageAudio.Visibility = tag == "audio" ? Visibility.Visible : Visibility.Collapsed;
            PageHonor.Visibility = tag == "honor" ? Visibility.Visible : Visibility.Collapsed;
            if (tag == "system") RefreshSystem();
            else if (tag == "tools") RefreshTools();
            else if (tag == "cleanup") RefreshCleanup();
            else if (tag == "startup") RefreshStartup();
            else if (tag == "apps") RefreshApps();
            else if (tag == "sysinfo") RefreshSysInfo();
            else if (tag == "device") RefreshDevice();
            else if (tag == "hw") RefreshHw();
            else if (tag == "audio") RefreshAudio();
            else if (tag == "honor") RefreshHonor();
            if (tag != "home" && tag != "keys" && tag != "nfc" && tag != "osd" && tag != "system")
                Log.Write("settings: nav " + tag);
        }

        static Border Row(string glyph, string title, string desc, FrameworkElement control)
        {
            var grid = new Grid { ColumnSpacing = 16 };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var icon = new FontIcon { Glyph = glyph, Style = (Style)Application.Current.Resources["RowIconStyle"] };
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = title });
            if (!string.IsNullOrEmpty(desc)) text.Children.Add(new TextBlock { Text = desc, Style = (Style)Application.Current.Resources["RowDescStyle"] });
            Grid.SetColumn(text, 1);
            grid.Children.Add(icon);
            grid.Children.Add(text);
            if (control != null)
            {
                control.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(control, 2);
                grid.Children.Add(control);
            }
            return new Border { Style = (Style)Application.Current.Resources["CardStyle"], Child = grid };
        }

        ToggleSwitch ConfigSwitch(string key)
        {
            var t = new ToggleSwitch { Tag = key, OnContent = "开", OffContent = "关", MinWidth = 0 };
            t.Toggled += ConfigToggle_Toggled;
            return t;
        }

        // ------------------------------------------------------------------ pages built in code

        // ---- Keys page: built from the keys this laptop has actually sent (SeenKeys) ----

        string builtSeen;
        readonly System.Collections.Generic.Dictionary<string, Border> keyRowById = new();

        void BuildKeyRows()
        {
            builtSeen = cfg.Get("SeenKeys");
            KeyRows.Children.Clear();
            keyRowById.Clear();
            var ids = KeyInfo.Sort(KeyInfo.ParseSeen(builtSeen));
            foreach (var id in ids)
            {
                var def = KeyInfo.ById(id);
                if (def == null) continue;
                var row = def.Rebindable ? ActionRow(def) : IndicatorRow(def);
                keyRowById[def.Id] = row;
                KeyRows.Children.Add(row);
            }
            KeysEmpty.Visibility = KeyRows.Children.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            CommonKeyRows.Children.Clear();
            if (ids.Contains("284") || ids.Contains("285") || ids.Contains("286"))
            {
                var step = new NumberBox { Minimum = 1, Maximum = 10, SmallChange = 1, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline, Width = 130, Tag = "VolumeStep" };
                step.ValueChanged += (s, e) =>
                {
                    if (loading || double.IsNaN(e.NewValue)) return;
                    SetCfg("VolumeStep", ((int)e.NewValue).ToString());
                };
                CommonKeyRows.Children.Add(Row("", "音量步进，%", "每次按键的音量调整幅度", step));
            }
            CommonKeyRows.Children.Add(Row("", "Fn+P 切换 Windows 电源模式", "随笔记本模式一起切换 Windows「电源模式」", ConfigSwitch("SyncPowerModeWithFnP")));
            CommonKeysHeader.Visibility = Visibility.Visible;
        }

        /// <summary>Keys the laptop handles itself: only "show a notification" on/off.</summary>
        Border IndicatorRow(KeyDef def)
        {
            var t = new ToggleSwitch { OnContent = "通知", OffContent = "不通知", MinWidth = 0, IsOn = cfg.KeyAction(def.Id) != "none" };
            t.Toggled += (s, e) => { if (!loading) SetCfg("Key." + def.Id, t.IsOn ? "" : "none"); };
            return Row(def.Glyph, def.Name, def.DefaultText, t);
        }

        /// <summary>Keys whose whole function is MBHelper's reaction: pick any action.</summary>
        Border ActionRow(KeyDef def)
        {
            string current = cfg.KeyAction(def.Id);
            bool isRun = current.StartsWith("run:", StringComparison.OrdinalIgnoreCase);
            bool isKey = current.StartsWith("key:", StringComparison.OrdinalIgnoreCase);
            bool isMacro = current.StartsWith("macro:", StringComparison.OrdinalIgnoreCase);

            var combo = new ComboBox { MinWidth = 260 };
            foreach (var a in KeyInfo.Actions)
            {
                var item = new ComboBoxItem { Tag = a[0], Content = a[0] == "default" ? "默认" : a[1] };
                combo.Items.Add(item);
                if (a[0] == current || (isRun && a[0] == "run") || (isKey && a[0] == "key") || (isMacro && a[0] == "macro")) combo.SelectedItem = item;
            }
            if (combo.SelectedItem == null) combo.SelectedIndex = 0;

            var desc = new TextBlock { Style = (Style)Application.Current.Resources["RowDescStyle"] };
            void UpdateDesc()
            {
                string a = cfg.KeyAction(def.Id);
                desc.Text = a == "default" ? def.DefaultText
                          : a == "none" ? "不执行任何操作"
                          : a.StartsWith("run:", StringComparison.OrdinalIgnoreCase) ? "启动 " + a.Substring(4).Replace("|", " ")
                          : a.StartsWith("key:", StringComparison.OrdinalIgnoreCase) ? "按键：" + a.Substring(4)
                          : a.StartsWith("macro:", StringComparison.OrdinalIgnoreCase) ? "宏：" + a.Substring(6)
                          : Array.Find(KeyInfo.Actions, x => x[0] == a)?[1] ?? a;
            }
            UpdateDesc();

            // hotkey editor, shown for "key" (interactive capture + keycaps + quick presets)
            string currentCombo = isKey ? current.Substring(4) : "";
            var keyPills = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
            void RenderKeyPills(string combo)
            {
                keyPills.Children.Clear();
                if (string.IsNullOrEmpty(combo))
                {
                    keyPills.Children.Add(new TextBlock { Text = "未分配", Opacity = 0.55, VerticalAlignment = VerticalAlignment.Center });
                    return;
                }
                var parts = combo.Split('+');
                for (int i = 0; i < parts.Length; i++)
                {
                    if (i > 0) keyPills.Children.Add(new TextBlock { Text = "+", Opacity = 0.5, VerticalAlignment = VerticalAlignment.Center });
                    keyPills.Children.Add(KeycapPill(parts[i]));
                }
            }
            RenderKeyPills(currentCombo);

            var recBtn = new Button { Content = "录制按键…", Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
            recBtn.Click += (s, e) => CaptureHotkeyDialog("录制热键", combo =>
            {
                currentCombo = combo;
                RenderKeyPills(combo);
                SetCfg("Key." + def.Id, "key:" + combo);
                UpdateDesc();
            });

            var keyTop = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
            keyTop.Children.Add(recBtn);
            keyTop.Children.Add(keyPills);

            var presetRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            presetRow.Children.Add(new TextBlock { Text = "快速：", FontSize = 12, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 2, 0) });
            foreach (var preset in new[] { "Ctrl+Shift+Esc", "Win+V", "Win+D", "Alt+Tab", "Ctrl+W" })
            {
                string p = preset;
                var pb = new Button { Content = p, Padding = new Thickness(8, 3, 8, 3), FontSize = 12 };
                pb.Click += (s, e) =>
                {
                    currentCombo = p;
                    RenderKeyPills(p);
                    SetCfg("Key." + def.Id, "key:" + p);
                    UpdateDesc();
                };
                presetRow.Children.Add(pb);
            }

            var keyPanel = new StackPanel { Spacing = 8, Margin = new Thickness(38, 4, 0, 2), Visibility = isKey ? Visibility.Visible : Visibility.Collapsed };
            keyPanel.Children.Add(keyTop);
            keyPanel.Children.Add(presetRow);

            // visual macro builder, shown for "macro"
            var macroSteps = new List<string>();
            if (isMacro)
            {
                foreach (var st in current.Substring(6).Split(';'))
                {
                    string t = st.Trim();
                    if (t.Length > 0) macroSteps.Add(t);
                }
            }
            var stepChips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var stepScroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = stepChips };

            void SaveMacro()
            {
                SetCfg("Key." + def.Id, macroSteps.Count > 0 ? "macro:" + string.Join(";", macroSteps) : "none");
                UpdateDesc();
            }
            void RenderMacroSteps()
            {
                stepChips.Children.Clear();
                if (macroSteps.Count == 0)
                {
                    stepChips.Children.Add(new TextBlock { Text = "尚无步骤 — 请添加按键、暂停或文本", Opacity = 0.55, VerticalAlignment = VerticalAlignment.Center });
                    return;
                }
                for (int i = 0; i < macroSteps.Count; i++)
                {
                    int idx = i;
                    string sLabel = macroSteps[i];
                    if (sLabel.StartsWith("wait:", StringComparison.OrdinalIgnoreCase)) sLabel = "⏱ " + sLabel.Substring(5) + " ms";
                    else if (sLabel.StartsWith("delay:", StringComparison.OrdinalIgnoreCase)) sLabel = "⏱ " + sLabel.Substring(6) + " ms";
                    else if (sLabel.StartsWith("type:", StringComparison.OrdinalIgnoreCase)) sLabel = "\"" + sLabel.Substring(5) + "\"";

                    var rm = new Button { Content = sLabel + "  ×", Padding = new Thickness(8, 3, 8, 3), FontSize = 12 };
                    rm.Click += (s, e) => { macroSteps.RemoveAt(idx); RenderMacroSteps(); SaveMacro(); };
                    stepChips.Children.Add(rm);
                }
            }
            RenderMacroSteps();

            var addKeyBtn = new Button { Content = "+ 按键", Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
            addKeyBtn.Click += (s, e) => CaptureHotkeyDialog("向宏添加按键", combo =>
            {
                macroSteps.Add(combo);
                RenderMacroSteps();
                SaveMacro();
            });
            var addWaitBtn = new Button { Content = "+ 暂停 150 ms" };
            addWaitBtn.Click += (s, e) => { macroSteps.Add("wait:150"); RenderMacroSteps(); SaveMacro(); };
            var txtIn = new TextBox { PlaceholderText = "文本…", Width = 140 };
            var addTxtBtn = new Button { Content = "+ 文本" };
            addTxtBtn.Click += (s, e) =>
            {
                if (txtIn.Text.Length == 0) return;
                macroSteps.Add("type:" + txtIn.Text);
                txtIn.Text = "";
                RenderMacroSteps();
                SaveMacro();
            };
            var clearMacroBtn = new Button { Content = "清除" };
            clearMacroBtn.Click += (s, e) => { macroSteps.Clear(); RenderMacroSteps(); SaveMacro(); };

            var macroBtns = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            macroBtns.Children.Add(addKeyBtn);
            macroBtns.Children.Add(addWaitBtn);
            macroBtns.Children.Add(txtIn);
            macroBtns.Children.Add(addTxtBtn);
            macroBtns.Children.Add(clearMacroBtn);

            var macroPanel = new StackPanel { Spacing = 8, Margin = new Thickness(38, 4, 0, 2), Visibility = isMacro ? Visibility.Visible : Visibility.Collapsed };
            macroPanel.Children.Add(stepScroll);
            macroPanel.Children.Add(macroBtns);

            // program / link editor, shown for "run" (responsive 2-row Grid so it never clips at min window width)
            string spec = isRun ? current.Substring(4) : "";
            int bar = spec.IndexOf('|');
            var target = new TextBox { PlaceholderText = "程序、文件或链接", HorizontalAlignment = HorizontalAlignment.Stretch, Text = bar >= 0 ? spec.Substring(0, bar) : spec };
            var args = new TextBox { PlaceholderText = "参数（可选）", HorizontalAlignment = HorizontalAlignment.Stretch, Text = bar >= 0 ? spec.Substring(bar + 1) : "" };
            var browse = new Button { Content = "浏览…", MinWidth = 92 };
            var save = new Button { Content = "保存", Style = (Style)Application.Current.Resources["AccentButtonStyle"], MinWidth = 108 };

            var runRow1 = new Grid { ColumnSpacing = 8 };
            runRow1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            runRow1.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(target, 0); Grid.SetColumn(browse, 1);
            runRow1.Children.Add(target); runRow1.Children.Add(browse);

            var runRow2 = new Grid { ColumnSpacing = 8 };
            runRow2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            runRow2.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(args, 0); Grid.SetColumn(save, 1);
            runRow2.Children.Add(args); runRow2.Children.Add(save);

            var runPanel = new StackPanel { Spacing = 8, Margin = new Thickness(38, 4, 0, 2), Visibility = isRun ? Visibility.Visible : Visibility.Collapsed };
            runPanel.Children.Add(runRow1);
            runPanel.Children.Add(runRow2);

            browse.Click += (s, e) =>
            {
                string file = PickFile();
                if (file != null) target.Text = file;
            };
            save.Click += (s, e) =>
            {
                if (target.Text.Trim().Length == 0) return;
                SetCfg("Key." + def.Id, "run:" + target.Text.Trim() + (args.Text.Trim().Length > 0 ? "|" + args.Text.Trim() : ""));
                UpdateDesc();
            };
            combo.SelectionChanged += (s, e) =>
            {
                if (loading || combo.SelectedItem is not ComboBoxItem it) return;
                string a = (string)it.Tag;
                runPanel.Visibility = a == "run" ? Visibility.Visible : Visibility.Collapsed;
                keyPanel.Visibility = a == "key" ? Visibility.Visible : Visibility.Collapsed;
                macroPanel.Visibility = a == "macro" ? Visibility.Visible : Visibility.Collapsed;
                if (a == "run" || a == "key" || a == "macro") return; // saved with the button
                SetCfg("Key." + def.Id, a == "default" ? "" : a);
                UpdateDesc();
            };

            var border = Row(def.Glyph, def.Name, null, combo);
            var grid = (Grid)border.Child;
            ((StackPanel)grid.Children[1]).Children.Add(desc);
            var outer = new StackPanel { Spacing = 6 };
            border.Child = null;
            outer.Children.Add(grid);
            outer.Children.Add(runPanel);
            outer.Children.Add(keyPanel);
            outer.Children.Add(macroPanel);
            border.Child = outer;
            return border;
        }

        void HighlightKey(string id)
        {
            if (id == null || !keyRowById.TryGetValue(id, out Border row)) return;
            var res = Application.Current.Resources;
            row.BorderBrush = (Microsoft.UI.Xaml.Media.Brush)res["AccentFillColorDefaultBrush"];
            row.Background = (Microsoft.UI.Xaml.Media.Brush)res["SubtleFillColorSecondaryBrush"];
            var t = DispatcherQueue.CreateTimer();
            t.Interval = TimeSpan.FromMilliseconds(1200);
            t.IsRepeating = false;
            t.Tick += (s, e) =>
            {
                row.BorderBrush = (Microsoft.UI.Xaml.Media.Brush)res["CardStrokeColorDefaultBrush"];
                row.Background = (Microsoft.UI.Xaml.Media.Brush)res["CardBackgroundFillColorDefaultBrush"];
            };
            t.Start();
        }

        void OnKeyPressed()
        {
            cfg = Config.Load();
            if (cfg.Get("SeenKeys") != builtSeen)
            {
                loading = true;
                try { BuildKeyRows(); LoadCommonValues(); } finally { loading = false; }
            }
            LoadFnP();
            HighlightKey(KeyInfo.ReadLastKey(TimeSpan.FromSeconds(3)));
        }

        // ---- Win32 file dialog (WinRT pickers do not work in an elevated app) ----

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OPENFILENAME
        {
            public int lStructSize; public IntPtr hwndOwner; public IntPtr hInstance; public string lpstrFilter;
            public IntPtr lpstrCustomFilter; public int nMaxCustFilter; public int nFilterIndex; public IntPtr lpstrFile;
            public int nMaxFile; public IntPtr lpstrFileTitle; public int nMaxFileTitle; public string lpstrInitialDir;
            public string lpstrTitle; public int Flags; public short nFileOffset; public short nFileExtension;
            public string lpstrDefExt; public IntPtr lCustData; public IntPtr lpfnHook; public string lpTemplateName;
            public IntPtr pvReserved; public int dwReserved; public int FlagsEx;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetOpenFileNameW")]
        static extern bool GetOpenFileName(ref OPENFILENAME ofn);

        string PickFile()
        {
            const int OFN_NOCHANGEDIR = 0x8, OFN_FILEMUSTEXIST = 0x1000, OFN_EXPLORER = 0x80000, OFN_NODEREFERENCELINKS = 0x100000;
            const int max = 1024;
            IntPtr buf = Marshal.AllocHGlobal(max * 2);
            try
            {
                Marshal.Copy(new byte[max * 2], 0, buf, max * 2);
                var ofn = new OPENFILENAME
                {
                    lStructSize = Marshal.SizeOf<OPENFILENAME>(),
                    hwndOwner = Hwnd,
                    lpstrFilter = "程序和快捷方式\0*.exe;*.lnk;*.bat;*.cmd;*.ps1\0所有文件\0*.*\0\0",
                    lpstrFile = buf,
                    nMaxFile = max,
                    lpstrTitle = "按键执行什么",
                    lpstrInitialDir = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu) + @"\Programs",
                    Flags = OFN_NOCHANGEDIR | OFN_FILEMUSTEXIST | OFN_EXPLORER | OFN_NODEREFERENCELINKS,
                };
                return GetOpenFileName(ref ofn) ? Marshal.PtrToStringUni(buf) : null;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }

        void BuildSystemRows()
        {
            autostartSwitch = new ToggleSwitch { OnContent = "开", OffContent = "关", MinWidth = 0 };
            autostartSwitch.Toggled += Autostart_Toggled;
            SystemRows.Children.Add(Row("", "登录 Windows 时启动", "以管理员权限运行的计划任务，不弹 UAC", autostartSwitch));
            autostartStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16, 8, 16, 8) };
            SystemRows.Children.Add(autostartStatus);
            var repair = new Button { Content = "恢复开机启动", Margin = new Thickness(16, 0, 16, 8) };
            repair.Click += async (s, e) => { await ChangeAutostart(true); };
            SystemRows.Children.Add(repair);
            SystemRows.Children.Add(Row("", "恢复充电设置", "启动 MBHelper 时重新把充电限制和快充写入 BIOS", ConfigSwitch("ReapplyChargeLimitOnStart")));
            SystemRows.Children.Add(Row("", "取消限制前重置阈值", "某些型号首次取消限制失败时需要", ConfigSwitch("BatteryResetQuirk")));
        }

        // ------------------------------------------------------------------ state

        void LoadAll()
        {
            loading = true;
            try
            {
                BiosBar.IsOpen = !biosOk;
                RefreshLive();
                LoadCharge();
                LoadTurbo();
                LoadLid();
                LoadFnP();

                int fn = biosOk ? Safe(() => Bios.GetFnLock(), -1) : -1;
                FnLockSwitch.IsEnabled = fn >= 0;
                FnLockSwitch.IsOn = fn == 1;

                LoadKbdBl();
                LoadOsRecovery();
                LoadEyeCare();

                LoadCommonValues();
                UnknownKeysSwitch.IsOn = cfg.Bool("ShowUnknownKeys");

                string pos = cfg.Get("OsdPosition").ToLowerInvariant();
                foreach (ComboBoxItem it in OsdPositionCombo.Items)
                    if ((string)it.Tag == pos || (pos == "" && (string)it.Tag == "bottom")) OsdPositionCombo.SelectedItem = it;
                OsdSecondsSlider.Value = cfg.Num("OsdSeconds", 1.6);
                OsdSecondsText.Text = OsdSecondsSlider.Value.ToString("0.0") + " 秒";

                string pending = cfg.Get("PendingPage");
                if (!string.IsNullOrEmpty(pending)) ApplyPendingPage();
            }
            finally { loading = false; }
        }

        /// <summary>Rows bound to a settings.ini key through their control's Tag.</summary>
        void LoadCommonValues()
        {
            foreach (var panel in new[] { CommonKeyRows, SystemRows })
                foreach (var child in panel.Children)
                    if (child is Border b && b.Child is Grid g)
                        foreach (var c in g.Children)
                        {
                            if (c is ToggleSwitch t && t.Tag is string key) t.IsOn = cfg.Bool(key);
                            if (c is NumberBox n && n.Tag is string nk) n.Value = cfg.Num(nk, 2);
                        }
        }

        void LoadCharge()
        {
            ChargeCombo.IsEnabled = biosOk;
            if (!biosOk) { LimitText.Text = "充电限制：不可用"; return; }
            int a = -1, b = -1;
            bool ok = Safe(() => Bios.GetChargeThreshold(out a, out b), false);
            if (!ok) { LimitText.Text = "充电限制：读取失败"; return; }
            bool off = b == 0 || b == 100;
            string key = off ? "0-100" : a + "-" + b;
            ComboBoxItem match = null;
            foreach (ComboBoxItem it in ChargeCombo.Items)
                if ((string)it.Tag == key) match = it;
            bool prev = loading;
            loading = true;
            if (match != null)
            {
                ChargeCombo.SelectedItem = match;
                CustomChargeCard.Visibility = Visibility.Collapsed;
            }
            else
            {
                ChargeCombo.SelectedIndex = ChargeCombo.Items.Count - 1;
                CustomChargeCard.Visibility = Visibility.Visible;
                CustomStart.Value = a;
                CustomEnd.Value = b;
            }
            loading = prev;
            LimitText.Text = off ? "充电限制：无，充至 100%" : $"充电限制：充至 {b}%，低于 {a}% 开始补电";
        }

        void LoadTurbo()
        {
            int turbo = biosOk ? Safe(() => Bios.GetChargeTurbo(), -1) : -1;
            bool prev = loading;
            loading = true;
            TurboSwitch.IsEnabled = turbo >= 0;
            TurboSwitch.IsOn = turbo == 1;
            loading = prev;
            TurboText.Text = turbo >= 0
                ? "使用原装 HONOR 适配器充电更快。与 PC Manager 相同的 BIOS 命令。"
                : "不可用：BIOS 未响应快充命令";
        }

        /// <summary>The firmware's own performance mode (what Fn+P switches), read from the BIOS.</summary>
        void LoadFnP()
        {
            int mode = biosOk ? Safe(() => Bios.GetLaptopMode(), -1) : -1;
            if (mode < 0)
            {
                FnPCombo.Visibility = Visibility.Collapsed;
                FnPBadge.Visibility = Visibility.Visible;
                LoadFnPFromEvents();
                return;
            }
            FnPCombo.Visibility = Visibility.Visible;
            FnPBadge.Visibility = Visibility.Collapsed;
            int level = Safe(() => Bios.GetPerfSupportLevel(), -1);
            FnPHunterItem.Visibility = Visibility.Visible; // Hunter 始终列出

            bool prev = loading;
            loading = true;
            ComboBoxItem match = null;
            foreach (ComboBoxItem it in FnPCombo.Items)
                if ((string)it.Tag == mode.ToString()) match = it;
            FnPCombo.SelectedItem = match;
            FnPCombo.PlaceholderText = match == null ? Bios.LaptopModeName(mode) : "";
            loading = prev;

            string sync = cfg.Bool("SyncPowerModeWithFnP") ? " Windows 电源模式随之一起切换。" : "";
            FnPDesc.Text = "也可用 Fn+P 切换。性能模式仅支持外接电源。" + sync;
        }

        /// <summary>
        /// Fallback when the BIOS does not answer PERF_MODE_GET: what the last Fn+P event reported
        /// (the tray core stores it in settings.ini).
        /// </summary>
        void LoadFnPFromEvents()
        {
            string state = cfg.Get("FnPMode").ToLowerInvariant();
            bool known = DateTime.TryParse(cfg.Get("FnPTime"), System.Globalization.CultureInfo.InvariantCulture,
                                           System.Globalization.DateTimeStyles.RoundtripKind, out DateTime when);
            var res = Application.Current.Resources;
            bool on = state == "on" || state == "hunter";

            if (!known || state == "")
            {
                FnPText.Text = "未知";
                FnPGlyph.Glyph = "";
                FnPBadge.Background = (Microsoft.UI.Xaml.Media.Brush)res["SubtleFillColorSecondaryBrush"];
                FnPText.Foreground = FnPGlyph.Foreground = (Microsoft.UI.Xaml.Media.Brush)res["TextFillColorSecondaryBrush"];
                FnPDesc.Text = "BIOS 未响应模式查询。按 Fn+P 后，这里会显示最近状态。";
                return;
            }

            FnPText.Text = state == "hunter" ? "Hunter" : on ? "性能" : "普通";
            FnPGlyph.Glyph = on ? "" : "";
            FnPBadge.Background = (Microsoft.UI.Xaml.Media.Brush)res[on ? "AccentFillColorDefaultBrush" : "SubtleFillColorSecondaryBrush"];
            FnPText.Foreground = FnPGlyph.Foreground = (Microsoft.UI.Xaml.Media.Brush)res[on ? "TextOnAccentFillColorPrimaryBrush" : "TextFillColorPrimaryBrush"];

            string at = when.Date == DateTime.Today ? "今天 " + when.ToString("HH:mm")
                      : when.Date == DateTime.Today.AddDays(-1) ? "昨天 " + when.ToString("HH:mm")
                      : when.ToString("M月d日 HH:mm", new System.Globalization.CultureInfo("zh-CN"));
            DateTime bootTime = DateTime.Now - TimeSpan.FromMilliseconds(Environment.TickCount64);
            string sync = cfg.Bool("SyncPowerModeWithFnP") ? " Windows 电源模式随之一起切换。" : "";
            FnPDesc.Text = when < bootTime
                ? "已由 Fn+P 切换 " + at + "，重启前有效：重启后笔记本可能恢复普通模式。"
                : "由 Fn+P 切换，上次按下时间：" + at + "." + sync;
        }

        void RefreshLive()
        {
            int pct = Battery.Percent(out bool ac, out bool charging);
            BatteryPercent.Text = pct >= 0 ? pct + "%" : "—";
            BatteryBar.Value = Math.Max(0, pct);
            double watts = Battery.PowerWatts();
            string power = double.IsNaN(watts) || Math.Abs(watts) < 0.05 ? "" : " · " + Math.Abs(watts).ToString("0.0") + " W";
            BatteryState.Text = (charging ? "充电中" : ac ? "已接通电源" : "使用电池") + power;
            int level = Math.Max(0, Math.Min(10, (int)Math.Round(Math.Max(0, pct) / 10.0)));
            BatteryGlyph.Glyph = ((char)((charging ? 0xEBAB : 0xEBA0) + level)).ToString();

            var m = PowerMode.Get();
            ModeEco.IsChecked = m == PerfMode.Eco;
            ModeBalanced.IsChecked = m == PerfMode.Balanced;
            ModePerformance.IsChecked = m == PerfMode.Performance;
            bool plan = PowerMode.IsBalancedPlanActive();
            PlanBar.IsOpen = !plan;
            ModeEco.IsEnabled = ModeBalanced.IsEnabled = ModePerformance.IsEnabled = plan;
            RefreshSensors();
        }

        bool sensorsBusy;

        /// <summary>Temperatures and fans from the BIOS, read off the UI thread (each WMI call takes a few ms).</summary>
        void RefreshSensors()
        {
            if (!biosOk || sensorsBusy) return;
            sensorsBusy = true;
            System.Threading.Tasks.Task.Run(() =>
            {
                int cpu = Safe(() => Bios.GetTemperature(Bios.SENSOR_CPU), int.MinValue);
                int gpu = Safe(() => Bios.GetTemperature(Bios.SENSOR_GPU), int.MinValue);
                int bat = Safe(() => Bios.GetTemperature(Bios.SENSOR_BATTERY), int.MinValue);
                int fan1 = Safe(() => Bios.GetFanRpm(0), -1);
                int fan2 = Safe(() => Bios.GetFanRpm(1), -1);
                DispatcherQueue.TryEnqueue(() =>
                {
                    sensorsBusy = false;
                    bool any = false;
                    any |= ShowSensor(SensorCpu, SensorCpuValue, Celsius(cpu));
                    any |= ShowSensor(SensorGpu, SensorGpuValue, Celsius(gpu));
                    any |= ShowSensor(SensorBattery, SensorBatteryValue, Celsius(bat));
                    any |= ShowSensor(SensorFan1, SensorFan1Value, fan1 < 0 ? null : fan1 == 0 ? "静止" : fan1 + " rpm");
                    any |= ShowSensor(SensorFan2, SensorFan2Value, fan2 < 0 ? null : fan2 == 0 ? "静止" : fan2 + " rpm");
                    SensorFan1Label.Text = fan2 < 0 ? "风扇" : "风扇 1";
                    SensorsCard.Visibility = SensorsHeader.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
                });
            });
        }

        // the same sanity limit PC Manager uses (PerfMode_GetCpuTemperature drops readings of 121 °C and more)
        static string Celsius(int t) => t == int.MinValue || t <= 0 || t > 120 ? null : t + " °C";

        static bool ShowSensor(FrameworkElement panel, TextBlock value, string text)
        {
            panel.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
            if (text != null) value.Text = text;
            return text != null;
        }

        void LoadLid()
        {
            int lid = biosOk ? Safe(() => Bios.GetLidPowerOn(), -1) : -1;
            bool prev = loading;
            loading = true;
            LidSwitch.IsEnabled = lid >= 0;
            LidSwitch.IsOn = lid == 1;
            loading = prev;
            LidText.Text = lid >= 0
                ? "关机的笔记本在开盖时会自动开机。该设置保存在 BIOS 中。"
                : "不可用：BIOS 未响应此命令";
        }

        void LoadKbdBl()
        {
            int mode = biosOk ? Safe(() => Bios.GetKeyboardBacklightMode(), -1) : -1;
            KbdBlCard.Visibility = mode >= 0 ? Visibility.Visible : Visibility.Collapsed;
            if (mode < 0) return;
            bool prev = loading;
            loading = true;
            ComboBoxItem match = null;
            foreach (ComboBoxItem it in KbdBlCombo.Items)
                if ((string)it.Tag == mode.ToString()) match = it;
            KbdBlCombo.SelectedItem = match;
            KbdBlCombo.PlaceholderText = match == null ? "模式 " + mode : "";
            loading = prev;
            LoadKbdBlTimeout();
        }

        void LoadKbdBlTimeout()
        {
            int sec = biosOk ? Safe(() => Bios.GetKeyboardBacklightTimeout(), -1) : -1;
            KbdBlTimeoutRow.Visibility = sec >= 0 ? Visibility.Visible : Visibility.Collapsed;
            if (sec < 0) return;
            bool prev = loading;
            loading = true;
            ComboBoxItem match = null;
            foreach (ComboBoxItem it in KbdTimeoutCombo.Items)
                if ((string)it.Tag == sec.ToString()) match = it;
            KbdTimeoutCombo.SelectedItem = match;
            KbdTimeoutCombo.PlaceholderText = match == null ? sec + " 秒" : "";
            loading = prev;
        }

        void KbdTimeoutCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || KbdTimeoutCombo.SelectedItem is not ComboBoxItem it) return;
            int sec = int.Parse((string)it.Tag);
            bool ok = Safe(() => Bios.SetKeyboardBacklightTimeout(sec), false);
            Log.Write("settings: kbd backlight timeout {0}: {1}", sec, ok ? "ok" : "failed");
            if (!ok) KbdBlTimeoutText.Text = "背光超时：读取失败";
            else KbdBlTimeoutText.Text = "";
            LoadKbdBlTimeout();
        }

        void LoadOsRecovery()
        {
            int rec = biosOk ? Safe(() => Bios.GetOsAutoRecovery(), -1) : -1;
            OsRecoveryCard.Visibility = rec >= 0 ? Visibility.Visible : Visibility.Collapsed;
            if (rec < 0) return;
            bool prev = loading;
            loading = true;
            OsRecoverySwitch.IsOn = rec == 1;
            loading = prev;
        }

        void LoadEyeCare()
        {
            string mode = EyeCare.Normalize(cfg.Get("EyeCareMode"));
            bool prev = loading;
            loading = true;
            foreach (ComboBoxItem it in EyeCareCombo.Items)
                if ((string)it.Tag == mode) EyeCareCombo.SelectedItem = it;
            loading = prev;
        }

        void RefreshSystem()
        {
            bool prev = loading;
            loading = true;
            autostartSwitch.IsOn = Autostart.IsInstalled();
            autostartStatus.Text = Autostart.Status(CoreExe);
            loading = prev;

            bool coreRunning = Mutex.TryOpenExisting(@"Local\MBHelper.SingleInstance", out Mutex m);
            m?.Dispose();
            CoreBar.IsOpen = !coreRunning;

            string[] honor = { "OSD_Daemon", "MBAMessageCenter", "PCManager", "PCManagerTray", "HnPerfPowerNexus", "PCManagerMainService", "qaxdefender" };
            var running = new System.Collections.Generic.List<string>();
            foreach (var n in honor) if (Process.GetProcessesByName(n).Length > 0) running.Add(n + ".exe");
            PcManagerBar.IsOpen = running.Count > 0;
            PcManagerBar.Message = "按键会被处理两次。正在运行：" + string.Join(", ", running) + ".";

            string model = "", bios = "";
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Manufacturer, Model FROM Win32_ComputerSystem"))
                    foreach (ManagementObject mo in s.Get()) model = mo["Manufacturer"] + " " + mo["Model"];
                using (var s = new ManagementObjectSearcher("SELECT SMBIOSBIOSVersion FROM Win32_BIOS"))
                    foreach (ManagementObject mo in s.Get()) bios = Convert.ToString(mo["SMBIOSBIOSVersion"]);
            }
            catch { }
            TitleModel.Text = model;
            AboutText.Text = $"{model} · BIOS {bios} · BIOS 接口：{(biosOk ? "可用" : "不可用")} · 设置目录：{Config.Dir}";
        }

        static T Safe<T>(Func<T> f, T fallback)
        {
            try { return f(); }
            catch (Exception ex) { Log.Write("settings error: " + ex.Message); return fallback; }
        }

        /// <summary>Re-read before writing so changes made by the tray core are not overwritten, then tell the core.</summary>
        void SetCfg(string key, string value)
        {
            cfg = Config.Load();
            cfg.Set(key, value);
            Ipc.Signal(Ipc.ReloadConfig);
        }

        // ------------------------------------------------------------------ handlers

        void Mode_Click(object sender, RoutedEventArgs e)
        {
            var mode = (PerfMode)Enum.Parse(typeof(PerfMode), (string)((FrameworkElement)sender).Tag);
            if (PowerMode.Set(mode)) SetCfg("PowerMode", mode.ToString());
            RefreshLive();
        }

        void ChargeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || ChargeCombo.SelectedItem is not ComboBoxItem it) return;
            string tag = (string)it.Tag;
            if (tag == "custom") { CustomChargeCard.Visibility = Visibility.Visible; return; }
            CustomChargeCard.Visibility = Visibility.Collapsed;
            var p = tag.Split('-');
            ApplyCharge(int.Parse(p[0]), int.Parse(p[1]));
        }

        void CustomApply_Click(object sender, RoutedEventArgs e)
        {
            int a = (int)CustomStart.Value, b = (int)CustomEnd.Value;
            if (double.IsNaN(CustomStart.Value) || double.IsNaN(CustomEnd.Value) || a >= b || b > 100 || a < 0)
            {
                LimitText.Text = "开始充电阈值必须低于上限";
                return;
            }
            ApplyCharge(a, b);
        }

        void ApplyCharge(int a, int b)
        {
            bool ok = Safe(() => Bios.SetChargeThreshold(a, b, cfg.Bool("BatteryResetQuirk")), false);
            Log.Write("settings: charge limit {0}-{1}: {2}", a, b, ok ? "ok" : "failed");
            if (ok) SetCfg("ChargeLimit", a == 0 && b == 100 ? "" : a + "-" + b);
            LoadCharge();
            if (!ok) LimitText.Text = "BIOS 拒绝了充电限制";
        }

        void FnPCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || FnPCombo.SelectedItem is not ComboBoxItem it) return;
            int mode = int.Parse((string)it.Tag);
            Battery.Percent(out bool ac, out bool _);
            if (mode != Bios.MODE_NORMAL && !ac)
            {
                LoadFnP();
                FnPDesc.Text = "「" + Bios.LaptopModeName(mode) + "」模式仅支持外接电源。请连接电源适配器。";
                return;
            }
            bool ok = Safe(() => Bios.SetLaptopMode(mode), false);
            Log.Write("settings: laptop mode {0}: {1}", mode, ok ? "ok" : "failed");
            if (ok)
            {
                // the same bookkeeping the tray core does for an Fn+P key press
                cfg = Config.Load();
                cfg.Set("FnPMode", mode == Bios.MODE_NORMAL ? "off" : mode == Bios.MODE_PERFORMANCE ? "on" : "hunter");
                cfg.Set("FnPTime", DateTime.Now.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
                var pm = mode == Bios.MODE_NORMAL ? PerfMode.Balanced : PerfMode.Performance;
                if (cfg.Bool("SyncPowerModeWithFnP") && PowerMode.Get() != pm && PowerMode.Set(pm)) cfg.Set("PowerMode", pm.ToString());
                Ipc.Signal(Ipc.ReloadConfig);
                RefreshLive();
            }
            LoadFnP();
            if (!ok) FnPDesc.Text = "BIOS 拒绝了模式「" + Bios.LaptopModeName(mode) + "」";
        }

        void Lid_Toggled(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            bool on = LidSwitch.IsOn;
            bool ok = Safe(() => Bios.SetLidPowerOn(on), false);
            Log.Write("settings: lid power-on {0}: {1}", on ? "on" : "off", ok ? "ok" : "failed");
            LoadLid();
            if (!ok) LidText.Text = "BIOS 拒绝了设置";
        }

        void Turbo_Toggled(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            bool on = TurboSwitch.IsOn;
            bool ok = Safe(() => Bios.SetChargeTurbo(on), false);
            Log.Write("settings: charge turbo {0}: {1}", on ? "on" : "off", ok ? "ok" : "failed");
            if (ok) SetCfg("ChargeTurbo", on ? "on" : "off");
            LoadTurbo();
            if (!ok) TurboText.Text = "BIOS 拒绝了快充命令";
        }

        void FnLock_Toggled(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            bool on = FnLockSwitch.IsOn;
            if (!Safe(() => Bios.SetFnLock(on), false))
            {
                loading = true;
                FnLockSwitch.IsOn = Safe(() => Bios.GetFnLock(), 0) == 1;
                loading = false;
            }
        }

        void KbdBlCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || KbdBlCombo.SelectedItem is not ComboBoxItem it) return;
            int mode = int.Parse((string)it.Tag);
            bool ok = Safe(() => Bios.SetKeyboardBacklightMode(mode), false);
            Log.Write("settings: kbd backlight {0}: {1}", mode, ok ? "ok" : "failed");
            if (!ok) KbdBlText.Text = "BIOS 拒绝了键盘背光命令";
            else KbdBlText.Text = "直接通过 BIOS 控制背光模式";
            LoadKbdBl();
        }

        void LoadLang()
        {
            string lang = Loc.Normalize(cfg.Get("Language"));
            Loc.Current = lang;
            bool prev = loading;
            loading = true;
            ComboBoxItem match = null;
            foreach (ComboBoxItem it in LangCombo.Items)
                if ((string)it.Tag == lang) match = it;
            LangCombo.SelectedItem = match;
            loading = prev;
            ApplyChars();
        }

        /// <summary>Translates every string in the window, including the navigation items that have not been realised in the visual tree.</summary>
        void ApplyChars()
        {
            try { Loc.ApplyTree(Content as DependencyObject); } catch { }
            try
            {
                foreach (var it in Nav.MenuItems)
                    if (it is DependencyObject d) Loc.ApplyTree(d);
                foreach (var it in Nav.FooterMenuItems)
                    if (it is DependencyObject d) Loc.ApplyTree(d);
            }
            catch { }
        }

        void LangCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || LangCombo.SelectedItem is not ComboBoxItem it) return;
            string lang = Loc.Normalize((string)it.Tag);
            SetCfg("Language", lang);
            Loc.Current = lang;
            ApplyChars();
        }

        void EyeCareCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || EyeCareCombo.SelectedItem is not ComboBoxItem it) return;
            string mode = (string)it.Tag;
            SetCfg("EyeCareMode", mode);
        }

        void OsRecovery_Toggled(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            bool on = OsRecoverySwitch.IsOn;
            bool ok = Safe(() => Bios.SetOsAutoRecovery(on), false);
            Log.Write("settings: os auto recovery {0}: {1}", on ? "on" : "off", ok ? "ok" : "failed");
            LoadOsRecovery();
            if (!ok) OsRecoveryText.Text = "BIOS 拒绝了设置";
        }

        string lastNfcUid = "";

        async void NfcProbe_Click(object sender, RoutedEventArgs e)
        {
            NfcProbeBtn.IsEnabled = false;
            NfcSpinner.IsActive = true;
            NfcSpinner.Visibility = Visibility.Visible;
            NfcStatusText.Text = "正在轮询 ACPI\\NTAG0001 和 \\\\.\\SPBNFCDRIVER…";
            NfcErrorText.Visibility = Visibility.Collapsed;
            NfcNoteText.Visibility = Visibility.Collapsed;

            NfcProbeResult res = await System.Threading.Tasks.Task.Run(() => Safe(() => NfcTag.Probe(), new NfcProbeResult { Error = "NFC 轮询异常" }));

            NfcSpinner.IsActive = false;
            NfcSpinner.Visibility = Visibility.Collapsed;
            NfcProbeBtn.IsEnabled = true;

            NfcStatusText.Text = $"硬件：{(res.HardwarePresent ? "已找到" : "未找到")} · " +
                                 $"驱动：{(res.DeviceOpened ? "已打开" : "未打开")} · " +
                                 $"I2C 目标：{(res.TargetOpened ? "已连接" : "否")}";

            lastNfcUid = res.UidHex ?? "";
            NfcCopyUidBtn.IsEnabled = lastNfcUid.Length > 0;
            NfcUidText.Visibility = lastNfcUid.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            NfcUidText.Text = lastNfcUid.Length > 0 ? "UID: " + lastNfcUid : "";

            NfcNdefText.Visibility = !string.IsNullOrEmpty(res.NdefSummary) ? Visibility.Visible : Visibility.Collapsed;
            NfcNdefText.Text = !string.IsNullOrEmpty(res.NdefSummary) ? "NDEF: " + res.NdefSummary : "";

            NfcErrorText.Visibility = !string.IsNullOrEmpty(res.Error) ? Visibility.Visible : Visibility.Collapsed;
            NfcErrorText.Text = !string.IsNullOrEmpty(res.Error) ? "错误：" + res.Error : "";

            NfcNoteText.Visibility = !string.IsNullOrEmpty(res.Note) ? Visibility.Visible : Visibility.Collapsed;
            NfcNoteText.Text = res.Note ?? "";

            NfcDumpBox.Text = res.RawDumpHex ?? "";
        }

        void NfcCopyUid_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrEmpty(lastNfcUid)) return;
            var dp = new Windows.ApplicationModel.DataTransfer.DataPackage();
            dp.SetText(lastNfcUid);
            Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(dp);
        }

        void ConfigToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            var t = (ToggleSwitch)sender;
            SetCfg((string)t.Tag, t.IsOn ? "true" : "false");
        }

        void OsdPosition_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || OsdPositionCombo.SelectedItem is not ComboBoxItem it) return;
            SetCfg("OsdPosition", (string)it.Tag);
        }

        void OsdSeconds_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (OsdSecondsText == null) return;
            OsdSecondsText.Text = e.NewValue.ToString("0.0") + " 秒";
            if (loading) return;
            SetCfg("OsdSeconds", e.NewValue.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
        }

        void OsdDemo_Click(object sender, RoutedEventArgs e) => Ipc.Signal(Ipc.OsdDemo);

        async void Autostart_Toggled(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            await ChangeAutostart(autostartSwitch.IsOn);
        }

        async System.Threading.Tasks.Task ChangeAutostart(bool enabled)
        {
            if (changingAutostart) return;
            changingAutostart = true;
            autostartSwitch.IsEnabled = false;
            try
            {
                using var process = Process.Start(new ProcessStartInfo(CoreExe,
                    enabled ? "--install-autostart" : "--remove-autostart") { UseShellExecute = true });
                await process.WaitForExitAsync();
                RefreshSystem();
                if (process.ExitCode != 0) autostartStatus.Text = "修改开机启动失败。详情：" + Log.FilePath;
            }
            catch (Exception ex)
            {
                Log.Write("settings: autostart: " + ex);
                RefreshSystem();
                autostartStatus.Text = "开机启动错误：" + ex.Message;
            }
            finally { changingAutostart = false; autostartSwitch.IsEnabled = true; }
        }

        void StartCore_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo(CoreExe, "--tray") { UseShellExecute = true }); } catch (Exception ex) { Log.Write("start core failed: " + ex.Message); }
            var t = DispatcherQueue.CreateTimer();
            t.Interval = TimeSpan.FromSeconds(2);
            t.IsRepeating = false;
            t.Tick += (s, a) => RefreshSystem();
            t.Start();
        }

        void OpenApps_Click(object sender, RoutedEventArgs e) => Shell("ms-settings:appsfeatures");
        void OpenLog_Click(object sender, RoutedEventArgs e) => Shell("notepad.exe", "\"" + Log.FilePath + "\"");
        void OpenFolder_Click(object sender, RoutedEventArgs e) => Shell("explorer.exe", "\"" + Config.Dir + "\"");
        void Diag_Click(object sender, RoutedEventArgs e) => Shell(CoreExe, "--diag");

        static void Shell(string target, string args = null)
        {
            try { Process.Start(new ProcessStartInfo(target) { Arguments = args ?? "", UseShellExecute = true }); }
            catch (Exception ex) { Log.Write("settings: start '" + target + "' failed: " + ex.Message); }
        }
    }
}
