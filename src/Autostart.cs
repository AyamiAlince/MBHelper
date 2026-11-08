using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace MBHelper
{
    /// <summary>Elevated start at logon via Task Scheduler (no UAC prompt, no battery/time limits).</summary>
    static class Autostart
    {
        public const string TaskName = "MBHelper";

        public static bool IsElevated()
        {
            using (var id = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }

        static int Schtasks(string args, out string output)
        {
            var psi = new ProcessStartInfo("schtasks.exe", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (var p = Process.Start(psi))
            {
                output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit(15000);
                return p.ExitCode;
            }
        }

        public static bool IsInstalled()
        {
            string o;
            try { return Schtasks("/Query /TN \"" + TaskName + "\"", out o) == 0; }
            catch { return false; }
        }

        /// <param name="coreExe">Full path of MBHelper.exe (the tray core).</param>
        public static bool Install(string coreExe)
        {
            string user = WindowsIdentity.GetCurrent().Name;
            string xml =
"<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
"<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
"  <RegistrationInfo><Description>MBHelper: OSD, режимы питания и лимит заряда</Description></RegistrationInfo>\r\n" +
"  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + SecurityElement.Escape(user) + "</UserId><Delay>PT3S</Delay></LogonTrigger></Triggers>\r\n" +
"  <Principals><Principal id=\"Author\"><UserId>" + SecurityElement.Escape(user) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
"  <Settings>\r\n" +
"    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
"    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
"    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
"    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
"    <StartWhenAvailable>false</StartWhenAvailable>\r\n" +
"    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
"    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>\r\n" +
"    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
"    <Enabled>true</Enabled>\r\n" +
"    <Hidden>false</Hidden>\r\n" +
"    <RunOnlyIfIdle>false</RunOnlyIfIdle>\r\n" +
"    <WakeToRun>false</WakeToRun>\r\n" +
"    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
"    <Priority>5</Priority>\r\n" +
"  </Settings>\r\n" +
"  <Actions Context=\"Author\"><Exec><Command>" + SecurityElement.Escape(coreExe) + "</Command><Arguments>--tray</Arguments><WorkingDirectory>" + SecurityElement.Escape(Path.GetDirectoryName(coreExe)) + "</WorkingDirectory></Exec></Actions>\r\n" +
"</Task>\r\n";
            string tmp = Path.Combine(Path.GetTempPath(), "MBHelper-task.xml");
            File.WriteAllText(tmp, xml, Encoding.Unicode);
            try
            {
                string o;
                int rc = Schtasks("/Create /TN \"" + TaskName + "\" /XML \"" + tmp + "\" /F", out o);
                Log.Write("autostart install rc={0}: {1}", rc, o.Trim());
                return rc == 0;
            }
            finally { try { File.Delete(tmp); } catch { } }
        }

        public static bool Remove()
        {
            string o;
            int rc = Schtasks("/Delete /TN \"" + TaskName + "\" /F", out o);
            Log.Write("autostart remove rc={0}: {1}", rc, o.Trim());
            return rc == 0;
        }
    }

    /// <summary>Named events between the tray core (MBHelper.exe) and the settings window (MBHelper.Settings.exe).</summary>
    static class Ipc
    {
        public const string ShowSettings = "Local\\MBHelper.ShowSettings";       // -> core: open the settings window
        public const string ReloadConfig = "Local\\MBHelper.ReloadConfig";       // -> core: settings.ini changed
        public const string OsdDemo = "Local\\MBHelper.OsdDemo";                 // -> core: show sample OSDs
        public const string StateChanged = "Local\\MBHelper.StateChanged";       // -> settings: mode/limit changed by a hotkey
        public const string KeyPressed = "Local\\MBHelper.KeyPressed";           // -> settings: a Fn key was pressed (see KeyInfo.LastKeyFile)
        public const string ActivateSettings = "Local\\MBHelper.ActivateSettings"; // -> settings: bring window to front

        public static EventWaitHandle Create(string name)
        {
            return new EventWaitHandle(false, EventResetMode.AutoReset, name);
        }

        public static bool Signal(string name)
        {
            try
            {
                using (var e = EventWaitHandle.OpenExisting(name)) e.Set();
                return true;
            }
            catch { return false; }
        }

        /// <summary>Runs callback on a background thread every time one of the events is set.</summary>
        public static Thread Listen(EventWaitHandle[] events, Action<int> callback)
        {
            var t = new Thread(delegate ()
            {
                while (true)
                {
                    int i = WaitHandle.WaitAny(events);
                    try { callback(i); } catch (Exception ex) { Log.Write("ipc callback error: " + ex.Message); }
                }
            });
            t.IsBackground = true;
            t.Start();
            return t;
        }
    }
}
