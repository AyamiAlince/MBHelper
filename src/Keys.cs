using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace MBHelper
{
    /// <summary>A physical key (or a group of codes one key sends) reported by the BIOS in OemWMIEvent.</summary>
    sealed class KeyDef
    {
        public readonly string Id;          // config id: hex of the first code, e.g. "28A" -> Key.28A=...
        public readonly int[] Codes;
        public readonly string Name;
        public readonly string Glyph;       // Segoe Fluent Icons code point
        public readonly bool Rebindable;    // false: the laptop itself does the job, MBHelper only shows an OSD
        public readonly string DefaultText; // what "default" means for this key

        public KeyDef(string id, int[] codes, string name, string glyph, bool rebindable, string defaultText)
        {
            Id = id; Codes = codes; Name = name; Glyph = glyph; Rebindable = rebindable; DefaultText = defaultText;
        }
    }

    /// <summary>Shared by the tray core and the settings window.</summary>
    static class KeyInfo
    {
        public static readonly KeyDef[] All =
        {
            new KeyDef("281", new[] { 0x281 }, "F1 · Яркость −", "", false, "Яркость меняет Windows, MBHelper показывает уровень"),
            new KeyDef("282", new[] { 0x282 }, "F2 · Яркость +", "", false, "Яркость меняет Windows, MBHelper показывает уровень"),
            new KeyDef("283", new[] { 0x283, 0x2A3 }, "F3 · Тачпад", "", false, "Тачпад включает и выключает ноутбук, MBHelper показывает уведомление"),
            new KeyDef("284", new[] { 0x284 }, "F4 · Без звука", "", true, "Включает и выключает звук"),
            new KeyDef("285", new[] { 0x285 }, "F5 · Громкость −", "", true, "Уменьшает громкость"),
            new KeyDef("286", new[] { 0x286 }, "F6 · Громкость +", "", true, "Увеличивает громкость"),
            new KeyDef("287", new[] { 0x287 }, "F7 · Микрофон", "", true, "Выключает все микрофоны и зажигает светодиод"),
            new KeyDef("288", new[] { 0x288 }, "F8 · Камера", "", true, "Включает и выключает камеру (пока работает PC Manager, переключает он)"),
            new KeyDef("289", new[] { 0x289 }, "Wi-Fi", "", true, "Включает и выключает Wi-Fi"),
            new KeyDef("28A", new[] { 0x28A }, "F10 · Кнопка HONOR", "", true, "Открывает окно MBHelper"),
            new KeyDef("28B", new[] { 0x28B }, "F11 · Кнопка HONOR", "", true, "Ничего (у HONOR открывала боковую панель)"),
            new KeyDef("28C", new[] { 0x28C, 0x28D }, "Блокировка клавиши Windows", "", false, "Блокирует ноутбук, MBHelper показывает уведомление"),
            new KeyDef("28E", new[] { 0x28E }, "F12 · Скриншот", "", true, "Открывает «Ножницы»"),
            new KeyDef("28F", new[] { 0x28F }, "F11 · Долгое нажатие", "", true, "Ничего (долгое нажатие F11)"),
            new KeyDef("290", new[] { 0x290, 0x291, 0x293, 0x294, 0x296 }, "Предупреждения USB-C и зарядки", "", false, "Показывает предупреждение"),
            new KeyDef("2A0", new[] { 0x2A0, 0x2A1, 0x2A8, 0x2A5, 0x2A6 }, "Fn+P · Режим ноутбука", "", false, "Режим переключает ноутбук, MBHelper показывает уведомление"),
            new KeyDef("2A7", new[] { 0x2A7 }, "Частота обновления", "", true, "Переключает максимальную и минимальную частоту экрана"),
            // Note: osdservice.exe also checks 0x2B0 right before 0x2B1..0x2B4 (keyboard backlight events).
            new KeyDef("2B1", new[] { 0x2B1, 0x2B2, 0x2B3, 0x2B4 }, "Fn+Пробел · Подсветка клавиатуры", "", false, "Уровень меняет ноутбук, MBHelper показывает уведомление"),
            new KeyDef("2E0", new[] { 0x2E0, 0x2E1 }, "Выдвижная камера", "", false, "Показывает уведомление при выдвижении или убирании камеры"),
        };

        /// <summary>Actions a rebindable key can run. Stored as Key.&lt;id&gt;=action (run:target|args for a program).</summary>
        public static readonly string[][] Actions =
        {
            new[] { "default", "По умолчанию" },
            new[] { "none", "Ничего не делать" },
            new[] { "mbhelper", "Открыть окно MBHelper" },
            new[] { "screenshot", "Скриншот («Ножницы»)" },
            new[] { "playpause", "Воспроизведение / пауза" },
            new[] { "next", "Следующий трек" },
            new[] { "prev", "Предыдущий трек" },
            new[] { "run", "Запустить программу или ссылку…" },
            new[] { "key", "Горячая клавиша (key:Ctrl+Shift+Esc)" },
            new[] { "macro", "Макрос (macro:Ctrl+C;wait:120;Win+V)" },
        };

        public static KeyDef Find(int code)
        {
            foreach (var d in All)
                foreach (var c in d.Codes)
                    if (c == code) return d;
            return null;
        }

        public static string IdOf(int code)
        {
            var d = Find(code);
            return d != null ? d.Id : code.ToString("X3");
        }

        /// <summary>Definition for an id, including keys the table does not know.</summary>
        public static KeyDef ById(string id)
        {
            foreach (var d in All)
                if (string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase)) return d;
            int code;
            if (!int.TryParse(id, System.Globalization.NumberStyles.HexNumber, null, out code)) return null;
            return new KeyDef(id.ToUpperInvariant(), new[] { code }, "Клавиша 0x" + id.ToUpperInvariant(), "", true, "Ничего (MBHelper не знает эту клавишу)");
        }

        public static List<string> ParseSeen(string seen)
        {
            var list = new List<string>();
            foreach (var p in (seen ?? "").Split(','))
            {
                string id = p.Trim().ToUpperInvariant();
                if (id.Length > 0 && !list.Contains(id)) list.Add(id);
            }
            return list;
        }

        /// <summary>Keys sorted the way they sit on the keyboard (by code).</summary>
        public static List<string> Sort(List<string> ids)
        {
            ids.Sort(delegate (string a, string b)
            {
                int x, y;
                int.TryParse(a, System.Globalization.NumberStyles.HexNumber, null, out x);
                int.TryParse(b, System.Globalization.NumberStyles.HexNumber, null, out y);
                return x.CompareTo(y);
            });
            return ids;
        }

        /// <summary>Key ids found in the log ("key 0x2XX" lines) — used once to fill SeenKeys.</summary>
        public static List<string> FromLog(string logPath)
        {
            var ids = new List<string>();
            foreach (var path in new[] { logPath + ".old", logPath })
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    foreach (Match m in Regex.Matches(File.ReadAllText(path, Encoding.UTF8), @"key 0x([0-9A-F]{3})"))
                    {
                        string id = IdOf(Convert.ToInt32(m.Groups[1].Value, 16));
                        if (!ids.Contains(id)) ids.Add(id);
                    }
                }
                catch { }
            }
            return ids;
        }

        // ---- last pressed key, for highlighting the row in the settings window ----

        public static string LastKeyFile { get { return Path.Combine(Config.Dir, "lastkey"); } }

        public static void WriteLastKey(string id)
        {
            try { File.WriteAllText(LastKeyFile, id + "|" + DateTime.UtcNow.Ticks); } catch { }
        }

        public static string ReadLastKey(TimeSpan maxAge)
        {
            try
            {
                var p = File.ReadAllText(LastKeyFile).Split('|');
                long t;
                if (p.Length == 2 && long.TryParse(p[1], out t) && DateTime.UtcNow - new DateTime(t, DateTimeKind.Utc) <= maxAge) return p[0];
            }
            catch { }
            return null;
        }
    }
}
