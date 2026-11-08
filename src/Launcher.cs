using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace MBHelper
{
    /// <summary>
    /// Starts programs/links chosen for a key WITHOUT the core's administrator rights:
    /// the request is handed to the user's Explorer through the desktop folder view
    /// (IShellWindows → IShellBrowser → IShellView → IShellDispatch2.ShellExecute), so the
    /// program runs exactly as if it was launched from Explorer.
    /// </summary>
    static class Launcher
    {
        [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IServiceProvider
        {
            [PreserveSig] int QueryService(ref Guid service, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
        }

        [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellBrowser
        {
            void GetWindow(out IntPtr hwnd);
            void ContextSensitiveHelp(bool enter);
            void InsertMenusSB(IntPtr shared, IntPtr widths);
            void SetMenuSB(IntPtr shared, IntPtr oleMenu, IntPtr activeObject);
            void RemoveMenusSB(IntPtr shared);
            void SetStatusTextSB([MarshalAs(UnmanagedType.LPWStr)] string text);
            void EnableModelessSB(bool enable);
            void TranslateAcceleratorSB(IntPtr msg, short id);
            void BrowseObject(IntPtr pidl, uint flags);
            void GetViewStateStream(uint mode, out IntPtr stream);
            void GetControlWindow(uint id, out IntPtr hwnd);
            void SendControlMsg(uint id, uint msg, IntPtr wparam, IntPtr lparam, out IntPtr result);
            void QueryActiveShellView([MarshalAs(UnmanagedType.Interface)] out IShellView view);
        }

        [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellView
        {
            void GetWindow(out IntPtr hwnd);
            void ContextSensitiveHelp(bool enter);
            [PreserveSig] int TranslateAccelerator(IntPtr msg);
            void EnableModeless(bool enable);
            void UIActivate(uint state);
            void Refresh();
            void CreateViewWindow(IntPtr previous, IntPtr folderSettings, IntPtr browser, IntPtr rect, out IntPtr hwnd);
            void DestroyViewWindow();
            void GetCurrentInfo(IntPtr folderSettings);
            void AddPropertySheetPages(uint reserved, IntPtr callback, IntPtr lparam);
            void SaveViewState();
            void SelectItem(IntPtr pidl, uint flags);
            void GetItemObject(uint item, ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
        }

        [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface IShellWindows
        {
            int Count { get; }
            [return: MarshalAs(UnmanagedType.IDispatch)] object Item(object index);
            [return: MarshalAs(UnmanagedType.IUnknown)] object _NewEnum();
            int Register([MarshalAs(UnmanagedType.IDispatch)] object disp, int hwnd, int swClass);
            int RegisterPending(int threadId, ref object loc, ref object locRoot, int swClass);
            void Revoke(int cookie);
            void OnNavigate(int cookie, ref object loc);
            void OnActivated(int cookie, bool active);
            [return: MarshalAs(UnmanagedType.IDispatch)] object FindWindowSW(ref object loc, ref object locRoot, int swClass, out int hwnd, int options);
        }

        const int SWC_DESKTOP = 8, SWFO_NEEDDISPATCH = 1, SVGIO_BACKGROUND = 0;
        static Guid SID_STopLevelBrowser = new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");
        static Guid IID_IShellBrowser = new Guid("000214E2-0000-0000-C000-000000000046");
        static Guid IID_IDispatch = new Guid("00020400-0000-0000-C000-000000000046");

        /// <summary>Opens a program, file, folder or URL with the user's normal (non-admin) rights.</summary>
        public static bool Run(string target, string args)
        {
            target = Environment.ExpandEnvironmentVariables((target ?? "").Trim().Trim('"'));
            args = args ?? "";
            if (target.Length == 0) return false;
            string dir = "";
            try { if (File.Exists(target)) dir = Path.GetDirectoryName(target); } catch { }

            try
            {
                var shellWindows = (IShellWindows)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")));
                object loc = 0, root = null; // CSIDL_DESKTOP
                int hwnd;
                object desktop = shellWindows.FindWindowSW(ref loc, ref root, SWC_DESKTOP, out hwnd, SWFO_NEEDDISPATCH);
                object browserObj;
                Marshal.ThrowExceptionForHR(((IServiceProvider)desktop).QueryService(ref SID_STopLevelBrowser, ref IID_IShellBrowser, out browserObj));
                IShellView view;
                ((IShellBrowser)browserObj).QueryActiveShellView(out view);
                object folderView;
                view.GetItemObject(SVGIO_BACKGROUND, ref IID_IDispatch, out folderView);
                object app = folderView.GetType().InvokeMember("Application", BindingFlags.GetProperty, null, folderView, null);
                app.GetType().InvokeMember("ShellExecute", BindingFlags.InvokeMethod, null, app, new object[] { target, args, dir, "open", 1 });
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("unelevated launch failed ({0}), using explorer.exe", ex.Message);
            }

            try
            {
                // explorer.exe hands the item to the running (non-elevated) shell; it cannot pass arguments
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + target + "\"") { UseShellExecute = false });
                if (args.Length > 0) Log.Write("arguments ignored for {0}", target);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("launch '{0}' failed: {1}", target, ex.Message);
                return false;
            }
        }
    }
}
