using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace MBHelper
{
    /// <summary>One matched popup window.</summary>
    public sealed class PopupEvent
    {
        public DateTime Time;
        public int Pid;
        public string Process = "";
        public string Title = "";
        public string ClassName = "";
        public string Action = "";
        public bool Closed;
    }

    /// <summary>One rule line: 进程名|标题关键词|动作 (action: hide=隐藏, close=发 WM_CLOSE, log=只记录).</summary>
    public sealed class PopupRule
    {
        public string Process = "*";
        public string Title = "";
        public string ClassName = "";
        public string Action = "hide";
        public string Raw = "";
    }

    /// <summary>
    /// Rule based popup guard (doc 06c §8). Hooks top-level window create/show on the desktop and
    /// hides/closes/logs windows matching the blocklist. Default OFF; never throws out of its API.
    /// Note: the callback arrives on the thread that installed the hook and has a message loop.
    /// </summary>
    public static class PopupGuard
    {
        // ---- WinEvent constants ----
        const uint EVENT_OBJECT_CREATE = 0x8000;
        const uint EVENT_OBJECT_SHOW = 0x8002;
        const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        const uint WINEVENT_OUTOFCONTEXT = 0x0000;
        const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
        const uint OBJID_WINDOW = 0;
        const uint CHILDID_SELF = 0;
        const uint WM_CLOSE = 0x0010;
        const int SW_HIDE = 0;
        const int GWL_STYLE = -16;
        const int GWL_EXSTYLE = -20;
        const int WS_CHILD = 0x40000000;
        const int WS_EX_TOOLWINDOW = 0x00000080;
        const int GA_ROOT = 2;
        const int MaxRecent = 50;
        const int MaxTitle = 512;

        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

        [DllImport("user32.dll", SetLastError = true)]
        static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr hmod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll", EntryPoint = "GetWindowLong")] static extern int GetWindowLong(IntPtr h, int index);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

        static readonly object sync = new object();
        static readonly object listSync = new object();
        static IntPtr hookCreate = IntPtr.Zero;
        static IntPtr hookShow = IntPtr.Zero;
        static WinEventProc proc;                      // kept alive so the GC cannot collect the delegate
        static readonly List<PopupRule> rules = new List<PopupRule>();
        static readonly Queue<PopupEvent> recent = new Queue<PopupEvent>();
        static readonly Dictionary<IntPtr, long> recentHwnd = new Dictionary<IntPtr, long>();
        static readonly Dictionary<int, string> procNames = new Dictionary<int, string>();
        static readonly Dictionary<string, DateTime> procMissAt = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> whitelist = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "ShellExperienceHost", "SearchHost", "StartMenuExperienceHost",
            "MBHelper", "MBHelper.Settings", "dwm", "TextInputHost"
        };
        static volatile int blockedCount;
        static bool rulesLoaded;
        static DateTime lastPrune = DateTime.MinValue;

        /// <summary>Processes never matched (case-insensitive).</summary>
        public static HashSet<string> Whitelist { get { return whitelist; } }

        /// <summary>Number of windows hidden/closed since Start().</summary>
        public static int BlockedCount { get { return blockedCount; } }

        /// <summary>Rule file path: configured PopupRules, else %LOCALAPPDATA%\MBHelper\popup_rules.txt.</summary>
        public static string DefaultRulesPath()
        {
            try
            {
                if (Config.FilePath != null)
                {
                    string configured = Config.Load().Get("PopupRules");
                    if (!string.IsNullOrEmpty(configured)) return configured;
                }
                string dir = Config.Dir;
                if (string.IsNullOrEmpty(dir))
                    dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MBHelper");
                return Path.Combine(dir, "popup_rules.txt");
            }
            catch
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MBHelper", "popup_rules.txt");
            }
        }

        /// <summary>Reads rules from the default rules file. Missing file leaves the rule list empty.</summary>
        public static void LoadRules()
        {
            LoadRules(DefaultRulesPath());
        }

        /// <summary>Reads rules from a file: 进程名|标题关键词|动作 (title and class may use *).</summary>
        public static void LoadRules(string path)
        {
            try
            {
                var parsed = new List<PopupRule>();
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        string line = lines[i].Trim();
                        if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                        string[] p = line.Split('|');
                        string act = p.Length > 2 ? p[2].Trim().ToLowerInvariant() : "hide";
                        if (act != "hide" && act != "close" && act != "log") act = "hide";
                        var r = new PopupRule();
                        r.Process = p.Length > 0 ? p[0].Trim() : "*";
                        if (r.Process.Length == 0) r.Process = "*";
                        r.Title = p.Length > 1 ? p[1].Trim() : "";
                        // Optional 4th field: window class pattern
                        r.ClassName = p.Length > 3 ? p[3].Trim() : "";
                        r.Action = act;
                        r.Raw = line;
                        parsed.Add(r);
                    }
                }
                lock (listSync)
                {
                    rules.Clear();
                    rules.AddRange(parsed);
                    rulesLoaded = true;
                }
                Log.Write("popupguard: loaded {0} rules from {1}", parsed.Count, path ?? "");
            }
            catch (Exception ex)
            {
                Log.Write("popupguard: LoadRules failed: " + ex.Message);
            }
        }

        /// <summary>True while the WinEvent hook is installed.</summary>
        public static bool Running
        {
            get { return hookCreate != IntPtr.Zero || hookShow != IntPtr.Zero; }
        }

        /// <summary>Last 50 matched popups, newest last (copy).</summary>
        public static List<PopupEvent> Recent
        {
            get
            {
                lock (listSync) { return new List<PopupEvent>(recent); }
            }
        }

        /// <summary>Installs the desktop WinEvent hooks. Safe to call repeatedly; false on failure.</summary>
        public static bool Start()
        {
            try
            {
                lock (sync)
                {
                    if (Running) return true;
                    if (!rulesLoaded) LoadRules();
                    proc = OnWinEvent;   // keep the delegate rooted for the lifetime of the hook
                    hookCreate = SetWinEventHook(EVENT_OBJECT_CREATE, EVENT_OBJECT_CREATE, IntPtr.Zero, proc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
                    hookShow = SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, IntPtr.Zero, proc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
                    if (hookCreate == IntPtr.Zero && hookShow == IntPtr.Zero)
                    {
                        proc = null;
                        Log.Write("popupguard: SetWinEventHook failed: {0}", Marshal.GetLastWin32Error());
                        return false;
                    }
                    Log.Write("popupguard: started hooks={0}/{1} rules={2}", hookCreate, hookShow, rules.Count);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Log.Write("popupguard: start failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>Removes the hooks. Safe to call when not running.</summary>
        public static void Stop()
        {
            try
            {
                lock (sync)
                {
                    if (hookCreate != IntPtr.Zero) { UnhookWinEvent(hookCreate); hookCreate = IntPtr.Zero; }
                    if (hookShow != IntPtr.Zero) { UnhookWinEvent(hookShow); hookShow = IntPtr.Zero; }
                    proc = null;
                    procNames.Clear();
                    recentHwnd.Clear();
                    Log.Write("popupguard: stopped");
                }
            }
            catch (Exception ex)
            {
                Log.Write("popupguard: stop failed: " + ex.Message);
            }
        }

        // ------------------------------------------------------------------ hook callback

        static void OnWinEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            // Must be fast and re-entrant safe: swallow everything, do minimal work on non-window events.
            try
            {
                if (hwnd == IntPtr.Zero) return;
                if (idObject != (int)OBJID_WINDOW || idChild != (int)CHILDID_SELF) return;
                // Only top-level, visible, non-tool windows that belong to another process.
                if (GetAncestor(hwnd, GA_ROOT) != hwnd) return;
                int style = GetWindowLong(hwnd, GWL_STYLE);
                if ((style & WS_CHILD) != 0) return;
                int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0) return;
                if (!IsWindowVisible(hwnd)) return;

                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid == 0 || pid == (uint)Process.GetCurrentProcess().Id) return;

                // Cheap dedupe: a window shown several times within 1 s is handled once.
                long nowTicks = DateTime.UtcNow.Ticks;
                lock (recentHwnd)
                {
                    long last;
                    if (recentHwnd.TryGetValue(hwnd, out last) && nowTicks - last < TimeSpan.TicksPerSecond) return;
                    recentHwnd[hwnd] = nowTicks;
                }

                string procName = ProcName((int)pid);
                if (procName.Length == 0 || whitelist.Contains(procName)) return;

                var sb = new StringBuilder(MaxTitle + 1);
                GetWindowText(hwnd, sb, MaxTitle);
                string title = sb.ToString();
                if (title.Length == 0) return;

                List<PopupRule> snapshot;
                lock (listSync) { snapshot = new List<PopupRule>(rules); }

                for (int i = 0; i < snapshot.Count; i++)
                {
                    PopupRule r = snapshot[i];
                    if (!Wildcard(r.Process, procName)) continue;
                    if (r.Title.Length > 0 && !Wildcard(r.Title, title)) continue;
                    if (r.ClassName.Length > 0)
                    {
                        var csb = new StringBuilder(256);
                        GetClassName(hwnd, csb, 256);
                        if (!Wildcard(r.ClassName, csb.ToString())) continue;
                    }
                    Apply(hwnd, (int)pid, procName, title, r.Action);
                    break;
                }
            }
            catch (Exception ex)
            {
                try { Log.Write("popupguard: callback error: " + ex.Message); } catch { }
            }
        }

        static void Apply(IntPtr hwnd, int pid, string procName, string title, string action)
        {
            bool closed = false;
            try
            {
                if (!IsWindow(hwnd)) return;
                if (action == "close")
                {
                    PostMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                    closed = true;
                }
                else if (action == "hide")
                {
                    ShowWindow(hwnd, SW_HIDE);
                    closed = true;
                }
                if (closed) { lock (listSync) { blockedCount++; } }
                var e = new PopupEvent();
                e.Time = DateTime.Now;
                e.Pid = pid;
                e.Process = procName;
                e.Title = title;
                e.Action = action;
                e.Closed = closed;
                PushRecent(e);
                Log.Write("popupguard: {0} [{1}] \"{2}\" -> {3}", procName, pid, title, action);
            }
            catch (Exception ex)
            {
                try { Log.Write("popupguard: apply error: " + ex.Message); } catch { }
            }
        }

        static void PushRecent(PopupEvent e)
        {
            lock (listSync)
            {
                recent.Enqueue(e);
                while (recent.Count > MaxRecent) recent.Dequeue();
            }
        }

        static string ProcName(int pid)
        {
            lock (procNames)
            {
                string name;
                if (procNames.TryGetValue(pid, out name)) return name;
            }
            string found = "";
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    found = p.ProcessName ?? "";
                    try { p.Refresh(); } catch { }
                }
            }
            catch
            {
                // Process may have exited or be inaccessible; negative-cache briefly to avoid hammering.
                lock (procNames)
                {
                    DateTime at;
                    if (procMissAt.TryGetValue(pid.ToString(), out at) && (DateTime.UtcNow - at).TotalSeconds < 5) return "";
                    procMissAt[pid.ToString()] = DateTime.UtcNow;
                }
                return "";
            }
            lock (procNames)
            {
                if (procNames.Count > 512) procNames.Clear();
                procNames[pid] = found;
            }
            return found;
        }

        /// <summary>Simple * wildcard matcher (case-insensitive); pattern == "" or "*" matches anything.</summary>
        public static bool Wildcard(string pattern, string text)
        {
            if (string.IsNullOrEmpty(pattern) || pattern == "*") return true;
            if (text == null) text = "";
            // Split on '*' and match segments in order (adapter-style glob).
            string[] parts = pattern.Split('*');
            int pos = 0;
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part.Length == 0)
                {
                    if (i == parts.Length - 1) return true;      // trailing '*'
                    continue;                                     // leading or repeated '*'
                }
                int idx = text.IndexOf(part, pos, StringComparison.OrdinalIgnoreCase);
                if (idx < 0) return false;
                if (i == 0 && idx != 0) return false;            // no leading '*' -> must anchor at start
                pos = idx + part.Length;
            }
            if (parts[parts.Length - 1].Length > 0 && pos != text.Length) return false;  // no trailing '*' -> anchor at end
            return true;
        }
    }
}
