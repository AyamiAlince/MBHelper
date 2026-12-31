using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace MBHelper
{
    /// <summary>One process row for the process / memory tools page.</summary>
    public sealed class ProcEntry
    {
        public int Pid;
        public string Name;
        public string Title;
        public long WorkingSet;        // bytes
        public double WorkingSetMb;    // MB, rounded to 1 decimal
        public double CpuPercent;      // sampled over ~200 ms (0 when unavailable)
        public double CpuSeconds;      // total processor time since start
        public bool HasWindow;
        public string Key { get { return Name + "#" + Pid; } }
    }

    /// <summary>
    /// User-mode process tools: top processes by memory (with a cheap CPU sample), kill,
    /// freeable-memory estimate, idle-process killer and working-set trimmer (psapi
    /// EmptyWorkingSet). Access-denied is handled per process; nothing throws.
    /// </summary>
    public static class ProcessTools
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(uint access, bool inheritHandle, int pid);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool TerminateProcess(IntPtr h, uint exitCode);
        [DllImport("psapi.dll")]
        static extern bool EmptyWorkingSet(IntPtr h);

        static readonly string[] ProtectedNames = new string[]
        {
            "System", "Idle", "Registry", "Memory Compression", "smss", "csrss", "wininit",
            "services", "lsass", "winlogon", "dwm", "fontdrvhost", "SystemSettings",
            "LogonUI", "WUDFHost", "SecurityHealthService", "MsMpEng", "spoolsv"
        };

        static bool IsProtectedName(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            foreach (string n in ProtectedNames)
                if (string.Equals(name, n, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static bool IsCurrentProcess(int pid)
        {
            try { return pid == Process.GetCurrentProcess().Id; } catch { return false; }
        }

        /// <summary>Free/available physical memory in bytes (GlobalMemoryStatusEx).</summary>
        public static long AvailPhysBytes()
        {
            try
            {
                var m = new MEMORYSTATUSEX();
                m.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref m)) return (long)m.ullAvailPhys;
            }
            catch { }
            return 0;
        }

        /// <summary>Total physical memory in bytes.</summary>
        public static long TotalPhysBytes()
        {
            try
            {
                var m = new MEMORYSTATUSEX();
                m.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref m)) return (long)m.ullTotalPhys;
            }
            catch { }
            return 0;
        }

        /// <summary>
        /// Top-n processes by working set (n &lt;= 0 → 50). Fills Pid, Name, Title, WorkingSet,
        /// WorkingSetMb, CpuPercent (sampled over ~200 ms; 0 when unreadable), CpuSeconds,
        /// HasWindow. Protected/system processes are included but flagged via HasWindow only;
        /// callers should use KillIdle for safe mass actions. Never throws.
        /// </summary>
        public static List<ProcEntry> Top(int n)
        {
            if (n <= 0) n = 50;
            var result = new List<ProcEntry>();
            var procs = new List<Process>();
            try
            {
                Process[] all = Process.GetProcesses();
                var rows = new List<ProcEntry>();
                int cores = Environment.ProcessorCount;
                if (cores <= 0) cores = 1;

                // first CPU sample
                var firstCpu = new Dictionary<int, TimeSpan>();
                foreach (Process p in all)
                {
                    try
                    {
                        rows.Add(MakeEntry(p, 0));
                        TimeSpan t;
                        if (TryTotalCpu(p, out t)) firstCpu[p.Id] = t;
                    }
                    catch { }
                }
                procs.AddRange(all);

                // tiny sample window for a CPU% estimate (cheap: one sleep)
                Stopwatch sw = Stopwatch.StartNew();
                System.Threading.Thread.Sleep(200);
                sw.Stop();
                double elapsed = sw.Elapsed.TotalSeconds;
                if (elapsed < 0.05) elapsed = 0.05;

                // second CPU sample, compute share of one core (percent of total capacity)
                var secondCpu = new Dictionary<int, TimeSpan>();
                foreach (Process p in all)
                {
                    try
                    {
                        TimeSpan t;
                        if (TryTotalCpu(p, out t)) secondCpu[p.Id] = t;
                    }
                    catch { }
                }
                foreach (ProcEntry row in rows)
                {
                    TimeSpan a, b;
                    if (firstCpu.TryGetValue(row.Pid, out a) && secondCpu.TryGetValue(row.Pid, out b))
                    {
                        double delta = (b - a).TotalSeconds;
                        if (delta < 0) delta = 0;
                        double pct = delta / elapsed / cores * 100.0;
                        if (pct < 0) pct = 0;
                        if (pct > 100) pct = 100;
                        row.CpuPercent = Math.Round(pct, 1);
                    }
                }

                rows.Sort(delegate(ProcEntry x, ProcEntry y)
                {
                    int c = y.WorkingSet.CompareTo(x.WorkingSet);
                    if (c != 0) return c;
                    return y.CpuPercent.CompareTo(x.CpuPercent);
                });
                for (int i = 0; i < rows.Count && i < n; i++) result.Add(rows[i]);
            }
            catch (Exception ex) { Log.Write("proc: top error: " + ex.Message); }
            finally
            {
                foreach (Process p in procs)
                {
                    try { p.Dispose(); } catch { }
                }
            }
            return result;
        }

        static ProcEntry MakeEntry(Process p, double cpuPercent)
        {
            var e = new ProcEntry();
            try
            {
                e.Pid = p.Id;
                e.Name = SafeName(p);
                bool hasWin = false;
                string title = "";
                try
                {
                    hasWin = p.MainWindowHandle != IntPtr.Zero;
                    if (hasWin) title = p.MainWindowTitle ?? "";
                }
                catch { }
                e.HasWindow = hasWin;
                e.Title = title;
                long ws = 0;
                try { ws = p.WorkingSet64; } catch { }
                e.WorkingSet = ws;
                e.WorkingSetMb = Math.Round(ws / 1048576.0, 1);
                TimeSpan t;
                if (TryTotalCpu(p, out t)) e.CpuSeconds = Math.Round(t.TotalSeconds, 2);
                e.CpuPercent = cpuPercent;
            }
            catch { }
            return e;
        }

        static string SafeName(Process p)
        {
            try { return p.ProcessName; } catch { return "?"; }
        }

        static bool TryTotalCpu(Process p, out TimeSpan t)
        {
            t = TimeSpan.Zero;
            try
            {
                t = p.TotalProcessorTime;
                return true;
            }
            catch { return false; }
        }

        /// <summary>
        /// Terminates the process (PROCESS_TERMINATE + TerminateProcess). Returns false when the
        /// handle cannot be opened (access denied / already exited) or the call fails.
        /// </summary>
        public static bool Kill(int pid)
        {
            if (pid <= 0) return false;
            if (IsCurrentProcess(pid)) return false;
            IntPtr h = IntPtr.Zero;
            try
            {
                h = OpenProcess(0x0001, false, pid); // PROCESS_TERMINATE
                if (h == IntPtr.Zero) return false;
                bool ok = TerminateProcess(h, 1);
                Log.Write("proc: kill {0}: {1}", pid, ok ? "ok" : "failed");
                return ok;
            }
            catch (Exception ex)
            {
                Log.Write("proc: kill {0} error: {1}", pid, ex.Message);
                return false;
            }
            finally
            {
                if (h != IntPtr.Zero) { try { CloseHandle(h); } catch { } }
            }
        }

        /// <summary>
        /// Bytes held by background processes that are safe candidates to close: no main window,
        /// not the current process, not a known system process. This is the memory KillIdle
        /// could reclaim at most (working sets of those processes).
        /// </summary>
        public static long FreeableBytes()
        {
            long total = 0;
            Process[] all = null;
            try
            {
                all = Process.GetProcesses();
                foreach (Process p in all)
                {
                    try
                    {
                        int pid = p.Id;
                        if (IsProtectedName(SafeName(p))) continue;
                        if (IsCurrentProcess(pid)) continue;
                        if (p.MainWindowHandle != IntPtr.Zero) continue;
                        total += p.WorkingSet64;
                    }
                    catch { }
                }
            }
            catch (Exception ex) { Log.Write("proc: freeable error: " + ex.Message); }
            finally
            {
                if (all != null) foreach (Process p in all) { try { p.Dispose(); } catch { } }
            }
            return total;
        }

        /// <summary>
        /// Kills every entry in the list that is idle: HasWindow == false, not the current
        /// process, not a protected system process, Pid &gt; 0. Returns the number actually
        /// terminated. Access-denied/failed kills are skipped and not counted.
        /// </summary>
        public static int KillIdle(List<ProcEntry> entries)
        {
            int killed = 0;
            if (entries == null) return 0;
            foreach (ProcEntry e in entries)
            {
                if (e == null) continue;
                try
                {
                    if (e.HasWindow) continue;
                    if (e.Pid <= 0) continue;
                    if (IsProtectedName(e.Name)) continue;
                    if (IsCurrentProcess(e.Pid)) continue;
                    if (Kill(e.Pid)) killed++;
                }
                catch { }
            }
            Log.Write("proc: kill idle: {0} terminated", killed);
            return killed;
        }

        /// <summary>
        /// Trims the working set of one process via psapi EmptyWorkingSet (pages go to standby /
        /// pagefile). Own-user processes need no admin; other-user/system processes need admin
        /// and return false when OpenProcess is denied. Never throws.
        /// </summary>
        public static bool TrimWorkingSet(int pid)
        {
            if (pid <= 0) return false;
            IntPtr h = IntPtr.Zero;
            try
            {
                // PROCESS_QUERY_INFORMATION (0x0400) | PROCESS_SET_QUOTA (0x0100)
                h = OpenProcess(0x0400 | 0x0100, false, pid);
                if (h == IntPtr.Zero)
                {
                    // retry with limited query info (Vista+)
                    h = OpenProcess(0x1000 | 0x0100, false, pid);
                }
                if (h == IntPtr.Zero) return false;
                return EmptyWorkingSet(h);
            }
            catch (Exception ex)
            {
                Log.Write("proc: trim {0} error: {1}", pid, ex.Message);
                return false;
            }
            finally
            {
                if (h != IntPtr.Zero) { try { CloseHandle(h); } catch { } }
            }
        }
    }
}
