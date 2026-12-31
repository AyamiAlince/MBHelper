using System;
using System.Diagnostics;
using System.IO;

namespace MBHelper
{
    /// <summary>
    /// Screenshot / recording / projection / phone-link shortcuts built on Windows' own features.
    /// External programs always go through Launcher.Run so they start with the user's normal rights.
    /// Every public method returns false and logs on failure; nothing throws out.
    /// </summary>
    public static class ScreenTools
    {
        const string KeyWinAltR = "win+alt+r";        // Xbox Game Bar: start/stop recording
        const string KeyWinShiftS = "win+shift+s";    // Snipping Tool overlay
        const string KeyWinK = "win+k";               // Cast / Connect flyout

        // ------------------------------------------------------------------ screenshot folder

        /// <summary>%USERPROFILE%\Pictures\MBHelper 截图 (created on demand). Returns "" on failure.</summary>
        public static string ScreenshotFolder()
        {
            try
            {
                string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
                if (string.IsNullOrEmpty(pictures))
                    pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
                string dir = Path.Combine(pictures, "MBHelper 截图");
                Directory.CreateDirectory(dir);
                return dir;
            }
            catch (Exception ex)
            {
                Log.Write("screentools: ScreenshotFolder failed: " + ex.Message);
                return "";
            }
        }

        /// <summary>Opens the screenshot folder in Explorer (non-elevated).</summary>
        public static bool OpenScreenshotFolder()
        {
            try
            {
                string dir = ScreenshotFolder();
                if (string.IsNullOrEmpty(dir)) return false;
                if (!Directory.Exists(dir)) { Log.Write("screentools: screenshot folder missing: " + dir); return false; }
                bool ok = Launcher.Run("explorer.exe", "\"" + dir + "\"");
                if (!ok) Log.Write("screentools: open screenshot folder failed: " + dir);
                return ok;
            }
            catch (Exception ex)
            {
                Log.Write("screentools: OpenScreenshotFolder failed: " + ex.Message);
                return false;
            }
        }

        /// <summary>Opens the Snipping Tool overlay (Win+Shift+S).</summary>
        public static bool StartScreenshot()
        {
            return SendCombo(KeyWinShiftS, "ms-screenclip:");
        }

        // ------------------------------------------------------------------ recording (Game Bar)

        /// <summary>Starts recording with the built-in Xbox Game Bar hotkey (Win+Alt+R).</summary>
        public static bool StartRecording()
        {
            bool ok = SendCombo(KeyWinAltR, "ms-gamebar:");
            Log.Write("screentools: StartRecording -> {0}", ok);
            return ok;
        }

        /// <summary>Stops recording with the built-in Xbox Game Bar hotkey (Win+Alt+R).</summary>
        public static bool StopRecording()
        {
            bool ok = SendCombo(KeyWinAltR, "ms-gamebar:");
            Log.Write("screentools: StopRecording -> {0}", ok);
            return ok;
        }

        // ------------------------------------------------------------------ projection / phone link

        /// <summary>Opens the Cast/Connect flyout (Win+K); falls back to the Project settings page.</summary>
        public static bool OpenProjection()
        {
            if (SendCombo(KeyWinK, "")) return true;
            bool ok = OpenSettings("ms-settings:project");
            if (!ok) Log.Write("screentools: OpenProjection failed");
            return ok;
        }

        /// <summary>Opens Windows Settings → Mobile devices (Phone Link setup).</summary>
        public static bool OpenPhoneLink()
        {
            if (OpenSettings("ms-settings:mobile-devices")) return true;
            bool ok = Launcher.Run("explorer.exe", "shell:AppsFolder\\Microsoft.YourPhone_8wekyb3d8bbwe!App");
            if (!ok) Log.Write("screentools: OpenPhoneLink failed");
            return ok;
        }

        /// <summary>Opens Display settings (or the project page when available).</summary>
        public static bool OpenCast()
        {
            bool ok = OpenSettings("ms-settings:display");
            if (!ok) ok = OpenSettings("ms-settings:project");
            if (!ok) Log.Write("screentools: OpenCast failed");
            return ok;
        }

        /// <summary>Opens Display settings.</summary>
        public static bool OpenDisplaySettings()
        {
            bool ok = OpenSettings("ms-settings:display");
            if (!ok) Log.Write("screentools: OpenDisplaySettings failed");
            return ok;
        }

        /// <summary>Opens the Project settings page.</summary>
        public static bool OpenProjectSettings()
        {
            bool ok = OpenSettings("ms-settings:project");
            if (!ok) Log.Write("screentools: OpenProjectSettings failed");
            return ok;
        }

        /// <summary>DisplaySwitch.exe mode: extend / clone / internal / external.</summary>
        public static bool DisplaySwitch(string mode)
        {
            try
            {
                if (mode != "/extend" && mode != "/clone" && mode != "/internal" && mode != "/external")
                {
                    Log.Write("screentools: DisplaySwitch bad mode: " + mode);
                    return false;
                }
                bool ok = Launcher.Run("DisplaySwitch.exe", mode);
                if (!ok) Log.Write("screentools: DisplaySwitch {0} failed", mode);
                return ok;
            }
            catch (Exception ex)
            {
                Log.Write("screentools: DisplaySwitch failed: " + ex.Message);
                return false;
            }
        }

        // ------------------------------------------------------------------ internals

        static bool OpenSettings(string uri)
        {
            try
            {
                if (string.IsNullOrEmpty(uri)) return false;
                return Launcher.Run(uri, "");
            }
            catch (Exception ex)
            {
                Log.Write("screentools: open settings '{0}' failed: {1}", uri, ex.Message);
                return false;
            }
        }

        /// <summary>Sends a hotkey via InputSend; if that did not go through, tries the fallback (explorer shell URI).</summary>
        static bool SendCombo(string combo, string fallbackUri)
        {
            try
            {
                InputSend.SendCombo(combo);
                return true;
            }
            catch (Exception ex)
            {
                Log.Write("screentools: SendCombo {0} failed: {1}", combo, ex.Message);
                if (string.IsNullOrEmpty(fallbackUri)) return false;
                return Launcher.Run("explorer.exe", fallbackUri);
            }
        }
    }
}
