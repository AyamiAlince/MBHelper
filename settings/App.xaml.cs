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
