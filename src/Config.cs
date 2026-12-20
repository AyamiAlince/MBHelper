using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace MBHelper
{
    static class Log
    {
        static readonly object sync = new object();
        public static string FilePath;

        public static void Write(string fmt, params object[] args)
        {
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + (args.Length > 0 ? string.Format(fmt, args) : fmt);
            lock (sync)
            {
                try
                {
                    if (FilePath == null) return;
                    var fi = new FileInfo(FilePath);
                    if (fi.Exists && fi.Length > 1024 * 1024)
                    {
                        File.Copy(FilePath, FilePath + ".old", true);
                        File.Delete(FilePath);
                    }
                    File.AppendAllText(FilePath, line + Environment.NewLine, Encoding.UTF8);
                }
                catch { }
            }
        }
    }

    /// <summary>Plain key=value settings file in %LOCALAPPDATA%\MBHelper\settings.ini.</summary>
    class Config
    {
        public static string Dir;
        public static string FilePath;

        /// <summary>%LOCALAPPDATA%\MBHelper\settings.ini and log.txt (shared by the tray core and the settings window).</summary>
        public static void InitPaths()
        {
            Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MBHelper");
            Directory.CreateDirectory(Dir);
            FilePath = Path.Combine(Dir, "settings.ini");
            Log.FilePath = Path.Combine(Dir, "log.txt");
        }

        readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // defaults: key, value, comment
        static readonly string[][] Defaults =
        {
            new[] { "VolumeStep", "2", "Шаг громкости, %" },
            new[] { "SyncPowerModeWithFnP", "true", "Fn+P переключает и режим питания Windows (AMD PMF меняет лимиты CPU)" },
            new[] { "PowerMode", "", "Последний выбранный режим (Eco/Balanced/Performance); пусто = не трогать при старте" },
            new[] { "ChargeLimit", "", "Последний лимит заряда «старт-стоп», напр. 70-90; пусто = не трогать" },
            new[] { "ChargeTurbo", "", "Последнее состояние ускорения зарядки (on/off); пусто = не трогать" },
            new[] { "ReapplyChargeLimitOnStart", "true", "Повторно записывать лимит заряда и ускорение зарядки в BIOS при запуске" },
            new[] { "BatteryResetQuirk", "false", "Сбрасывать порог 0-0 перед снятием лимита (нужно некоторым моделям)" },
            new[] { "OsdSeconds", "1.6", "Сколько секунд показывать OSD" },
            new[] { "OsdPosition", "bottom", "bottom / top / center" },
            new[] { "ShowUnknownKeys", "false", "Показывать OSD с кодом для неизвестных клавиш (для отладки)" },
            new[] { "EyeCareMode", "off", "Защита глаз (фильтр синего света): off / low / medium / high" },
            new[] { "FnPMode", "", "Служебное: последнее известное состояние Fn+P (on/off/hunter), пишет сама программа" },
            new[] { "FnPTime", "", "Служебное: когда было последнее нажатие Fn+P" },
            new[] { "SeenKeys", "", "Служебное: Fn-клавиши, которые этот ноутбук присылал (id через запятую)" },
        };

        // Older versions had one flag per feature; now every key has its own Key.<id> action.
        static readonly string[][] Legacy =
        {
            new[] { "HandleVolumeKeys", "284,285,286" },
            new[] { "HandleMicKey", "287" },
            new[] { "HandleWifiKey", "289" },
            new[] { "HandleRefreshRateKey", "2A7" },
            new[] { "ScreenshotKeyAction", "28E" },
        };

        static bool IsDefaultKey(string key)
        {
            foreach (var d in Defaults) if (string.Equals(d[0], key, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        public static Config Load()
        {
            var c = new Config();
            foreach (var d in Defaults) c.values[d[0]] = d[1];
            bool dirty = false;
            Locked(delegate
            {
                var fromFile = ReadFile();
                if (fromFile == null) dirty = true;
                else
                {
                    foreach (var kv in fromFile) c.values[kv.Key] = kv.Value;
                    foreach (var d in Defaults) if (!fromFile.ContainsKey(d[0])) dirty = true; // new setting in this version
                }

                foreach (var l in Legacy)
                {
                    string v;
                    if (!c.values.TryGetValue(l[0], out v)) continue;
                    c.values.Remove(l[0]);
                    dirty = true;
                    if (v.ToLowerInvariant() != "false") continue;
                    foreach (var id in l[1].Split(','))
                        if (c.Get("Key." + id) == "") c.values["Key." + id] = "none";
                }
                if (dirty) c.WriteFile();
            });
            return c;
        }

        // ---- the file is shared by the tray core and the settings window ----

        static Mutex fileLock;

        /// <summary>Serializes settings.ini access between MBHelper.exe and MBHelper.Settings.exe.</summary>
        static void Locked(Action action)
        {
            bool owned = false;
            try
            {
                if (fileLock == null) fileLock = new Mutex(false, @"Local\MBHelper.ConfigLock");
                try { owned = fileLock.WaitOne(3000); }
                catch (AbandonedMutexException) { owned = true; }
            }
            catch (Exception ex) { Log.Write("config lock unavailable: " + ex.Message); }
            try { action(); }
            finally { if (owned) fileLock.ReleaseMutex(); }
        }

        /// <summary>Key/value pairs from settings.ini, or null if there is no file yet.</summary>
        static Dictionary<string, string> ReadFile()
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    if (!File.Exists(FilePath)) return null;
                    var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        string line = raw.Trim();
                        if (line.Length == 0 || line[0] == '#' || line[0] == ';' || line[0] == '[') continue;
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                    }
                    return d;
                }
                catch (IOException ex)
                {
                    if (attempt >= 5) { Log.Write("config read error: " + ex.Message); return new Dictionary<string, string>(); }
                    Thread.Sleep(40);
                }
            }
        }

        public void Save()
        {
            Locked(WriteFile);
        }

        void WriteFile()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("# MBHelper settings. Удобнее менять в окне MBHelper; после ручной правки: меню трея → Перезапустить.");
                foreach (var d in Defaults)
                {
                    sb.AppendLine("# " + d[2]);
                    sb.AppendLine(d[0] + "=" + Get(d[0]));
                }
                var extra = new List<string>();
                foreach (var kv in values) if (!IsDefaultKey(kv.Key)) extra.Add(kv.Key);
                if (extra.Count > 0)
                {
                    extra.Sort(StringComparer.OrdinalIgnoreCase);
                    sb.AppendLine("# Действия клавиш: Key.<код>=default / none / mbhelper / screenshot / playpause / next / prev / run:<программа или ссылка>|<аргументы>");
                    foreach (var k in extra) sb.AppendLine(k + "=" + values[k]);
                }
                Directory.CreateDirectory(Dir);
                for (int attempt = 0; ; attempt++)
                {
                    try { File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(true)); break; }
                    catch (IOException) { if (attempt >= 5) throw; Thread.Sleep(40); }
                }
            }
            catch (Exception ex) { Log.Write("config write error: " + ex.Message); }
        }

        public string Get(string key)
        {
            string v;
            return values.TryGetValue(key, out v) ? v : "";
        }

        /// <summary>Re-reads the file first, so a value the other process just wrote is not overwritten with a stale copy.</summary>
        public void Set(string key, string value)
        {
            Locked(delegate
            {
                var fromFile = ReadFile();
                if (fromFile != null) foreach (var kv in fromFile) values[kv.Key] = kv.Value;
                values[key] = value;
                WriteFile();
            });
        }

        /// <summary>Action for a key id ("default" when nothing is set).</summary>
        public string KeyAction(string id)
        {
            string v = Get("Key." + id);
            return v == "" ? "default" : v;
        }

        public bool Bool(string key)
        {
            string v = Get(key).ToLowerInvariant();
            return v == "true" || v == "1" || v == "yes" || v == "да";
        }

        public double Num(string key, double def)
        {
            double r;
            return double.TryParse(Get(key).Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out r) ? r : def;
        }
    }
}
