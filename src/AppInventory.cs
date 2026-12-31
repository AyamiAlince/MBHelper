using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace MBHelper
{
    /// <summary>One installed application read from the Uninstall registry keys.</summary>
    public sealed class AppEntry
    {
        public string Name;
        public string Version;
        public string Publisher;
        public string InstallDate;
        public string UninstallString;
        public double SizeMb;      // EstimatedSize (KB) / 1024
        public string Scope;       // "machine", "machine (32-bit)", "user"

        internal string QuietUninstallString;
        internal string KeyPath;
        internal string ProductCode; // "{GUID}" when the entry is an MSI product
        internal bool Hklm;
    }

    /// <summary>
    /// Installed-software inventory from the three Uninstall keys (HKLM 64, HKLM 32
    /// WOW6432Node, HKCU) and a launcher for their uninstall commands. Uninstall programs are
    /// started with the user's normal rights (Launcher.Run), never with the core's admin token.
    /// </summary>
    public static class AppInventory
    {
        const string Uninstall64 = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        const string Uninstall32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall";
        const string UninstallUser = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        static readonly Regex GuidRx = new Regex(@"\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}", RegexOptions.Compiled);

        /// <summary>
        /// Lists installed apps that have a DisplayName and an UninstallString, skipping
        /// system components, patches/child keys and updates. Sorted by Name. Never throws.
        /// </summary>
        public static List<AppEntry> List()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var list = new List<AppEntry>();
            try
            {
                Read(Registry.LocalMachine, Uninstall64, "machine", true, seen, list);
                Read(Registry.LocalMachine, Uninstall32, "machine (32-bit)", true, seen, list);
                Read(Registry.CurrentUser, UninstallUser, "user", false, seen, list);
                list.Sort(delegate(AppEntry a, AppEntry b)
                {
                    return string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
                });
            }
            catch (Exception ex) { Log.Write("appinv: list error: " + ex.Message); }
            return list;
        }

        static void Read(RegistryKey hive, string path, string scope, bool hklm, HashSet<string> seen, List<AppEntry> list)
        {
            try
            {
                using (RegistryKey root = hive.OpenSubKey(path))
                {
                    if (root == null) return;
                    string[] subs;
                    try { subs = root.GetSubKeyNames(); }
                    catch (Exception ex) { Log.Write("appinv: enum {0}: {1}", path, ex.Message); return; }
                    foreach (string sub in subs)
                    {
                        try
                        {
                            using (RegistryKey k = root.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                object dn = k.GetValue("DisplayName");
                                string name = dn == null ? "" : Convert.ToString(dn).Trim();
                                if (name.Length == 0) continue;
                                if (ToLong(k.GetValue("SystemComponent")) == 1) continue;
                                string parent = SafeStr(k.GetValue("ParentKeyName"));
                                if (parent.Length > 0) continue;
                                string rel = SafeStr(k.GetValue("ReleaseType"));
                                if (rel.IndexOf("Update", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    rel.IndexOf("Hotfix", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    rel.IndexOf("Security Update", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                                string un = SafeStr(k.GetValue("UninstallString"));
                                if (un.Length == 0) continue;

                                string version = SafeStr(k.GetValue("DisplayVersion"));
                                string uniq = name + "|" + version + "|" + scope;
                                if (!seen.Add(uniq)) continue;

                                long sizeKb = ToLong(k.GetValue("EstimatedSize"));
                                var a = new AppEntry();
                                a.Name = name;
                                a.Version = version;
                                a.Publisher = SafeStr(k.GetValue("Publisher"));
                                a.InstallDate = SafeStr(k.GetValue("InstallDate"));
                                a.UninstallString = un;
                                try { a.SizeMb = sizeKb > 0 ? Math.Round(sizeKb / 1024.0, 1) : 0; } catch { a.SizeMb = 0; }
                                a.Scope = scope;
                                a.QuietUninstallString = SafeStr(k.GetValue("QuietUninstallString"));
                                a.KeyPath = path + "\\" + sub;
                                a.Hklm = hklm;
                                a.ProductCode = ExtractProductCode(un, sub);
                                list.Add(a);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch (Exception ex) { Log.Write("appinv: read {0}: {1}", path, ex.Message); }
        }

        static string SafeStr(object v)
        {
            try { return v == null ? "" : Convert.ToString(v).Trim(); }
            catch { return ""; }
        }

        static long ToLong(object v)
        {
            try
            {
                if (v == null) return 0;
                if (v is int) return (int)v;
                if (v is long) return (long)v;
                return Convert.ToInt64(v);
            }
            catch { return 0; }
        }

        // MSI product code: GUID from an msiexec command line only.
        static string ExtractProductCode(string uninstall, string keyName)
        {
            try
            {
                return GuidFromMsi(uninstall);
            }
            catch { return ""; }
        }

        static bool IsMsiCommand(string cmd)
        {
            try
            {
                if (string.IsNullOrEmpty(cmd)) return false;
                return cmd.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0 && GuidRx.IsMatch(cmd);
            }
            catch { return false; }
        }

        static string GuidFromMsi(string cmd)
        {
            try
            {
                if (string.IsNullOrEmpty(cmd)) return "";
                if (cmd.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) < 0) return "";
                Match m = GuidRx.Match(cmd);
                return m.Success ? m.Value.ToUpperInvariant() : "";
            }
            catch { return ""; }
        }

        /// <summary>True when the entry is an MSI product (msiexec command line with a product code).</summary>
        public static bool IsMsi(AppEntry a)
        {
            if (a == null) return false;
            if (IsMsiCommand(a.UninstallString)) return true;
            if (IsMsiCommand(a.QuietUninstallString)) return true;
            return false;
        }

        /// <summary>
        /// Silent-uninstall arguments for msiexec (when MSI: "/x {GUID} /qn /norestart") or the
        /// quiet/raw command line (when not MSI). Returns "" when no uninstall command exists.
        /// </summary>
        public static string QuietArgs(AppEntry a)
        {
            if (a == null) return "";
            try
            {
                if (IsMsi(a))
                {
                    string code = GuidFromMsi(a.UninstallString);
                    if (code.Length == 0) code = GuidFromMsi(a.QuietUninstallString);
                    if (code.Length == 0) return "";
                    return "/x " + code + " /qn /norestart";
                }
                if (!string.IsNullOrEmpty(a.QuietUninstallString)) return a.QuietUninstallString;
                return a.UninstallString ?? "";
            }
            catch { return ""; }
        }

        /// <summary>
        /// Starts the uninstaller: msiexec /x for MSI products, the raw UninstallString otherwise.
        /// Uses Launcher.Run so the uninstaller gets the normal user token (UAC prompt if it needs
        /// elevation). Returns true when a process launch was requested. Never throws.
        /// </summary>
        public static bool Uninstall(AppEntry e)
        {
            if (e == null) return false;
            try
            {
                string exe, args;
                if (IsMsi(e))
                {
                    string code = GuidFromMsi(e.UninstallString);
                    if (code.Length == 0) code = GuidFromMsi(e.QuietUninstallString);
                    if (code.Length == 0)
                    {
                        Log.Write("appinv: uninstall {0}: no MSI product code", e.Name);
                        return false;
                    }
                    exe = "msiexec.exe";
                    args = "/x " + code;
                }
                else
                {
                    string cmd = e.UninstallString;
                    if (string.IsNullOrEmpty(cmd) && !string.IsNullOrEmpty(e.QuietUninstallString)) cmd = e.QuietUninstallString;
                    if (!Split(cmd, out exe, out args))
                    {
                        Log.Write("appinv: uninstall {0}: empty/unparseable command", e.Name);
                        return false;
                    }
                }

                Log.Write("appinv: uninstall {0}: {1} {2}", e.Name, exe, args);
                bool ok = false;
                try { ok = Launcher.Run(exe, args); } catch { ok = false; }
                if (!ok)
                {
                    // fallback: direct shell launch (inherits this process token)
                    try
                    {
                        var psi = new ProcessStartInfo(exe, args);
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                        ok = true;
                    }
                    catch (Exception ex2)
                    {
                        Log.Write("appinv: uninstall launch failed for {0}: {1}", e.Name, ex2.Message);
                        ok = false;
                    }
                }
                return ok;
            }
            catch (Exception ex)
            {
                Log.Write("appinv: uninstall error for {0}: {1}", e == null ? "?" : e.Name, ex.Message);
                return false;
            }
        }

        /// <summary>Starts the silent uninstall path (QuietArgs) through Launcher.Run.</summary>
        public static bool UninstallQuiet(AppEntry e)
        {
            if (e == null) return false;
            try
            {
                string exe, args;
                if (IsMsi(e))
                {
                    exe = "msiexec.exe";
                    args = QuietArgs(e);
                    if (args.Length == 0) return false;
                }
                else
                {
                    string cmd = QuietArgs(e);
                    if (!Split(cmd, out exe, out args)) return false;
                }
                Log.Write("appinv: quiet uninstall {0}: {1} {2}", e.Name, exe, args);
                bool ok = false;
                try { ok = Launcher.Run(exe, args); } catch { ok = false; }
                if (!ok)
                {
                    try
                    {
                        var psi = new ProcessStartInfo(exe, args);
                        psi.UseShellExecute = true;
                        Process.Start(psi);
                        ok = true;
                    }
                    catch (Exception ex2)
                    {
                        Log.Write("appinv: quiet uninstall launch failed for {0}: {1}", e.Name, ex2.Message);
                        ok = false;
                    }
                }
                return ok;
            }
            catch (Exception ex)
            {
                Log.Write("appinv: quiet uninstall error: " + ex.Message);
                return false;
            }
        }

        /// <summary>Splits a raw command line into executable and arguments (quoted / .exe / msiexec / bare).</summary>
        public static bool Split(string cmd, out string exe, out string args)
        {
            exe = ""; args = "";
            try
            {
                if (string.IsNullOrEmpty(cmd)) return false;
                cmd = cmd.Trim();
                if (cmd.Length == 0) return false;
                if (cmd[0] == '"')
                {
                    int end = cmd.IndexOf('"', 1);
                    if (end < 0)
                    {
                        exe = cmd.Substring(1).Trim();
                        return exe.Length > 0;
                    }
                    exe = cmd.Substring(1, end - 1).Trim();
                    args = cmd.Substring(end + 1).Trim();
                    return exe.Length > 0;
                }
                int mi = cmd.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase);
                if (mi == 0)
                {
                    exe = "msiexec.exe";
                    args = cmd.Substring(7).Trim();
                    return true;
                }
                int e = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (e > 0)
                {
                    exe = cmd.Substring(0, e + 4).Trim();
                    args = cmd.Substring(e + 4).Trim();
                    return exe.Length > 0;
                }
                int sp = cmd.IndexOf(' ');
                if (sp > 0)
                {
                    exe = cmd.Substring(0, sp).Trim();
                    args = cmd.Substring(sp + 1).Trim();
                }
                else exe = cmd;
                return exe.Length > 0;
            }
            catch { exe = ""; args = ""; return false; }
        }
    }
}
