using System;
using Microsoft.Win32;

namespace MBHelper
{
    /// <summary>
    /// 荣耀电脑管家「智慧音频」注册表读写。
    /// 键位与值名对照原版 SmartAudioPlugin.dll：HKCU\Software\HONOR\PCManager\SmartAudio。
    /// </summary>
    static class SmartAudio
    {
        public const string UserKey = @"Software\HONOR\PCManager\SmartAudio";
        public const string SpeakerAlgoKey = @"SOFTWARE\HonorAPO";
        public const string HpAlgoKey = @"SOFTWARE\HonorHpAPO";

        public const string PlayOutEffect = "PlayOutEffect";
        public const string HeadphoneSoundEffect = "HeadphoneSoundEffect";
        public const string SpeakerSoundEffect = "SpeakerSoundEffect";
        public const string StereoSoundStyle = "StereoSoundStyle";
        public const string EarphoneStyle = "EarphoneStyle";
        public const string DtsSoundStyle = "DtsSoundStyle";
        public const string DtsSoundEffectStatus = "DtsSoundEffectStatus";
        public const string MicScene = "MicScene";
        public const string CallNoiseStatus = "CallNoiseStatus";

        static RegistryKey OpenUser(bool writable)
        {
            try
            {
                return writable
                    ? Registry.CurrentUser.CreateSubKey(UserKey)
                    : Registry.CurrentUser.OpenSubKey(UserKey, false);
            }
            catch (Exception ex) { Log.Write("SmartAudio.OpenUser: " + ex.Message); return null; }
        }

        public static string GetString(string name, string def)
        {
            try
            {
                using (RegistryKey k = OpenUser(false))
                {
                    if (k == null) return def;
                    object v = k.GetValue(name, null);
                    return v == null ? def : Convert.ToString(v);
                }
            }
            catch (Exception ex) { Log.Write("SmartAudio.GetString: " + ex.Message); return def; }
        }

        public static int GetInt(string name, int def)
        {
            try
            {
                using (RegistryKey k = OpenUser(false))
                {
                    if (k == null) return def;
                    object v = k.GetValue(name, null);
                    if (v == null) return def;
                    if (v is int) return (int)v;
                    if (v is long) return (int)(long)v;
                    int n;
                    return int.TryParse(Convert.ToString(v), out n) ? n : def;
                }
            }
            catch (Exception ex) { Log.Write("SmartAudio.GetInt: " + ex.Message); return def; }
        }

        static bool Write(string name, object value, RegistryValueKind kind, out string error)
        {
            error = null;
            try
            {
                using (RegistryKey k = OpenUser(true))
                {
                    if (k == null) { error = "打不开注册表键 " + UserKey; return false; }
                    RegistryValueKind use = kind;
                    object existing = k.GetValue(name, null);
                    if (existing != null)
                    {
                        RegistryValueKind old = k.GetValueKind(name);
                        if (old == RegistryValueKind.String || old == RegistryValueKind.ExpandString)
                        {
                            if (value is int) value = value.ToString();
                            use = old;
                        }
                        else if (old == RegistryValueKind.DWord)
                        {
                            if (value is string)
                            {
                                int n;
                                if (int.TryParse((string)value, out n)) value = n;
                                else { error = "值类型不匹配（DWord）"; return false; }
                            }
                            use = RegistryValueKind.DWord;
                        }
                        else use = old;
                    }
                    k.SetValue(name, value, use);
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = ex.Message;
                Log.Write("SmartAudio.Write " + name + ": " + ex.Message);
                return false;
            }
        }

        public static bool SetString(string name, string value, out string error)
        {
            return Write(name, value ?? "", RegistryValueKind.String, out error);
        }

        public static bool SetInt(string name, int value, out string error)
        {
            return Write(name, value, RegistryValueKind.DWord, out error);
        }

        /// <summary>读 HKLM 的 HonorAlgoMode（外放 / 耳机），读不到返回 -1。</summary>
        public static int GetAlgoMode(string keyPath)
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(keyPath, false))
                {
                    if (k == null) return -1;
                    object v = k.GetValue("HonorAlgoMode", null);
                    return v == null ? -1 : Convert.ToInt32(v);
                }
            }
            catch (Exception ex) { Log.Write("SmartAudio.GetAlgoMode: " + ex.Message); return -1; }
        }

        public static string Describe()
        {
            return string.Format("外放={0} · 耳机={1} · 立体声风格={2} · 耳机类型={3} · DTS 风格={4} · 麦克风={5} · 通话降噪={6} · 外放 Algo={7} · 耳机 Algo={8}",
                GetString(PlayOutEffect, "—"), GetString(HeadphoneSoundEffect, "—"), GetInt(StereoSoundStyle, -1),
                GetInt(EarphoneStyle, -1), GetInt(DtsSoundStyle, -1), GetString(MicScene, "—"),
                GetInt(CallNoiseStatus, -1), GetAlgoMode(SpeakerAlgoKey), GetAlgoMode(HpAlgoKey));
        }
    }
}
