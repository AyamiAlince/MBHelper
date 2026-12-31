using System;
using System.Threading;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace MBHelper.Settings
{
    public partial class App : Application
    {
        MainWindow window;

        public App()
        {
            InitializeComponent();
            UnhandledException += (s, e) => Log.Write("settings UI exception: " + e.Exception);
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            window = new MainWindow();
            window.Activate();
        }
    }

    public static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Config.InitPaths();

            // --locdump <path> prints the localisation table for all four languages (self-test)
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "--locdump")
                {
                    var sb = new System.Text.StringBuilder();
                    string[] samples = { "键盘背光", "背光超时", "自动", "语言", "界面语言", "简体中文", "English", "Русский", "繁體中文", "15 秒", "键盘背光", "背光模式" };
                    foreach (var lang in new[] { "zh-CN", "en", "ru", "zh-TW" })
                    {
                        Loc.Current = lang;
                        sb.AppendLine("[" + lang + "]");
                        foreach (var s in samples) sb.AppendLine("  " + s + " => " + Loc.T(s));
                    }
                    System.IO.File.WriteAllText(args[i + 1], sb.ToString());
                    return 0;
                }

            // --page <tag> selects a nav item (tools / cleanup / startup / apps / sysinfo / device / hw)
            string page = null;
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "--page") { page = args[i + 1]; break; }
            if (!string.IsNullOrEmpty(page)) Config.Load().Set("PendingPage", page);

            // one window only: a second launch brings the existing one to the front
            using var single = new Mutex(true, @"Local\MBHelper.Settings.SingleInstance", out bool created);
            if (!created)
            {
                Ipc.Signal(Ipc.ActivateSettings);
                return 0;
            }

            WinRT.ComWrappersSupport.InitializeComWrappers();
            Application.Start(p =>
            {
                var ctx = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
                SynchronizationContext.SetSynchronizationContext(ctx);
                _ = new App();
            });
            return 0;
        }
    }
}
