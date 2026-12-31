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
            new KeyDef("281", new[] { 0x281 }, "F1 · 亮度 −", "", false, "亮度由 Windows 调整，MBHelper 显示数值"),
            new KeyDef("282", new[] { 0x282 }, "F2 · 亮度 +", "", false, "亮度由 Windows 调整，MBHelper 显示数值"),
            new KeyDef("283", new[] { 0x283, 0x2A3 }, "F3 · 触控板", "", false, "由笔记本开关触控板，MBHelper 显示通知"),
            new KeyDef("284", new[] { 0x284 }, "F4 · 静音", "", true, "开关声音"),
            new KeyDef("285", new[] { 0x285 }, "F5 · 音量 −", "", true, "减小音量"),
            new KeyDef("286", new[] { 0x286 }, "F6 · 音量 +", "", true, "增大音量"),
            new KeyDef("287", new[] { 0x287 }, "F7 · 麦克风", "", true, "关闭所有麦克风并点亮指示灯"),
            new KeyDef("288", new[] { 0x288 }, "F8 · 摄像头", "", true, "开关摄像头（PC Manager 运行时由它切换）"),
            new KeyDef("289", new[] { 0x289 }, "Wi-Fi", "", true, "开关 Wi-Fi"),
            new KeyDef("28A", new[] { 0x28A }, "F10 · HONOR 键", "", true, "打开 MBHelper 窗口"),
            new KeyDef("28B", new[] { 0x28B }, "F11 · HONOR 键", "", true, "无操作（HONOR 原为打开侧边栏）"),
            new KeyDef("28C", new[] { 0x28C, 0x28D }, "锁定 Windows 键", "", false, "锁定笔记本，MBHelper 显示通知"),
            new KeyDef("28E", new[] { 0x28E }, "F12 · 截屏", "", true, "打开「截图工具」"),
            new KeyDef("28F", new[] { 0x28F }, "F11 · 长按", "", true, "无操作（长按 F11）"),
            new KeyDef("290", new[] { 0x290, 0x291, 0x293, 0x294, 0x296 }, "USB-C 与充电警告", "", false, "显示警告"),
            new KeyDef("2A0", new[] { 0x2A0, 0x2A1, 0x2A8, 0x2A5, 0x2A6 }, "Fn+P · 笔记本模式", "", false, "模式由笔记本切换，MBHelper 显示通知"),
            new KeyDef("2A7", new[] { 0x2A7 }, "刷新率", "", true, "切换屏幕最高与最低刷新率"),
            // Note: osdservice.exe also checks 0x2B0 right before 0x2B1..0x2B4 (keyboard backlight events).
            new KeyDef("2B1", new[] { 0x2B1, 0x2B2, 0x2B3, 0x2B4 }, "Fn+空格 · 键盘背光", "", false, "亮度由笔记本调整，MBHelper 显示通知"),
            new KeyDef("2E0", new[] { 0x2E0, 0x2E1 }, "升降摄像头", "", false, "摄像头升起或收回时显示通知"),
        };

        /// <summary>Actions a rebindable key can run. Stored as Key.&lt;id&gt;=action (run:target|args for a program).</summary>
        public static readonly string[][] Actions =
        {
            new[] { "default", "默认" },
            new[] { "none", "无操作" },
            new[] { "mbhelper", "打开 MBHelper 窗口" },
            new[] { "screenshot", "截屏（「截图工具」）" },
            new[] { "playpause", "播放 / 暂停" },
            new[] { "next", "下一曲" },
            new[] { "prev", "上一曲" },
            new[] { "run", "运行程序或链接…" },
            new[] { "key", "热键" },
            new[] { "macro", "宏" },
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
            return new KeyDef(id.ToUpperInvariant(), new[] { code }, "按键 0x" + id.ToUpperInvariant(), "", true, "无操作（MBHelper 不认识此按键）");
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
