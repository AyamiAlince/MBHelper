using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace MBHelper.Settings
{
    // Pages added on top of the original five: 系统工具 / 清理 / 启动项 / 软件 / 系统信息 / 设备 / 硬件.
    public sealed partial class MainWindow
    {
        bool toolsBuilt;

        void BuildToolRows()
        {
            if (toolsBuilt) return;
            toolsBuilt = true;

            FloatRows.Children.Add(Row("", "显示网速悬浮窗", "桌面置顶小窗，拖动可移动，右键锁定/关闭",
                ConfigSwitch("FloatNet")));
            PopupRows.Children.Add(Row("", "启用弹窗拦截", "按 popup_rules.txt 的规则隐藏/关闭弹窗（默认关闭）",
                ConfigSwitch("PopupGuard")));
            PopupRows.Children.Add(Row("", "查看规则文件", "进程名|标题关键词|动作，修改后点「重新载入规则」",
                MakeButton("打开规则文件", (s, e) => OpenRulesFile())));
            PopupRows.Children.Add(Row("", "重新载入规则", "从文件重新读取规则",
                MakeButton("重载", (s, e) => { Safe(() => { PopupGuard.LoadRules(); return true; }, false); RefreshPopupStatus(); })));

            var hdr = new ToggleSwitch { OnContent = "开", OffContent = "关", MinWidth = 0, Tag = "hdr" };
            hdr.Toggled += Hdr_Toggled;
            HdrRows.Children.Add(Row("", "HDR", "Windows 高级颜色（DisplayConfig 查询与切换）", hdr));

            // GPU 模式下拉
            GpuModeCombo.Items.Add(new ComboBoxItem { Content = "自动", Tag = "auto" });
            GpuModeCombo.Items.Add(new ComboBoxItem { Content = "集成显卡", Tag = "inte" });
            GpuModeCombo.Items.Add(new ComboBoxItem { Content = "双显卡 (混合)", Tag = "dual" });
            GpuModeCombo.Items.Add(new ComboBoxItem { Content = "独立显卡", Tag = "disk" });

            // 刷新率下拉（动态填充）
            RefreshRatesIntoCombo();
        }

        static Button MakeButton(string text, RoutedEventHandler click)
        {
            var b = new Button { Content = text };
            b.Click += click;
            return b;
        }

        void RefreshRatesIntoCombo()
        {
            loading = true;
            try
            {
                RefreshRateCombo.Items.Clear();
                List<int> rates = Safe(() => RefreshRate.Rates(), new List<int>());
                int cur = Safe(() => RefreshRate.Current(), -1);
                foreach (int hz in rates)
                    RefreshRateCombo.Items.Add(new ComboBoxItem { Content = hz + " Hz", Tag = hz });
                foreach (ComboBoxItem it in RefreshRateCombo.Items)
                    if ((int)it.Tag == cur) { RefreshRateCombo.SelectedItem = it; break; }
                RefreshRateText.Text = cur > 0 ? cur + " Hz" : "—";
            }
            finally { loading = false; }
        }

        // ------------------------------------------------------------------ page refresh

        void RefreshTools()
        {
            BuildToolRows();
            RefreshPopupStatus();
            if (!procLoaded) { procLoaded = true; ProcRefresh_Click(null, null); }
        }

        void RefreshCleanup()
        {
            if (!cleanScanned) CleanStatusText.Text = "点「扫描垃圾」开始，清理只删白名单根内的路径。";
        }

        void RefreshStartup()
        {
            if (!startupLoaded) StartupRefresh_Click(null, null);
        }

        void RefreshApps()
        {
            if (!appsLoaded) AppsRefresh_Click(null, null);
        }

        void RefreshSysInfo()
        {
            if (!sysInfoLoaded) SysInfoRefresh_Click(null, null);
        }

        void RefreshDevice()
        {
            if (!deviceLoaded) DeviceRefresh_Click(null, null);
        }

        void RefreshHw()
        {
            if (!hwLoaded) HwRefresh();
        }

        void ApplyPendingPage()
        {
            string pending = Safe(() => Config.Load().Get("PendingPage"), "");
            if (string.IsNullOrEmpty(pending)) return;
            foreach (var item in Nav.MenuItems)
                if (item is NavigationViewItem nvi && (string)nvi.Tag == pending) { Nav.SelectedItem = nvi; break; }
            SetCfg("PendingPage", "");
        }

        // ------------------------------------------------------------------ 体检

        async void Checkup_Click(object sender, RoutedEventArgs e)
        {
            CheckupBtn.IsEnabled = false;
            CheckupRing.IsActive = true;
            try
            {
                var r = await Task.Run(() =>
                {
                    List<CheckItem> items = SysCheck.RunAll();
                    int score = SysCheck.Score(items);
                    return new { items, score };
                });
                CheckupScoreText.Text = "体检得分 " + r.score + " 分（" + SysCheck.Grade(r.score) + "）";
                CheckupSummary.Text = SysCheck.Summary(r.items);
                var lines = new List<string>();
                foreach (CheckItem it in r.items)
                    lines.Add(it.ScoreLine() + (string.IsNullOrEmpty(it.Fix) ? "" : "  → " + it.Fix));
                CheckupList.ItemsSource = lines;
                SetCfg("CheckupLast", DateTime.Now.ToString("o", CultureInfo.InvariantCulture));
                SetCfg("CheckupScore", r.score.ToString());
            }
            catch (Exception ex) { Log.Write("settings: checkup: " + ex.Message); }
            finally
            {
                CheckupBtn.IsEnabled = true;
                CheckupRing.IsActive = false;
            }
        }

        // ------------------------------------------------------------------ 进程

        bool procLoaded;
        List<ProcEntry> procEntries = new List<ProcEntry>();

        async void ProcRefresh_Click(object sender, RoutedEventArgs e)
        {
            ProcRing.IsActive = true;
            try
            {
                var res = await Task.Run(() =>
                {
                    List<ProcEntry> list = ProcessTools.Top(60);
                    long avail = ProcessTools.AvailPhysBytes();
                    long total = ProcessTools.TotalPhysBytes();
                    long freeable = ProcessTools.FreeableBytes();
                    return new { list, avail, total, freeable };
                });
                procEntries = res.list;
                var lines = new List<string>();
                foreach (ProcEntry p in procEntries)
                {
                    string title = string.IsNullOrEmpty(p.Title) ? "" : "  · " + p.Title;
                    lines.Add(string.Format("{0}  PID {1}  {2:0.0} MB  CPU {3:0.0}%{4}", p.Name, p.Pid, p.WorkingSetMb, p.CpuPercent, title));
                }
                ProcList.ItemsSource = lines;
                ProcMemText.Text = string.Format("物理内存 {0} / {1} 可用 · 后台可释放约 {2}",
                    JunkScanner.FormatSize(res.total - res.avail), JunkScanner.FormatSize(res.total), JunkScanner.FormatSize(res.freeable));
            }
            catch (Exception ex) { Log.Write("settings: proc: " + ex.Message); }
            finally { ProcRing.IsActive = false; }
        }

        ProcEntry SelectedProc()
        {
            int i = ProcList.SelectedIndex;
            if (i < 0 || i >= procEntries.Count) return null;
            return procEntries[i];
        }

        async void ProcKill_Click(object sender, RoutedEventArgs e)
        {
            ProcEntry p = SelectedProc();
            if (p == null) return;
            bool ok = await Task.Run(() => ProcessTools.Kill(p.Pid));
            Log.Write("settings: kill {0} ({1}): {2}", p.Pid, p.Name, ok ? "ok" : "failed");
            ProcRefresh_Click(null, null);
        }

        async void ProcTrim_Click(object sender, RoutedEventArgs e)
        {
            ProcEntry p = SelectedProc();
            if (p == null) return;
            bool ok = await Task.Run(() => ProcessTools.TrimWorkingSet(p.Pid));
            Log.Write("settings: trim {0}: {1}", p.Pid, ok ? "ok" : "failed");
            ProcRefresh_Click(null, null);
        }

        async void ProcKillIdle_Click(object sender, RoutedEventArgs e)
        {
            ProcRing.IsActive = true;
            try
            {
                int n = await Task.Run(() => ProcessTools.KillIdle(ProcessTools.Top(60)));
                Log.Write("settings: kill idle: {0}", n);
            }
            finally { ProcRing.IsActive = false; }
            ProcRefresh_Click(null, null);
        }

        // ------------------------------------------------------------------ 网速悬浮窗 / 弹窗

        void RefreshPopupStatus()
        {
            bool on = Safe(() => cfg.Bool("PopupGuard"), false);
            bool running = Safe(() => PopupGuard.Running, false);
            PopupStatusText.Text = "拦截状态：" + (running ? "运行中" : "未运行") +
                " · 已拦截 " + Safe(() => PopupGuard.BlockedCount, 0) + " 个窗口" +
                " · 规则文件：" + Safe(() => PopupGuard.DefaultRulesPath(), "");
            var recent = Safe(() => PopupGuard.Recent, new List<PopupEvent>());
            var lines = new List<string>();
            for (int i = recent.Count - 1; i >= 0 && i >= recent.Count - 20; i--)
            {
                PopupEvent ev = recent[i];
                lines.Add(string.Format("{0:HH:mm:ss}  {1}  {2}  {3}  {4}", ev.Time, ev.Process, ev.Action, ev.Closed ? "已关闭" : "", ev.Title));
            }
            PopupRecentList.ItemsSource = lines;
            // 悬浮窗由托盘进程负责显示/隐藏（开关写 settings.ini 后由 Ipc 通知托盘重载）
        }

        void OpenRulesFile()
        {
            string path = Safe(() => PopupGuard.DefaultRulesPath(), "");
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (!System.IO.File.Exists(path))
                {
                    System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
                    System.IO.File.WriteAllText(path,
                        "# 进程名|标题关键词|动作   (动作: hide / close / log)\r\n" +
                        "# 示例: chrome|推送通知|hide\r\n", System.Text.Encoding.UTF8);
                }
                Shell("notepad.exe", "\"" + path + "\"");
            }
            catch (Exception ex) { Log.Write("settings: rules file: " + ex.Message); }
        }

        // ------------------------------------------------------------------ 截图 / 录屏 / 投屏

        void Shot_Click(object sender, RoutedEventArgs e)
        {
            ScreenToolsText.Text = Safe(() => ScreenTools.StartScreenshot(), false) ? "已启动截图" : "启动截图失败";
        }

        void RecStart_Click(object sender, RoutedEventArgs e)
        {
            ScreenToolsText.Text = Safe(() => ScreenTools.StartRecording(), false) ? "录屏已开始" : "启动录屏失败";
        }

        void RecStop_Click(object sender, RoutedEventArgs e)
        {
            ScreenToolsText.Text = Safe(() => ScreenTools.StopRecording(), false) ? "录屏已停止" : "停止录屏失败";
        }

        void ShotFolder_Click(object sender, RoutedEventArgs e)
        {
            Safe(() => ScreenTools.OpenScreenshotFolder(), false);
        }

        void Cast_Click(object sender, RoutedEventArgs e)
        {
            ScreenToolsText.Text = Safe(() => ScreenTools.OpenProjection(), false) ? "已打开投屏" : "打开投屏失败";
        }

        void PhoneLink_Click(object sender, RoutedEventArgs e)
        {
            ScreenToolsText.Text = Safe(() => ScreenTools.OpenPhoneLink(), false) ? "已打开手机连接" : "打开手机连接失败";
        }

        void DisplaySettings_Click(object sender, RoutedEventArgs e)
        {
            Safe(() => ScreenTools.OpenDisplaySettings(), false);
        }

        // ------------------------------------------------------------------ 清理

        bool cleanScanned;
        List<JunkItem> cleanItems = new List<JunkItem>();

        async void CleanScan_Click(object sender, RoutedEventArgs e)
        {
            CleanScanBtn.IsEnabled = false;
            CleanRing.IsActive = true;
            CleanTotalText.Text = "正在扫描…";
            try
            {
                List<JunkItem> items = await Task.Run(() => JunkScanner.Scan());
                cleanItems = items;
                cleanScanned = true;
                long total = 0;
                var lines = new List<string>();
                foreach (JunkItem it in items)
                {
                    total += it.Size;
                    lines.Add(string.Format("{0}  {1}  [{2}]", it.SizeText, it.Category, it.Path));
                }
                CleanList.ItemsSource = lines;
                CleanTotalText.Text = "可清理 " + JunkScanner.FormatSize(total) + "（" + items.Count + " 项）";
                CleanRunBtn.IsEnabled = items.Count > 0;
            }
            catch (Exception ex) { Log.Write("settings: clean scan: " + ex.Message); CleanTotalText.Text = "扫描失败"; }
            finally
            {
                CleanScanBtn.IsEnabled = true;
                CleanRing.IsActive = false;
            }
        }

        async void CleanRun_Click(object sender, RoutedEventArgs e)
        {
            if (cleanItems.Count == 0) return;
            CleanRunBtn.IsEnabled = false;
            CleanRing.IsActive = true;
            try
            {
                long freed = 0;
                int n = 0;
                var res = await Task.Run(() =>
                {
                    foreach (JunkItem it in cleanItems)
                    {
                        if (it.IsRecycle) { JunkScanner.EmptyRecycle(); continue; }
                        int b = JunkScanner.Clean(new List<JunkItem> { it });
                        if (b > 0) { freed += b; n++; }
                    }
                    return new { freed, n };
                });
                CleanStatusText.Text = "已清理 " + res.n + " 项，释放 " + JunkScanner.FormatSize(res.freed);
                CleanRunBtn.IsEnabled = false;
                CleanTotalText.Text = "清理完成";
                cleanScanned = false;
            }
            catch (Exception ex) { Log.Write("settings: clean run: " + ex.Message); }
            finally { CleanRing.IsActive = false; }
        }

        async void BigScan_Click(object sender, RoutedEventArgs e)
        {
            BigScanBtn.IsEnabled = false;
            BigRing.IsActive = true;
            BigStatusText.Text = "正在扫描…";
            try
            {
                long minBytes = (long)(double.IsNaN(BigMinBox.Value) ? 100 : BigMinBox.Value) * 1024 * 1024;
                List<BigFile> files = await Task.Run(() => JunkScanner.BigFiles(minBytes, 100));
                var lines = new List<string>();
                foreach (BigFile f in files)
                    lines.Add(string.Format("{0}  {1}", f.SizeText, f.Path));
                BigList.ItemsSource = lines;
                BigStatusText.Text = "找到 " + files.Count + " 个文件（只列出，不删除）";
            }
            catch (Exception ex) { Log.Write("settings: big scan: " + ex.Message); }
            finally
            {
                BigScanBtn.IsEnabled = true;
                BigRing.IsActive = false;
            }
        }

        // ------------------------------------------------------------------ 启动项

        bool startupLoaded;
        List<StartupEntry> startupEntries = new List<StartupEntry>();

        async void StartupRefresh_Click(object sender, RoutedEventArgs e)
        {
            startupLoaded = true;
            StartupRing.IsActive = true;
            try
            {
                List<StartupEntry> list = await Task.Run(() => StartupItems.List());
                startupEntries = list;
                var lines = new List<string>();
                foreach (StartupEntry s in list)
                    lines.Add(string.Format("[{0}] {1}  ·  {2}  ·  {3}{4}",
                        s.Enabled ? "启用" : "禁用", s.Name, s.Source, s.Command,
                        string.IsNullOrEmpty(s.Note) ? "" : "  (" + s.Note + ")"));
                StartupList.ItemsSource = lines;
                StartupStatusText.Text = "共 " + list.Count + " 项，启用 " + CountEnabled(list) + " 项";
            }
            catch (Exception ex) { Log.Write("settings: startup: " + ex.Message); }
            finally { StartupRing.IsActive = false; }
        }

        static int CountEnabled(List<StartupEntry> list)
        {
            int n = 0;
            foreach (StartupEntry s in list) if (s.Enabled) n++;
            return n;
        }

        async void StartupEnable_Click(object sender, RoutedEventArgs e) { await SetStartup(true); }
        async void StartupDisable_Click(object sender, RoutedEventArgs e) { await SetStartup(false); }

        async Task SetStartup(bool on)
        {
            int i = StartupList.SelectedIndex;
            if (i < 0 || i >= startupEntries.Count) return;
            StartupEntry s = startupEntries[i];
            bool ok = await Task.Run(() => StartupItems.SetEnabled(s, on));
            Log.Write("settings: startup {0} -> {1}: {2}", s.Name, on, ok);
            StartupRefresh_Click(null, null);
        }

        // ------------------------------------------------------------------ 软件

        bool appsLoaded;
        List<AppEntry> appEntries = new List<AppEntry>();

        async void AppsRefresh_Click(object sender, RoutedEventArgs e)
        {
            appsLoaded = true;
            AppsRing.IsActive = true;
            try
            {
                List<AppEntry> list = await Task.Run(() => AppInventory.List());
                appEntries = list;
                FillAppsList();
            }
            catch (Exception ex) { Log.Write("settings: apps: " + ex.Message); }
            finally { AppsRing.IsActive = false; }
        }

        void FillAppsList()
        {
            string q = (AppsSearchBox.Text ?? "").Trim();
            var lines = new List<string>();
            var shown = new List<AppEntry>();
            foreach (AppEntry a in appEntries)
            {
                if (q.Length > 0 &&
                    a.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 &&
                    (a.Publisher ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                shown.Add(a);
                lines.Add(string.Format("{0}  {1}  ·  {2}  ·  {3:0.#} MB  [{4}]", a.Name, a.Version, a.Publisher, a.SizeMb, a.Scope));
            }
            AppsList.ItemsSource = lines;
            appEntries = shown;
            AppsStatusText.Text = "显示 " + shown.Count + " 个应用";
        }

        void AppsSearch_TextChanged(object sender, TextChangedEventArgs e) { FillAppsList(); }

        AppEntry SelectedApp()
        {
            int i = AppsList.SelectedIndex;
            if (i < 0 || i >= appEntries.Count) return null;
            return appEntries[i];
        }

        void AppsUninstall_Click(object sender, RoutedEventArgs e)
        {
            AppEntry a = SelectedApp();
            if (a == null) return;
            Safe(() => AppInventory.Uninstall(a), false);
        }

        void AppsUninstallQuiet_Click(object sender, RoutedEventArgs e)
        {
            AppEntry a = SelectedApp();
            if (a == null) return;
            Safe(() => AppInventory.UninstallQuiet(a), false);
        }

        void AppsSettings_Click(object sender, RoutedEventArgs e) => Shell("ms-settings:appsfeatures");

        // ------------------------------------------------------------------ 系统信息

        bool sysInfoLoaded;

        async void SysInfoRefresh_Click(object sender, RoutedEventArgs e)
        {
            sysInfoLoaded = true;
            SysInfoRing.IsActive = true;
            try
            {
                var res = await Task.Run(() => SysInfo.Snapshot());
                var sb = new System.Text.StringBuilder();
                sb.AppendLine("CPU：" + res.CpuName + "（" + res.CpuCores + " 核 / " + res.CpuThreads + " 线程 @ " + res.CpuClockMhz + " MHz）");
                sb.AppendLine("内存：" + res.RamText());
                sb.AppendLine("磁盘：" + res.DiskText());
                sb.AppendLine("显卡：" + res.GpuNames);
                sb.AppendLine("系统：" + res.OsName + " " + res.OsDisplayVersion + " (Build " + res.OsBuild + ")");
                sb.AppendLine("机型：" + res.MachineManufacturer + " " + res.MachineModel);
                sb.AppendLine("BIOS：" + res.BiosVersion + "  ·  " + res.BiosDate);
                sb.AppendLine("开机时长：" + res.UptimeText());
                SysInfoText.Text = sb.ToString();
                BattHealthText.Text = res.Batt == null
                    ? "无电池信息"
                    : string.Format("设计容量 {0} Wh · 当前满充 {1} Wh · 健康度 {2:0.0}% · 循环 {3} 次",
                        Math.Round(res.Batt.Design / 1000000.0, 1), Math.Round(res.Batt.Full / 1000000.0, 1),
                        res.Batt.HealthPercent, res.Batt.Cycles);
            }
            catch (Exception ex) { Log.Write("settings: sysinfo: " + ex.Message); }
            finally { SysInfoRing.IsActive = false; }
        }

        // ------------------------------------------------------------------ 设备与驱动

        bool deviceLoaded;

        async void DeviceRefresh_Click(object sender, RoutedEventArgs e)
        {
            deviceLoaded = true;
            DeviceRing.IsActive = true;
            try
            {
                var res = await Task.Run(() =>
                {
                    List<DeviceIssue> issues = DeviceDiag.ProblemDevices();
                    List<DriverInfo> drivers = DeviceDiag.ThirdPartyDrivers(60);
                    return new { issues, drivers };
                });
                var il = new List<string>();
                foreach (DeviceIssue d in res.issues) il.Add(d.Line());
                DeviceList.ItemsSource = il;
                var dl = new List<string>();
                foreach (DriverInfo d in res.drivers) dl.Add(d.Line());
                DriverList.ItemsSource = dl;
                DeviceSummary.Text = "问题设备 " + res.issues.Count + " 个 · 第三方驱动 " + res.drivers.Count + " 个";
            }
            catch (Exception ex) { Log.Write("settings: device: " + ex.Message); }
            finally { DeviceRing.IsActive = false; }
        }

        void DiagReport_Click(object sender, RoutedEventArgs e)
        {
            string path = Safe(() => DiagReport.Save(), "");
            DeviceSummary.Text = string.IsNullOrEmpty(path) ? "生成报告失败" : "报告已保存：" + path;
        }

        void DiagFolder_Click(object sender, RoutedEventArgs e) { Safe(() => DiagReport.OpenFolder(), false); }

        // ------------------------------------------------------------------ 硬件

        bool hwLoaded;

        void HwRefresh()
        {
            hwLoaded = true;
            loading = true;
            try
            {
                int b = Safe(() => Brightness.Get(), -1);
                if (b >= 0) { BrightnessSlider.Value = b; BrightnessText.Text = b + "%"; }
                else { BrightnessSlider.IsEnabled = false; BrightnessText.Text = "不可用"; }

                RefreshRatesIntoCombo();

                bool hdr = false; string herr = null;
                Safe(() => { return Display.HdrSupported(out hdr, out herr); }, false);
                var hdrSwitch = FindSwitch(HdrRows, "hdr");
                if (hdrSwitch != null)
                {
                    hdrSwitch.IsEnabled = hdr;
                    hdrSwitch.IsOn = Safe(() => Display.HdrEnabled(), 0) == 1;
                }

                int kelvin = (int)Safe(() => cfg.Num("EyeCareKelvin", 6500), 6500);
                KelvinSlider.Value = kelvin;
                KelvinText.Text = kelvin >= 6500 ? "6500 K（关）" : kelvin + " K";

                // GPU 模式
                GpuModeCombo.IsEnabled = Safe(() => GpuMode.Supported(out herr), false);
                GpuMode.Mode mode = Safe(() => GpuMode.Get(), GpuMode.Mode.Unknown);
                foreach (ComboBoxItem it in GpuModeCombo.Items)
                    if ((string)it.Tag == GpuMode.IdOf(mode)) { GpuModeCombo.SelectedItem = it; break; }
                GpuModeText.Text = Safe(() => GpuMode.Describe(), "");

                SensorText.Text = Safe(() => Sensors.Summary(), "—");
                FanText.Text = Safe(() => FanControl.Describe(), "");
                FanProbeText.Text = "—";

                // 自动亮度（电源方案通道）
                int ab = Safe(() => AutoBrightness.Get(), -1);
                if (ab >= 0) { AutoBrightToggle.IsOn = ab == 1; AutoBrightText.Text = ab == 1 ? "已开启" : "已关闭"; }
                else { AutoBrightToggle.IsEnabled = false; AutoBrightText.Text = "不可用"; }

                // ICC 色域配置
                PopulateIcc();

                // OLED 防护
                bool dark = Safe(() => OledGuard.DarkTheme(), false);
                OledDarkSwitch.IsOn = dark;
                int ceil = (int)Safe(() => cfg.Num("OledGuardCeiling", 60), 60);
                OledCeilingSlider.Value = ceil;
                OledCeilingText.Text = ceil + "%";
                OledStateText.Text = Safe(() => OledGuard.Describe(), "—");
            }
            finally { loading = false; }
        }

        void PopulateIcc()
        {
            IccCombo.Items.Clear();
            List<string> all = Safe(() => ColorProfile.List(), new List<string>());
            string cur = Safe(() => ColorProfile.Current(), null);
            foreach (string f in all)
            {
                string name = System.IO.Path.GetFileName(f);
                var it = new ComboBoxItem { Content = name, Tag = f };
                IccCombo.Items.Add(it);
                if (cur != null && string.Equals(name, cur, StringComparison.OrdinalIgnoreCase)) IccCombo.SelectedItem = it;
            }
            if (all.Count == 0)
                IccCombo.Items.Add(new ComboBoxItem { Content = "（颜色目录里没有 .icm/.icc）", Tag = "" });
            IccText.Text = (cur == null ? "未关联 ICC" : "当前：" + cur) + " · " + (Safe(() => ColorProfile.WriteEnabled(), false) ? "写入已启用" : "写入未启用");
        }

        void AutoBright_Toggled(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            bool on = AutoBrightToggle.IsOn;
            bool ok = Safe(() => AutoBrightness.Set(on), false);
            int ab = Safe(() => AutoBrightness.Get(), -1);
            AutoBrightText.Text = ok ? (ab == 1 ? "已开启" : "已关闭") : "写入失败（回读不一致）";
            if (ok) SetCfg("AutoBrightness", on ? "on" : "off");
        }

        void Icc_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || IccCombo.SelectedItem is not ComboBoxItem it) return;
            string path = (string)it.Tag;
            if (string.IsNullOrEmpty(path)) return;
            string err = null;
            bool ok = Safe(() => ColorProfile.Apply(path, out err), false);
            IccText.Text = ok ? "已应用：" + System.IO.Path.GetFileName(path) : ("应用失败：" + (err ?? "未知"));
        }

        void OledDark_Toggled(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            bool ok = Safe(() => OledGuard.SetDarkTheme(OledDarkSwitch.IsOn), false);
            if (!ok) { loading = true; OledDarkSwitch.IsOn = Safe(() => OledGuard.DarkTheme(), false); loading = false; }
            OledStateText.Text = Safe(() => OledGuard.Describe(), "—");
        }

        void OledCeiling_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (loading || OledCeilingText == null) return;
            int v = (int)Math.Round(e.NewValue);
            OledCeilingText.Text = v + "%";
            SetCfg("OledGuardCeiling", v.ToString());
        }

        void OledApply_Click(object sender, RoutedEventArgs e)
        {
            int ceil = (int)Math.Round(OledCeilingSlider.Value);
            string err = null;
            bool ok = Safe(() => OledGuard.Apply(ceil, out err), false);
            OledStateText.Text = ok ? ("已应用：深色 + 亮度 ≤ " + ceil + "%") : ("应用失败：" + (err ?? "未知"));
        }

        void FanProbe_Click(object sender, RoutedEventArgs e)
        {
            FanProbeText.Text = "探测中…";
            string err = null;
            uint cmd = 0;
            bool ok = Safe(() => FanControl.Probe(out cmd, out err), false);
            FanProbeText.Text = ok ? ("命中写命令 0x" + cmd.ToString("X4") + "，可自定义曲线") : ("本机 EC 不接受写转速（只能读）：" + (err ?? ""));
            FanText.Text = Safe(() => FanControl.Describe(), "");
        }

        static ToggleSwitch FindSwitch(StackPanel panel, string tag)
        {
            foreach (var c in panel.Children)
                if (c is Border b && b.Child is Grid g)
                    foreach (var cc in g.Children)
                        if (cc is ToggleSwitch t && (string)t.Tag == tag) return t;
            return null;
        }

        void Brightness_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (loading || BrightnessText == null) return;
            int v = (int)Math.Round(e.NewValue);
            bool ok = Safe(() => Brightness.Set(v), false);
            BrightnessText.Text = v + "%" + (ok ? "" : "（失败）");
        }

        void RefreshRate_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || RefreshRateCombo.SelectedItem is not ComboBoxItem it) return;
            int hz = (int)it.Tag;
            int before;
            bool ok = Safe(() => RefreshRate.Set(hz, out before), false);
            RefreshRateText.Text = ok ? hz + " Hz" : "切换失败";
        }

        void Kelvin_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (loading || KelvinText == null) return;
            int k = (int)Math.Round(e.NewValue);
            KelvinText.Text = k >= 6500 ? "6500 K（关）" : k + " K";
            bool ok = Safe(() => EyeCare.ApplyKelvin(k), false);
            if (ok) SetCfg("EyeCareKelvin", k.ToString());
        }

        void Hdr_Toggled(object sender, RoutedEventArgs e)
        {
            if (loading) return;
            var sw = (ToggleSwitch)sender;
            string err = null;
            bool ok = Safe(() => Display.SetHdr(sw.IsOn, out err), false);
            Log.Write("settings: hdr {0}: {1} {2}", sw.IsOn, ok, err ?? "");
            if (!ok) { loading = true; sw.IsOn = Safe(() => Display.HdrEnabled(), 0) == 1; loading = false; }
        }

        void GpuMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || GpuModeCombo.SelectedItem is not ComboBoxItem it) return;
            string id = (string)it.Tag;
            string err = null;
            bool ok = Safe(() => GpuMode.SetById(id, out err), false);
            GpuModeText.Text = ok ? "已切换" : ("切换失败：" + (err ?? "不支持"));
        }

        // ------------------------------------------------------------------ 风扇手动调节

        void FanRpm_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (loading || FanTargetText == null) return;
            FanTargetText.Text = ((int)Math.Round(e.NewValue)) + " RPM";
        }

        void FanApply_Click(object sender, RoutedEventArgs e)
        {
            int rpm = (int)Math.Round(FanRpmSlider.Value);
            string err = null;
            bool ok = Safe(() => FanControl.Apply(0, rpm, out err), false);
            FanProbeText.Text = ok ? ("已写入 " + rpm + " RPM") : ("写入失败：" + (err ?? "未知"));
            FanText.Text = Safe(() => FanControl.Describe(), "");
        }

        void FanStop_Click(object sender, RoutedEventArgs e)
        {
            Safe(() => { FanControl.Stop(); return true; }, false);
            FanProbeText.Text = "已停止闭环，交还 EC";
            FanText.Text = Safe(() => FanControl.Describe(), "");
        }

        void FanCurve_Click(object sender, RoutedEventArgs e)
        {
            string err = null;
            bool ok = Safe(() => FanControl.Start(out err), false);
            FanProbeText.Text = ok ? "曲线闭环已启动（1 Hz）" : ("启动失败：" + (err ?? "未知"));
            FanText.Text = Safe(() => FanControl.Describe(), "");
        }

        // ------------------------------------------------------------------ 智慧音频

        bool audioBuilt;

        void BuildAudioCombos()
        {
            if (audioBuilt) return;
            audioBuilt = true;
            AudioPlayOutCombo.Items.Add(new ComboBoxItem { Content = "空间音频 (Spatial)", Tag = "Spatial" });
            AudioPlayOutCombo.Items.Add(new ComboBoxItem { Content = "立体声 (Stereo)", Tag = "Stereo" });
            AudioHeadphoneCombo.Items.Add(new ComboBoxItem { Content = "空间音频 (Spatial)", Tag = "Spatial" });
            AudioHeadphoneCombo.Items.Add(new ComboBoxItem { Content = "立体声 (Stereo)", Tag = "Stereo" });
            AudioHeadphoneCombo.Items.Add(new ComboBoxItem { Content = "DTS", Tag = "Dts" });
            string[] stereo = { "Standard", "Vocal", "Music", "Film", "Game" };
            for (int i = 0; i < stereo.Length; i++) AudioStereoCombo.Items.Add(new ComboBoxItem { Content = stereo[i], Tag = i });
            string[] dts = { "Smart", "Vocal", "Music", "Film", "Game" };
            for (int i = 0; i < dts.Length; i++) AudioDtsCombo.Items.Add(new ComboBoxItem { Content = dts[i], Tag = i });
            string[] ear = { "头戴 (HeadPhone)", "入耳 (InEar)", "真无线 (Earbuds)" };
            for (int i = 0; i < ear.Length; i++) AudioEarphoneCombo.Items.Add(new ComboBoxItem { Content = ear[i], Tag = i });
        }

        static void SelectByTag(ComboBox combo, object tag)
        {
            foreach (ComboBoxItem it in combo.Items)
                if (object.Equals(it.Tag, tag)) { combo.SelectedItem = it; return; }
        }

        void RefreshAudio()
        {
            BuildAudioCombos();
            loading = true;
            try
            {
                SelectByTag(AudioPlayOutCombo, Safe(() => SmartAudio.GetString(SmartAudio.PlayOutEffect, "Spatial"), "Spatial"));
                SelectByTag(AudioHeadphoneCombo, Safe(() => SmartAudio.GetString(SmartAudio.HeadphoneSoundEffect, "Spatial"), "Spatial"));
                SelectByTag(AudioStereoCombo, Safe(() => SmartAudio.GetInt(SmartAudio.StereoSoundStyle, 1), 1));
                SelectByTag(AudioDtsCombo, Safe(() => SmartAudio.GetInt(SmartAudio.DtsSoundStyle, 8), 8));
                SelectByTag(AudioEarphoneCombo, Safe(() => SmartAudio.GetInt(SmartAudio.EarphoneStyle, 0), 0));

                AudioPlayOutText.Text = Safe(() => SmartAudio.GetString(SmartAudio.PlayOutEffect, "—"), "—");
                AudioHeadphoneText.Text = Safe(() => SmartAudio.GetString(SmartAudio.HeadphoneSoundEffect, "—"), "—");
                AudioStereoText.Text = Safe(() => SmartAudio.GetInt(SmartAudio.StereoSoundStyle, -1).ToString(), "—");
                AudioDtsText.Text = Safe(() => SmartAudio.GetInt(SmartAudio.DtsSoundStyle, -1).ToString(), "—");
                AudioEarphoneText.Text = Safe(() => SmartAudio.GetInt(SmartAudio.EarphoneStyle, -1).ToString(), "—");
                AudioStatusText.Text = Safe(() => SmartAudio.Describe(), "—");
                AudioMsgText.Text = "—";
            }
            finally { loading = false; }
        }

        void AudioWrite(string name, object value, bool asInt)
        {
            string err = null;
            bool ok = asInt
                ? Safe(() => SmartAudio.SetInt(name, (int)value, out err), false)
                : Safe(() => SmartAudio.SetString(name, (string)value, out err), false);
            AudioMsgText.Text = ok ? ("已写入 " + name + " = " + value) : ("写入失败：" + (err ?? "未知"));
            AudioStatusText.Text = Safe(() => SmartAudio.Describe(), "—");
        }

        void AudioPlayOut_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || AudioPlayOutCombo.SelectedItem is not ComboBoxItem it) return;
            AudioWrite(SmartAudio.PlayOutEffect, (string)it.Tag, false);
            AudioPlayOutText.Text = (string)it.Tag;
        }

        void AudioHeadphone_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || AudioHeadphoneCombo.SelectedItem is not ComboBoxItem it) return;
            AudioWrite(SmartAudio.HeadphoneSoundEffect, (string)it.Tag, false);
            AudioHeadphoneText.Text = (string)it.Tag;
        }

        void AudioStereo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || AudioStereoCombo.SelectedItem is not ComboBoxItem it) return;
            AudioWrite(SmartAudio.StereoSoundStyle, (int)it.Tag, true);
            AudioStereoText.Text = it.Tag.ToString();
        }

        void AudioDts_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || AudioDtsCombo.SelectedItem is not ComboBoxItem it) return;
            AudioWrite(SmartAudio.DtsSoundStyle, (int)it.Tag, true);
            AudioDtsText.Text = it.Tag.ToString();
        }

        void AudioEarphone_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (loading || AudioEarphoneCombo.SelectedItem is not ComboBoxItem it) return;
            AudioWrite(SmartAudio.EarphoneStyle, (int)it.Tag, true);
            AudioEarphoneText.Text = it.Tag.ToString();
        }

        void AudioRefresh_Click(object sender, RoutedEventArgs e) { RefreshAudio(); }

        void AudioReset_Click(object sender, RoutedEventArgs e)
        {
            string err = null;
            bool ok = Safe(() => SmartAudio.SetString(SmartAudio.PlayOutEffect, "Spatial", out err), false)
                && Safe(() => SmartAudio.SetString(SmartAudio.HeadphoneSoundEffect, "Spatial", out err), false)
                && Safe(() => SmartAudio.SetInt(SmartAudio.StereoSoundStyle, 1, out err), false)
                && Safe(() => SmartAudio.SetInt(SmartAudio.DtsSoundStyle, 8, out err), false)
                && Safe(() => SmartAudio.SetInt(SmartAudio.EarphoneStyle, 0, out err), false);
            AudioMsgText.Text = ok ? "已恢复默认" : ("恢复失败：" + (err ?? "未知"));
            RefreshAudio();
            AudioMsgText.Text = ok ? "已恢复默认" : ("恢复失败：" + (err ?? "未知"));
        }

        // ------------------------------------------------------------------ 荣耀服务

        void RefreshHonor()
        {
            HonorStatusText.Text = "正在读取…";
            List<string> lines = new List<string>();
            var list = Safe(() => HonorServices.List(), null);
            if (list == null) { HonorStatusText.Text = "读取服务列表失败"; return; }
            if (list.Count == 0) { HonorStatusText.Text = "没有发现荣耀相关服务"; return; }
            foreach (HonorServiceInfo s in list) lines.Add(s.Line());
            HonorStatusText.Text = string.Join("\n", lines.ToArray());
        }

        void HonorRefresh_Click(object sender, RoutedEventArgs e)
        {
            RefreshHonor();
            HonorMsgText.Text = "已刷新";
        }

        async void HonorDisable_Click(object sender, RoutedEventArgs e)
        {
            HonorMsgText.Text = "正在禁用荣耀服务…";
            string report = "";
            bool ok = await Task.Run(() => { string r; bool b = HonorServices.Disable(out r); report = r; return b; });
            RefreshHonor();
            HonorMsgText.Text = ok ? "已禁用荣耀服务（可点「恢复荣耀服务」还原）" : "部分操作未完成，见下方报告";
            if (!string.IsNullOrEmpty(report)) HonorStatusText.Text = HonorStatusText.Text + "\n\n" + report;
        }

        async void HonorDisableKeepMagic_Click(object sender, RoutedEventArgs e)
        {
            HonorMsgText.Text = "正在关闭荣耀服务（保留 Magic 视界）…";
            string report = "";
            bool ok = await Task.Run(() => { string r; bool b = HonorServices.DisableKeepMagicView(out r); report = r; return b; });
            RefreshHonor();
            HonorMsgText.Text = ok ? "已关闭其余荣耀服务，Magic 视界 保持运行并已设为开机自启（可点「恢复荣耀服务」还原）" : "部分操作未完成，见下方报告";
            if (!string.IsNullOrEmpty(report)) HonorStatusText.Text = HonorStatusText.Text + "\n\n" + report;
        }

        async void HonorRestore_Click(object sender, RoutedEventArgs e)
        {
            HonorMsgText.Text = "正在恢复荣耀服务…";
            string report = "";
            bool ok = await Task.Run(() => { string r; bool b = HonorServices.Restore(out r); report = r; return b; });
            RefreshHonor();
            HonorMsgText.Text = ok ? "已恢复原版荣耀服务" : "部分操作未完成，见下方报告";
            if (!string.IsNullOrEmpty(report)) HonorStatusText.Text = HonorStatusText.Text + "\n\n" + report;
        }
    }
}
