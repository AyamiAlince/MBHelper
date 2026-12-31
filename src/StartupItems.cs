using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace MBHelper
{
    /// <summary>One startup entry (registry Run value, Startup folder shortcut, or StartupApproved record).</summary>
    public sealed class StartupEntry
    {
        public string Name;
        public string Command;
        public string Scope;   // "user" / "machine"
        public bool Enabled;
        public string Source;  // "HKCU Run" / "HKLM Run" / "HKLM Run (32 位)" / "启动文件夹" / "公共启动文件夹" / "StartupApproved (孤立)"
        public string Note;    // "" or reason (e.g. "需要管理员权限")

        // internal, used by SetEnabled
        internal bool Hklm;
        internal bool IsFolder;
        internal string ApprovedSubKey; // "Run" / "Run32" / "StartupFolder"
        internal string ApprovedValueName;
        internal string FolderDir;
    }

    /// <summary>
    /// Enumerates and toggles startup items the same way Task Manager does: by writing the
    /// StartupApproved REG_BINARY value (first byte 0x02 enabled, 0x03 disabled). When that write
    /// is denied (HKLM without admin) it falls back to moving the item aside (Run value moved to a
    /// sibling key, Startup-folder shortcut renamed *.lnk.disabled). Never throws.
    /// </summary>
    public static class StartupItems
    {
        const string RunPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunWow = @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run";
        const string ApprRoot = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        const string DisabledRoot = @"Software\Microsoft\Windows\CurrentVersion\MBHelper\DisabledRun";

        /// <summary>
        /// All startup entries from HKCU Run, HKLM Run, HKLM WOW6432Node Run, the user/common
        /// Startup folders, plus any orphan StartupApproved\Run records (disabled entries whose
        /// Run value is gone). Enabled reflects StartupApproved state; Note is set when the
        /// entry could not be read or modified due to access rights.
        /// </summary>
        public static List<StartupEntry> List()
        {
            var list = new List<StartupEntry>();
            try
            {
                ReadRun(list, Registry.CurrentUser, RunPath, false, "HKCU Run", "Run");
                ReadRun(list, Registry.LocalMachine, RunPath, true, "HKLM Run", "Run");
                ReadRun(list, Registry.LocalMachine, RunWow, true, "HKLM Run (32 位)", "Run32");

                string userStartup = "";
                string commonStartup = "";
                try { userStartup = Environment.GetFolderPath(Environment.SpecialFolder.Startup); } catch { }
                try { commonStartup = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup); } catch { }
                ReadFolder(list, userStartup, false, "启动文件夹");
                ReadFolder(list, commonStartup, true, "公共启动文件夹");

                // orphan StartupApproved records (present there but no longer in Run)
                AddOrphans(list, Registry.CurrentUser, false, "Run", "HKCU Run");
                AddOrphans(list, Registry.LocalMachine, true, "Run", "HKLM Run");
                AddOrphans(list, Registry.LocalMachine, true, "Run32", "HKLM Run (32 位)");
            }
            catch (Exception ex) { Log.Write("startup: list error: " + ex.Message); }
            return list;
        }

        static byte[] ReadApproved(RegistryKey approved, string valueName)
        {
            try
            {
                if (approved == null) return null;
                return approved.GetValue(valueName) as byte[];
            }
            catch { return null; }
        }

        static bool IsEnabledValue(byte[] v)
        {
            return v == null || v.Length == 0 || v[0] != 3; // 0x02 enabled / 0x03 disabled
        }

        static void ReadRun(List<StartupEntry> list, RegistryKey hive, string keyPath, bool hklm, string source, string approvedSub)
        {
            try
            {
                using (RegistryKey k = hive.OpenSubKey(keyPath))
                {
                    if (k == null) return;
                    using (RegistryKey ak = TryOpen(hive, ApprRoot + approvedSub))
                    {
                        string[] names;
                        try { names = k.GetValueNames(); }
                        catch (Exception ex) { Log.Write("startup: read {0}: {1}", source, ex.Message); names = new string[0]; }
                        foreach (string name in names)
                        {
                            if (string.IsNullOrEmpty(name)) continue;
                            string cmd = "";
                            try { cmd = Convert.ToString(k.GetValue(name)); } catch { }
                            var e = new StartupEntry();
                            e.Name = name; e.Command = cmd;
                            e.Scope = hklm ? "machine" : "user";
                            e.Enabled = IsEnabledValue(ReadApproved(ak, name));
                            e.Source = source;
                            e.Hklm = hklm; e.IsFolder = false;
                            e.ApprovedSubKey = approvedSub; e.ApprovedValueName = name;
                            list.Add(e);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("startup: open {0}: {1}", source, ex.Message);
                // mark machine scope as needing admin when we cannot even read
                if (hklm)
                {
                    var e = new StartupEntry();
                    e.Name = "(无法读取)"; e.Command = ""; e.Scope = "machine"; e.Enabled = false;
                    e.Source = source; e.Note = "需要管理员权限";
                    list.Add(e);
                }
            }
        }

        static RegistryKey TryOpen(RegistryKey hive, string path)
        {
            try { return hive.OpenSubKey(path); } catch { return null; }
        }

        static void ReadFolder(List<StartupEntry> list, string dir, bool hklm, string source)
        {
            if (string.IsNullOrEmpty(dir)) return;
            try
            {
                using (RegistryKey ak = TryOpen(hklm ? Registry.LocalMachine : Registry.CurrentUser, ApprRoot + "StartupFolder"))
                {
                    foreach (string f in SafeFiles(dir))
                    {
                        string fn = Path.GetFileName(f);
                        string ext = Path.GetExtension(fn);
                        bool disabledFile = ext.Equals(".disabled", StringComparison.OrdinalIgnoreCase);
                        var e = new StartupEntry();
                        e.Name = Path.GetFileNameWithoutExtension(fn);
                        if (disabledFile) e.Name = Path.GetFileNameWithoutExtension(e.Name);
                        e.Command = f;
                        e.Scope = hklm ? "machine" : "user";
                        byte[] av = ReadApproved(ak, fn);
                        e.Enabled = disabledFile ? false : IsEnabledValue(av);
                        e.Source = source;
                        e.Hklm = hklm; e.IsFolder = true; e.ApprovedSubKey = "StartupFolder";
                        e.ApprovedValueName = fn; e.FolderDir = dir;
                        if (disabledFile) e.Note = "已重命名禁用";
                        list.Add(e);
                    }
                }
            }
            catch (Exception ex) { Log.Write("startup: folder {0}: {1}", source, ex.Message); }
        }

        static string[] SafeFiles(string dir)
        {
            try
            {
                if (!Directory.Exists(dir)) return new string[0];
                var all = Directory.GetFiles(dir);
                var res = new List<string>();
                foreach (string f in all)
                {
                    string fn = Path.GetFileName(f);
                    if (fn.StartsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    res.Add(f);
                }
                return res.ToArray();
            }
            catch { return new string[0]; }
        }

        static void AddOrphans(List<StartupEntry> list, RegistryKey hive, bool hklm, string approvedSub, string source)
        {
            try
            {
                using (RegistryKey k = TryOpen(hive, approvedSub == "Run" ? RunPath : RunWow))
                using (RegistryKey ak = TryOpen(hive, ApprRoot + approvedSub))
                {
                    if (ak == null) return;
                    string[] names = ak.GetValueNames();
                    foreach (string rawName in names)
                    {
                        string name = rawName == null ? "" : rawName.Trim();
                        if (name.Length == 0) continue;
                        bool already = false;
                        foreach (StartupEntry e in list)
                        {
                            if (e != null && !e.IsFolder && string.Equals(e.ApprovedSubKey, approvedSub, StringComparison.OrdinalIgnoreCase)
                                && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase))
                            { already = true; break; }
                        }
                        if (already) continue;
                        bool existsInRun = false;
                        if (k != null)
                        {
                            try { existsInRun = k.GetValue(name) != null; } catch { }
                        }
                        if (existsInRun) continue;
                        bool enabledFlag = IsEnabledValue(ReadApproved(ak, name));
                        if (enabledFlag) continue; // stale "enabled" record with no Run value: nothing to manage
                        var o = new StartupEntry();
                        o.Name = name; o.Command = "";
                        o.Scope = hklm ? "machine" : "user";
                        o.Enabled = false;
                        o.Source = source + " / StartupApproved (孤立)";
                        o.Hklm = hklm; o.IsFolder = false;
                        o.ApprovedSubKey = approvedSub; o.ApprovedValueName = name;
                        o.Note = "注册表项已不存在";
                        list.Add(o);
                    }
                }
            }
            catch { }
        }

        // ------------------------------------------------------------------ toggle

        /// <summary>
        /// Enables or disables a startup entry. Returns true when the change took effect.
        /// On failure (e.g. HKLM access denied without admin) sets e.Note and returns false.
        /// </summary>
        public static bool SetEnabled(StartupEntry e, bool on)
        {
            if (e == null) return false;
            try
            {
                e.Note = "";
                if (e.IsFolder) return SetFolder(e, on);
                return SetRun(e, on);
            }
            catch (UnauthorizedAccessException ex)
            {
                e.Note = "需要管理员权限";
                Log.Write("startup: {0} {1} denied: {2}", e.Name, on ? "enable" : "disable", ex.Message);
                return false;
            }
            catch (Exception ex)
            {
                e.Note = ex.Message;
                Log.Write("startup: {0} {1} failed: {2}", e.Name, on ? "enable" : "disable", ex.Message);
                return false;
            }
        }

        static byte[] MakeApproved(bool on)
        {
            byte[] v = new byte[12];
            if (on)
            {
                v[0] = 2; // enabled, zero timestamp
            }
            else
            {
                v[0] = 3; // disabled
                try
                {
                    long ft = DateTime.UtcNow.ToFileTimeUtc();
                    Array.Copy(BitConverter.GetBytes(ft), 0, v, 4, 8);
                }
                catch { }
            }
            return v;
        }

        static bool SetRun(StartupEntry e, bool on)
        {
            RegistryKey hive = e.Hklm ? Registry.LocalMachine : Registry.CurrentUser;
            string sub = string.IsNullOrEmpty(e.ApprovedSubKey) ? "Run" : e.ApprovedSubKey;
            string runPath = sub == "Run32" ? RunWow : RunPath;
            string valueName = string.IsNullOrEmpty(e.ApprovedValueName) ? e.Name : e.ApprovedValueName;
            string disabledPath = DisabledRoot + "\\" + sub;

            // If the entry is an orphan (no Run value), there is nothing meaningful to toggle.
            bool inRun = false;
            using (RegistryKey rk = TryOpen(hive, runPath))
            {
                if (rk != null)
                {
                    try { inRun = rk.GetValue(valueName) != null; } catch { }
                }
            }
            bool inDisabled = false;
            string movedCmd = null;
            using (RegistryKey dk = TryOpen(hive, disabledPath))
            {
                if (dk != null)
                {
                    try
                    {
                        object mv = dk.GetValue(valueName);
                        if (mv != null) { inDisabled = true; movedCmd = Convert.ToString(mv); }
                    }
                    catch { }
                }
            }

            bool wroteApproved = false;
            try
            {
                using (RegistryKey ak = hive.CreateSubKey(ApprRoot + sub))
                {
                    if (ak != null)
                    {
                        ak.SetValue(valueName, MakeApproved(on), RegistryValueKind.Binary);
                        wroteApproved = true;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("startup: StartupApproved write denied ({0}): {1}", e.Name, ex.Message);
            }

            if (wroteApproved)
            {
                // entry was previously moved aside by the fallback: put the value back
                if (inRun == false && inDisabled && !string.IsNullOrEmpty(movedCmd))
                {
                    try
                    {
                        using (RegistryKey rk = hive.OpenSubKey(runPath, true))
                        using (RegistryKey dk = hive.OpenSubKey(disabledPath, true))
                        {
                            if (rk != null && dk != null)
                            {
                                rk.SetValue(valueName, movedCmd, RegistryValueKind.String);
                                dk.DeleteValue(valueName, false);
                                e.Command = movedCmd;
                            }
                        }
                    }
                    catch { }
                }
                if (!inRun && !inDisabled)
                {
                    e.Note = "注册表项已不存在";
                    Log.Write("startup: {0}: Run value missing, nothing to toggle", e.Name);
                    return false;
                }
                e.Enabled = on;
                e.Note = "";
                Log.Write("startup: {0} -> {1} ({2})", e.Name, on ? "enabled" : "disabled", e.Source);
                return true;
            }

            // Fallback: move the Run value into a sibling "disabled" key / back.
            if (on)
            {
                if (!inDisabled) { e.Note = "项不存在，无法恢复"; return false; }
                try
                {
                    using (RegistryKey rk = hive.OpenSubKey(runPath, true))
                    using (RegistryKey dk = hive.OpenSubKey(disabledPath, true))
                    {
                        if (rk == null || dk == null) { e.Note = "注册表不可写"; return false; }
                        rk.SetValue(valueName, movedCmd, RegistryValueKind.String);
                        dk.DeleteValue(valueName, false);
                    }
                    e.Command = movedCmd;
                    e.Enabled = true;
                    Log.Write("startup: {0} -> enabled (fallback move back)", e.Name);
                    return true;
                }
                catch (UnauthorizedAccessException)
                {
                    e.Note = "需要管理员权限";
                    Log.Write("startup: {0} enable fallback denied", e.Name);
                    return false;
                }
                catch (Exception ex)
                {
                    e.Note = ex.Message;
                    Log.Write("startup: {0} enable fallback failed: {1}", e.Name, ex.Message);
                    return false;
                }
            }
            else
            {
                string cmd = e.Command;
                if (string.IsNullOrEmpty(cmd))
                {
                    using (RegistryKey rk = TryOpen(hive, runPath))
                    {
                        if (rk != null)
                        {
                            try { cmd = Convert.ToString(rk.GetValue(valueName)); } catch { }
                        }
                    }
                }
                if (string.IsNullOrEmpty(cmd)) { e.Note = "项不存在，无法禁用"; return false; }
                try
                {
                    using (RegistryKey rk = hive.OpenSubKey(runPath, true))
                    using (RegistryKey dk = hive.CreateSubKey(disabledPath))
                    {
                        if (rk == null || dk == null) { e.Note = "注册表不可写"; return false; }
                        dk.SetValue(valueName, cmd, RegistryValueKind.String);
                        rk.DeleteValue(valueName, false);
                    }
                    e.Enabled = false;
                    Log.Write("startup: {0} -> disabled (fallback move aside)", e.Name);
                    return true;
                }
                catch (UnauthorizedAccessException)
                {
                    e.Note = "需要管理员权限";
                    Log.Write("startup: {0} disable fallback denied", e.Name);
                    return false;
                }
                catch (Exception ex)
                {
                    e.Note = ex.Message;
                    Log.Write("startup: {0} disable fallback failed: {1}", e.Name, ex.Message);
                    return false;
                }
            }
        }

        static bool SetFolder(StartupEntry e, bool on)
        {
            string dir = e.FolderDir;
            if (string.IsNullOrEmpty(dir) && !string.IsNullOrEmpty(e.Command)) dir = Path.GetDirectoryName(e.Command);
            if (string.IsNullOrEmpty(dir)) { e.Note = "启动文件夹未知"; return false; }
            RegistryKey hive = e.Hklm ? Registry.LocalMachine : Registry.CurrentUser;
            string fn = string.IsNullOrEmpty(e.ApprovedValueName) ? Path.GetFileName(e.Command) : e.ApprovedValueName;

            bool wroteApproved = false;
            try
            {
                using (RegistryKey ak = hive.CreateSubKey(ApprRoot + "StartupFolder"))
                {
                    if (ak != null)
                    {
                        ak.SetValue(fn, MakeApproved(on), RegistryValueKind.Binary);
                        wroteApproved = true;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("startup: StartupFolder approved denied ({0}): {1}", e.Name, ex.Message);
            }

            if (wroteApproved)
            {
                e.Enabled = on;
                e.Note = "";
                Log.Write("startup: {0} -> {1} ({2})", e.Name, on ? "enabled" : "disabled", e.Source);
                return true;
            }

            // Fallback: rename shortcut <-> *.lnk.disabled inside the Startup folder.
            try
            {
                string baseName = fn;
                if (baseName.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase))
                    baseName = baseName.Substring(0, baseName.Length - ".disabled".Length);
                string normal = Path.Combine(dir, baseName);
                string disabled = normal + ".disabled";
                if (on)
                {
                    if (!File.Exists(disabled)) { e.Note = "项不存在，无法恢复"; return false; }
                    if (File.Exists(normal)) { e.Note = "同名文件已存在"; return false; }
                    File.Move(disabled, normal);
                    e.Command = normal; e.Enabled = true; e.ApprovedValueName = baseName;
                    Log.Write("startup: {0} -> enabled (folder rename)", e.Name);
                    return true;
                }
                else
                {
                    if (!File.Exists(normal)) { e.Note = "项不存在，无法禁用"; return false; }
                    File.Move(normal, disabled);
                    e.Command = disabled; e.Enabled = false; e.ApprovedValueName = baseName + ".disabled";
                    Log.Write("startup: {0} -> disabled (folder rename)", e.Name);
                    return true;
                }
            }
            catch (UnauthorizedAccessException)
            {
                e.Note = "需要管理员权限";
                Log.Write("startup: {0} folder rename denied", e.Name);
                return false;
            }
            catch (Exception ex)
            {
                e.Note = ex.Message;
                Log.Write("startup: {0} folder rename failed: {1}", e.Name, ex.Message);
                return false;
            }
        }
    }
}
