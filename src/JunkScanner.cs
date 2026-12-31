using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

namespace MBHelper
{
    /// <summary>One cleanable junk location (a directory, a single cache file, or the Recycle Bin).</summary>
    public sealed class JunkItem
    {
        public string Path;
        public string Category;
        public string SizeText;
        public long Size;
        public bool NeedsAdmin;
        public bool IsRecycle;
    }

    /// <summary>One large file found under the user profile / other fixed drives.</summary>
    public sealed class BigFile
    {
        public string Path;
        public string Name;
        public long Size;
        public string SizeText;
    }

    /// <summary>
    /// Scan-only-then-apply junk cleaner. Scan() never deletes anything; Clean() only deletes
    /// inside the whitelisted junk roots (temp dirs, browser caches, update cache, thumbnails,
    /// prefetch, recycle bin) and silently skips files that are in use. All members are
    /// thread-safe and never throw.
    /// </summary>
    public static class JunkScanner
    {
        public const string RecycleCategory = "回收站";

        [StructLayout(LayoutKind.Sequential)]
        struct SHQUERYRBINFO
        {
            public uint cbSize;
            public long i64Size;
            public long i64NumItems;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHQueryRecycleBin(string root, ref SHQUERYRBINFO info);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern uint SHEmptyRecycleBin(IntPtr hwnd, string root, uint flags);

        static string WinDir()
        {
            string w = Environment.GetEnvironmentVariable("SystemRoot");
            if (string.IsNullOrEmpty(w)) w = @"C:\Windows";
            return w;
        }

        static string LocalAppData()
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        }

        static string ExplorerDir()
        {
            return Path.Combine(LocalAppData(), @"Microsoft\Windows\Explorer");
        }

        // ------------------------------------------------------------------ formatting

        /// <summary>Human readable size ("1.23 GB", "512 KB", "0 B").</summary>
        public static string FormatSize(long bytes)
        {
            try
            {
                if (bytes < 0) bytes = 0;
                if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
                double v = bytes;
                string[] units = new string[] { "KB", "MB", "GB", "TB" };
                int u = -1;
                do { v /= 1024.0; u++; } while (v >= 1024.0 && u < units.Length - 1);
                string fmt = v >= 100 ? "0" : (v >= 10 ? "0.0" : "0.00");
                return v.ToString(fmt, CultureInfo.InvariantCulture) + " " + units[u];
            }
            catch { return "0 B"; }
        }

        // ------------------------------------------------------------------ scan

        /// <summary>
        /// Lists every existing junk location with its current size. Read-only; never throws.
        /// Covers %TEMP%, Windows\Temp, Edge/Chrome/Firefox/INetCache caches, Recycle Bin,
        /// Windows Update download cache, thumbnail cache, prefetch, D3D shader cache, crash dumps.
        /// </summary>
        public static List<JunkItem> Scan()
        {
            var list = new List<JunkItem>();
            try
            {
                string la = LocalAppData();
                string win = WinDir();

                AddDir(list, Path.GetTempPath(), "用户临时文件", false);
                AddDir(list, Path.Combine(win, "Temp"), "Windows 临时文件", true);

                // Edge / Chrome: <LocalAppData>\...\User Data\<profile>\{Cache, Code Cache, GPUCache}
                AddBrowser(list, Path.Combine(la, @"Microsoft\Edge\User Data"), "浏览器缓存 (Edge)");
                AddBrowser(list, Path.Combine(la, @"Google\Chrome\User Data"), "浏览器缓存 (Chrome)");
                AddBrowser(list, Path.Combine(la, @"Google\Chrome Beta\User Data"), "浏览器缓存 (Chrome Beta)");
                AddBrowser(list, Path.Combine(la, @"BraveSoftware\Brave-Browser\User Data"), "浏览器缓存 (Brave)");

                // Firefox: <LocalAppData>\Mozilla\Firefox\Profiles\<profile>\cache2
                AddFirefox(list, Path.Combine(la, @"Mozilla\Firefox\Profiles"));

                AddDir(list, Path.Combine(la, @"Microsoft\Windows\INetCache"), "系统网络缓存", false);
                AddDir(list, Path.Combine(la, "D3DSCache"), "着色器缓存", false);
                AddDir(list, Path.Combine(la, "CrashDumps"), "崩溃转储", false);

                AddDir(list, Path.Combine(win, @"SoftwareDistribution\Download"), "Windows 更新缓存", true);

                // Thumbnail cache files (usually locked by Explorer; kept as individual file items).
                try
                {
                    string exp = ExplorerDir();
                    if (Directory.Exists(exp))
                    {
                        foreach (string f in Directory.GetFiles(exp, "thumbcache_*.db"))
                        {
                            try
                            {
                                var fi = new FileInfo(f);
                                var it = new JunkItem();
                                it.Path = f; it.Category = "缩略图缓存"; it.Size = fi.Length;
                                it.SizeText = FormatSize(fi.Length); it.NeedsAdmin = false;
                                if (it.Size > 0) list.Add(it);
                            }
                            catch { }
                        }
                    }
                }
                catch { }

                AddDir(list, Path.Combine(win, "Prefetch"), "预读取文件", true);

                // Recycle Bin (all drives)
                long rb = RecycleBytes();
                if (rb > 0)
                {
                    var it = new JunkItem();
                    it.Path = ""; it.Category = RecycleCategory; it.Size = rb;
                    it.SizeText = FormatSize(rb); it.IsRecycle = true;
                    list.Add(it);
                }
            }
            catch (Exception ex) { Log.Write("junk: scan error: " + ex.Message); }
            return list;
        }

        static void AddBrowser(List<JunkItem> list, string userData, string category)
        {
            try
            {
                if (!Directory.Exists(userData)) return;
                string[] profiles = Directory.GetDirectories(userData);
                foreach (string prof in profiles)
                {
                    AddDir(list, Path.Combine(prof, "Cache"), category, false);
                    AddDir(list, Path.Combine(prof, "Code Cache"), category, false);
                    AddDir(list, Path.Combine(prof, "GPUCache"), category, false);
                }
            }
            catch { }
        }

        static void AddFirefox(List<JunkItem> list, string profilesDir)
        {
            try
            {
                if (!Directory.Exists(profilesDir)) return;
                foreach (string prof in Directory.GetDirectories(profilesDir))
                    AddDir(list, Path.Combine(prof, "cache2"), "浏览器缓存 (Firefox)", false);
            }
            catch { }
        }

        static void AddDir(List<JunkItem> list, string dir, string category, bool needsAdmin)
        {
            try
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
                int files;
                long size = DirSize(dir, out files);
                if (size <= 0) return;
                var it = new JunkItem();
                it.Path = dir; it.Category = category; it.Size = size;
                it.SizeText = FormatSize(size); it.NeedsAdmin = needsAdmin;
                list.Add(it);
            }
            catch { }
        }

        /// <summary>Recursive size of a directory; reparse points skipped, unreadable dirs swallowed.</summary>
        static long DirSize(string dir, out int files)
        {
            long total = 0; files = 0;
            var stack = new Stack<string>();
            try { stack.Push(dir); } catch { return 0; }
            while (stack.Count > 0)
            {
                string cur = stack.Pop();
                try
                {
                    string[] fs = Directory.GetFiles(cur);
                    foreach (string f in fs)
                    {
                        try { total += new FileInfo(f).Length; files++; } catch { }
                    }
                    string[] ds = Directory.GetDirectories(cur);
                    foreach (string d in ds)
                    {
                        try
                        {
                            FileAttributes attr = File.GetAttributes(d);
                            if ((attr & FileAttributes.ReparsePoint) != 0) continue;
                            stack.Push(d);
                        }
                        catch { }
                    }
                }
                catch { }
            }
            return total;
        }

        // ------------------------------------------------------------------ totals / clean

        /// <summary>Sum of Size over the given items (null-safe).</summary>
        public static long TotalBytes(List<JunkItem> items)
        {
            long total = 0;
            if (items == null) return 0;
            foreach (JunkItem it in items)
            {
                if (it == null) continue;
                if (it.Size > 0) total += it.Size;
            }
            return total;
        }

        /// <summary>
        /// Deletes the given scanned junk items. Only paths under the known junk whitelist are
        /// touched; files in use are skipped silently; reparse points are never followed.
        /// Returns bytes freed as int (clamped to int.MaxValue); 0 on nothing freed.
        /// </summary>
        public static int Clean(List<JunkItem> items)
        {
            long freed = 0;
            if (items == null) return 0;
            foreach (JunkItem it in items)
            {
                if (it == null) continue;
                try
                {
                    if (it.IsRecycle || string.Equals(it.Category, RecycleCategory, StringComparison.Ordinal))
                    {
                        long before = RecycleBytes();
                        EmptyRecycle();
                        long after = RecycleBytes();
                        long delta = before - after;
                        if (delta > 0) freed += delta;
                        Log.Write("junk: clean recycle bin, freed={0}", delta);
                        continue;
                    }
                    string p = it.Path;
                    if (string.IsNullOrEmpty(p)) continue;
                    p = Path.GetFullPath(p);
                    if (!IsKnownJunkPath(p))
                    {
                        Log.Write("junk: clean skip non-junk path {0}", p);
                        continue;
                    }
                    if (File.Exists(p))
                    {
                        long len = 0;
                        try { len = new FileInfo(p).Length; } catch { }
                        if (DeleteFile(p)) freed += len;
                    }
                    else if (Directory.Exists(p))
                    {
                        freed += CleanDirectory(p);
                    }
                }
                catch (Exception ex) { Log.Write("junk: clean {0}: {1}", it.Path, ex.Message); }
            }
            Log.Write("junk: clean done, freed={0}", freed);
            return freed > int.MaxValue ? int.MaxValue : (int)freed;
        }

        /// <summary>Empties the Recycle Bin for all drives without confirmation.</summary>
        public static void EmptyRecycle()
        {
            try { SHEmptyRecycleBin(IntPtr.Zero, null, 0x7); } // NOCONFIRM | NOPROGRESS | NOSOUND
            catch (Exception ex) { Log.Write("junk: empty recycle: " + ex.Message); }
        }

        /// <summary>Current Recycle Bin size in bytes (0 if unavailable).</summary>
        public static long RecycleBytes()
        {
            try
            {
                var info = new SHQUERYRBINFO();
                info.cbSize = (uint)Marshal.SizeOf(typeof(SHQUERYRBINFO));
                if (SHQueryRecycleBin(null, ref info) == 0) return info.i64Size;
            }
            catch { }
            return 0;
        }

        // Whitelist: every root that Scan() can produce.
        static List<string> KnownRoots()
        {
            var roots = new List<string>();
            string la = LocalAppData();
            string win = WinDir();
            try { roots.Add(Path.GetFullPath(Path.GetTempPath())); } catch { }
            try { roots.Add(Path.GetFullPath(Path.Combine(win, "Temp"))); } catch { }
            try { roots.Add(Path.GetFullPath(Path.Combine(win, @"SoftwareDistribution\Download"))); } catch { }
            try { roots.Add(Path.GetFullPath(Path.Combine(win, "Prefetch"))); } catch { }
            try { roots.Add(Path.GetFullPath(Path.Combine(la, @"Microsoft\Windows\INetCache"))); } catch { }
            try { roots.Add(Path.GetFullPath(Path.Combine(la, "D3DSCache"))); } catch { }
            try { roots.Add(Path.GetFullPath(Path.Combine(la, "CrashDumps"))); } catch { }
            try { roots.Add(Path.GetFullPath(Path.Combine(la, @"Mozilla\Firefox\Profiles"))); } catch { }
            try { roots.Add(Path.GetFullPath(Path.Combine(la, @"Microsoft\Edge\User Data"))); } catch { }
            try { roots.Add(Path.GetFullPath(Path.Combine(la, @"Google\Chrome\User Data"))); } catch { }
            try { roots.Add(Path.GetFullPath(Path.Combine(la, @"Google\Chrome Beta\User Data"))); } catch { }
            try { roots.Add(Path.GetFullPath(Path.Combine(la, @"BraveSoftware\Brave-Browser\User Data"))); } catch { }
            return roots;
        }

        static bool IsKnownJunkPath(string fullPath)
        {
            try
            {
                string p = fullPath.TrimEnd('\\');
                // thumbnail cache files live in the Explorer folder
                string exp = Path.GetFullPath(ExplorerDir()).TrimEnd('\\');
                if (string.Equals(Path.GetDirectoryName(p), exp, StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFileName(p).StartsWith("thumbcache_", StringComparison.OrdinalIgnoreCase) &&
                    p.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
                    return true;
                foreach (string r in KnownRoots())
                {
                    string root = r.TrimEnd('\\');
                    if (string.Equals(p, root, StringComparison.OrdinalIgnoreCase)) return true;
                    if (p.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) return true;
                }
            }
            catch { }
            return false;
        }

        static long CleanDirectory(string root)
        {
            long freed = 0;
            var stack = new Stack<string>();
            var dirsSeen = new List<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                string cur = stack.Pop();
                try
                {
                    string[] files = Directory.GetFiles(cur);
                    foreach (string f in files)
                    {
                        try
                        {
                            FileAttributes attr = File.GetAttributes(f);
                            if ((attr & FileAttributes.ReparsePoint) != 0) continue;
                            long len = new FileInfo(f).Length;
                            if (DeleteFile(f)) freed += len;
                        }
                        catch { }
                    }
                }
                catch { }
                try
                {
                    string[] dirs = Directory.GetDirectories(cur);
                    foreach (string d in dirs)
                    {
                        try
                        {
                            FileAttributes attr = File.GetAttributes(d);
                            if ((attr & FileAttributes.ReparsePoint) != 0) continue;
                            stack.Push(d);
                            dirsSeen.Add(d);
                        }
                        catch { }
                    }
                }
                catch { }
            }
            // remove now-empty sub directories, deepest first (root itself is kept)
            for (int i = dirsSeen.Count - 1; i >= 0; i--)
            {
                try { Directory.Delete(dirsSeen[i], false); } catch { }
            }
            return freed;
        }

        static bool DeleteFile(string f)
        {
            try { File.Delete(f); return true; }
            catch (UnauthorizedAccessException)
            {
                try
                {
                    File.SetAttributes(f, FileAttributes.Normal);
                    File.Delete(f);
                    return true;
                }
                catch { return false; }
            }
            catch { return false; } // in use / locked: skip silently
        }

        // ------------------------------------------------------------------ big files

        /// <summary>
        /// Top-N files with Size >= minBytes under the user profile and the root of every other
        /// fixed drive. Skips system dirs ($Recycle.Bin, System Volume Information, Windows,
        /// Program Files, ProgramData, ...) and reparse points. Never deletes anything.
        /// </summary>
        public static List<BigFile> BigFiles(long minBytes, int top)
        {
            var result = new List<BigFile>();
            try
            {
                if (minBytes < 0) minBytes = 0;
                if (top <= 0) top = 200;

                var roots = new List<string>();
                try
                {
                    string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    if (!string.IsNullOrEmpty(profile) && Directory.Exists(profile)) roots.Add(profile);
                }
                catch { }

                try
                {
                    string sysRoot = Path.GetPathRoot(WinDir());
                    foreach (DriveInfo di in DriveInfo.GetDrives())
                    {
                        try
                        {
                            if (di.DriveType != DriveType.Fixed || !di.IsReady) continue;
                            string r = di.RootDirectory.FullName;
                            if (!string.IsNullOrEmpty(sysRoot) && string.Equals(r, sysRoot, StringComparison.OrdinalIgnoreCase)) continue;
                            roots.Add(r);
                        }
                        catch { }
                    }
                }
                catch { }

                var skip = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                skip.Add("$Recycle.Bin");
                skip.Add("System Volume Information");
                skip.Add("Windows");
                skip.Add("Program Files");
                skip.Add("Program Files (x86)");
                skip.Add("ProgramData");
                skip.Add("$WinREAgent");
                skip.Add("Recovery");
                skip.Add("PerfLogs");
                skip.Add("Config.Msi");
                skip.Add("MSOCache");
                skip.Add("Windows.old");
                skip.Add("OneDriveTemp");

                var best = new List<BigFile>(); // ascending by Size, max 'top' entries
                foreach (string root in roots) ScanBig(root, minBytes, top, best, skip);
                best.Sort(delegate(BigFile a, BigFile b) { return b.Size.CompareTo(a.Size); });
                result = best;
            }
            catch (Exception ex) { Log.Write("bigfiles: " + ex.Message); }
            return result;
        }

        static void ScanBig(string root, long minBytes, int top, List<BigFile> best, HashSet<string> skipRootNames)
        {
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                string cur = stack.Pop();
                try
                {
                    string[] files = Directory.GetFiles(cur);
                    foreach (string f in files)
                    {
                        try
                        {
                            var fi = new FileInfo(f);
                            long len = fi.Length;
                            if (len < minBytes) continue;
                            var bf = new BigFile();
                            bf.Path = f; bf.Name = fi.Name; bf.Size = len; bf.SizeText = FormatSize(len);
                            Offer(best, top, bf);
                        }
                        catch { }
                    }
                }
                catch { }

                bool rootLevel = IsDriveRoot(cur);
                try
                {
                    string[] dirs = Directory.GetDirectories(cur);
                    foreach (string d in dirs)
                    {
                        try
                        {
                            FileAttributes attr = File.GetAttributes(d);
                            if ((attr & FileAttributes.ReparsePoint) != 0) continue;
                            if ((attr & FileAttributes.System) != 0) continue;
                            if (rootLevel && skipRootNames.Contains(Path.GetFileName(d))) continue;
                            stack.Push(d);
                        }
                        catch { }
                    }
                }
                catch { }
            }
        }

        static bool IsDriveRoot(string p)
        {
            try { return string.Equals(Path.GetPathRoot(p), p, StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        static void Offer(List<BigFile> best, int top, BigFile f)
        {
            int lo = 0, hi = best.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (best[mid].Size < f.Size) lo = mid + 1; else hi = mid;
            }
            if (best.Count >= top && lo == 0) return; // no larger than the smallest kept one
            best.Insert(lo, f);
            if (best.Count > top) best.RemoveAt(0);
        }
    }
}
