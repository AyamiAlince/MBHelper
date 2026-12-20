using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace MBHelper
{
    /// <summary>
    /// Minimal Win32 SendInput helper for rebinding Fn keys to arbitrary hotkeys (key:Ctrl+Shift+Esc)
    /// or multi-step macros (macro:Ctrl+C;wait:120;type:done;Enter). C# 5 compatible.
    /// </summary>
    static class InputSend
    {
        const uint INPUT_KEYBOARD = 1;
        const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        const uint KEYEVENTF_KEYUP = 0x0002;
        const uint KEYEVENTF_UNICODE = 0x0004;

        [StructLayout(LayoutKind.Sequential)]
        struct INPUT
        {
            public uint type;
            public INPUTUNION U;
        }

        [StructLayout(LayoutKind.Explicit)]
        struct INPUTUNION
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT
        {
            public int dx, dy;
            public uint mouseData, dwFlags, time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        static readonly Dictionary<string, ushort> KeyMap = BuildKeyMap();

        static Dictionary<string, ushort> BuildKeyMap()
        {
            var m = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase);
            m["ctrl"] = 0x11; m["control"] = 0x11; m["lctrl"] = 0xA2; m["rctrl"] = 0xA3;
            m["alt"] = 0x12; m["menu"] = 0x12; m["lalt"] = 0xA4; m["ralt"] = 0xA5;
            m["shift"] = 0x10; m["lshift"] = 0xA0; m["rshift"] = 0xA1;
            m["win"] = 0x5B; m["lwin"] = 0x5B; m["rwin"] = 0x5C; m["meta"] = 0x5B;
            m["enter"] = 0x0D; m["return"] = 0x0D;
            m["tab"] = 0x09;
            m["esc"] = 0x1B; m["escape"] = 0x1B;
            m["space"] = 0x20;
            m["backspace"] = 0x08; m["bksp"] = 0x08;
            m["del"] = 0x2E; m["delete"] = 0x2E;
            m["ins"] = 0x2D; m["insert"] = 0x2D;
            m["home"] = 0x24; m["end"] = 0x23;
            m["pgup"] = 0x21; m["pageup"] = 0x21;
            m["pgdn"] = 0x22; m["pagedown"] = 0x22;
            m["left"] = 0x25; m["up"] = 0x26; m["right"] = 0x27; m["down"] = 0x28;
            m["printscreen"] = 0x2C; m["prtsc"] = 0x2C;
            m["capslock"] = 0x14; m["numlock"] = 0x90;
            m["volumemute"] = 0xAD; m["volumedown"] = 0xAE; m["volumeup"] = 0xAF;
            m["medianext"] = 0xB0; m["mediaprev"] = 0xB1; m["mediastop"] = 0xB2; m["mediaplay"] = 0xB3;
            for (int i = 1; i <= 24; i++) m["f" + i] = (ushort)(0x70 + i - 1);
            for (char c = 'a'; c <= 'z'; c++) m[c.ToString()] = (ushort)char.ToUpperInvariant(c);
            for (char c = '0'; c <= '9'; c++) m[c.ToString()] = (ushort)c;
            m["-"] = 0xBD; m["minus"] = 0xBD;
            m["="] = 0xBB; m["plus"] = 0xBB;
            m["["] = 0xDB; m["]"] = 0xDD; m["\\"] = 0xDC;
            m[";"] = 0xBA; m["'"] = 0xDE; m[","] = 0xBC; m["."] = 0xBE; m["/"] = 0xBF;
            m["`"] = 0xC0; m["tilde"] = 0xC0;
            return m;
        }

        static bool IsExtended(ushort vk)
        {
            return vk == 0x21 || vk == 0x22 || vk == 0x23 || vk == 0x24 ||
                   vk == 0x25 || vk == 0x26 || vk == 0x27 || vk == 0x28 ||
                   vk == 0x2D || vk == 0x2E || vk == 0x5B || vk == 0x5C ||
                   vk == 0xA3 || vk == 0xA5 || vk == 0x2C;
        }

        public static void SendCombo(string combo)
        {
            if (string.IsNullOrEmpty(combo)) return;
            var vks = new List<ushort>();
            foreach (string raw in combo.Split('+'))
            {
                string part = raw.Trim();
                if (part.Length == 0) continue;
                ushort vk;
                if (KeyMap.TryGetValue(part, out vk)) vks.Add(vk);
            }
            if (vks.Count == 0) return;

            var list = new List<INPUT>(vks.Count * 2);
            foreach (ushort vk in vks)
                list.Add(KeyInput(vk, 0, IsExtended(vk) ? KEYEVENTF_EXTENDEDKEY : 0));
            for (int i = vks.Count - 1; i >= 0; i--)
            {
                ushort vk = vks[i];
                list.Add(KeyInput(vk, 0, KEYEVENTF_KEYUP | (IsExtended(vk) ? KEYEVENTF_EXTENDEDKEY : 0)));
            }
            SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        public static void SendText(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            var list = new List<INPUT>(text.Length * 2);
            foreach (char ch in text)
            {
                list.Add(KeyInput(0, ch, KEYEVENTF_UNICODE));
                list.Add(KeyInput(0, ch, KEYEVENTF_UNICODE | KEYEVENTF_KEYUP));
            }
            SendInput((uint)list.Count, list.ToArray(), Marshal.SizeOf(typeof(INPUT)));
        }

        /// <summary>Runs a semicolon-separated macro on a background thread.</summary>
        public static void RunMacro(string spec)
        {
            if (string.IsNullOrEmpty(spec)) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    foreach (string raw in spec.Split(';'))
                    {
                        string step = raw.Trim();
                        if (step.Length == 0) continue;
                        if (step.StartsWith("wait:", StringComparison.OrdinalIgnoreCase))
                        {
                            int ms;
                            if (int.TryParse(step.Substring(5).Trim(), out ms) && ms > 0)
                                Thread.Sleep(Math.Min(ms, 5000));
                        }
                        else if (step.StartsWith("delay:", StringComparison.OrdinalIgnoreCase))
                        {
                            int ms;
                            if (int.TryParse(step.Substring(6).Trim(), out ms) && ms > 0)
                                Thread.Sleep(Math.Min(ms, 5000));
                        }
                        else if (step.StartsWith("type:", StringComparison.OrdinalIgnoreCase))
                        {
                            SendText(step.Substring(5));
                        }
                        else
                        {
                            SendCombo(step);
                            Thread.Sleep(25);
                        }
                    }
                }
                catch { }
            });
        }

        static INPUT KeyInput(ushort vk, ushort scan, uint flags)
        {
            var inp = new INPUT { type = INPUT_KEYBOARD };
            inp.U.ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags };
            return inp;
        }
    }
}
