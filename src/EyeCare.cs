using System;
using System.Runtime.InteropServices;

namespace MBHelper
{
    /// <summary>
    /// Software color-temperature / blue-light filter ("Eye Care") using Win32 GDI gamma ramps.
    /// Does not depend on any Honor DLLs. Restores the original ramp when turned off or on exit.
    /// </summary>
    static class EyeCare
    {
        [StructLayout(LayoutKind.Sequential)]
        struct RAMP
        {
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Red;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Green;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
            public ushort[] Blue;
        }

        [DllImport("gdi32.dll")] static extern bool GetDeviceGammaRamp(IntPtr hdc, ref RAMP ramp);
        [DllImport("gdi32.dll")] static extern bool SetDeviceGammaRamp(IntPtr hdc, ref RAMP ramp);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hdc);

        static readonly object sync = new object();
        static bool hasOriginal;
        static RAMP originalRamp;
        static bool applied;
        static string currentMode = "off";

        public static string Normalize(string mode)
        {
            string m = (mode ?? "").Trim().ToLowerInvariant();
            if (m == "low" || m == "medium" || m == "high") return m;
            return "off";
        }

        public static string ModeName(string mode)
        {
            switch (Normalize(mode))
            {
                case "low": return "Мягкий (5000K)";
                case "medium": return "Тёплый (4000K)";
                case "high": return "Чтение (3200K)";
                default: return "Выкл.";
            }
        }

        static double[] GainsForMode(string mode)
        {
            // Approximate white-point RGB multipliers relative to 6500K neutral.
            switch (Normalize(mode))
            {
                case "low": return new[] { 1.00, 0.90, 0.78 };    // ~5000K
                case "medium": return new[] { 1.00, 0.80, 0.60 }; // ~4000K
                case "high": return new[] { 1.00, 0.70, 0.44 };   // ~3200K
                default: return new[] { 1.00, 1.00, 1.00 };       // 6500K neutral
            }
        }

        static RAMP BuildIdentity()
        {
            var r = new RAMP { Red = new ushort[256], Green = new ushort[256], Blue = new ushort[256] };
            for (int i = 0; i < 256; i++)
            {
                ushort v = (ushort)(i * 257);
                r.Red[i] = v;
                r.Green[i] = v;
                r.Blue[i] = v;
            }
            return r;
        }

        static RAMP ScaleRamp(RAMP src, double[] g)
        {
            var dst = new RAMP { Red = new ushort[256], Green = new ushort[256], Blue = new ushort[256] };
            for (int i = 0; i < 256; i++)
            {
                dst.Red[i] = (ushort)Math.Max(0, Math.Min(65535, (int)Math.Round(src.Red[i] * g[0])));
                dst.Green[i] = (ushort)Math.Max(0, Math.Min(65535, (int)Math.Round(src.Green[i] * g[1])));
                dst.Blue[i] = (ushort)Math.Max(0, Math.Min(65535, (int)Math.Round(src.Blue[i] * g[2])));
            }
            return dst;
        }

        public static bool Apply(string mode)
        {
            string norm = Normalize(mode);
            lock (sync)
            {
                if (norm == "off")
                {
                    if (!applied && currentMode == "off") return true;
                    return RestoreLocked();
                }

                IntPtr hdc = GetDC(IntPtr.Zero);
                if (hdc == IntPtr.Zero) return false;
                try
                {
                    if (!hasOriginal)
                    {
                        var cur = new RAMP { Red = new ushort[256], Green = new ushort[256], Blue = new ushort[256] };
                        if (GetDeviceGammaRamp(hdc, ref cur))
                        {
                            originalRamp = cur;
                            hasOriginal = true;
                        }
                        else
                        {
                            originalRamp = BuildIdentity();
                        }
                    }
                    RAMP target = ScaleRamp(originalRamp, GainsForMode(norm));
                    bool ok = SetDeviceGammaRamp(hdc, ref target);
                    if (ok)
                    {
                        applied = true;
                        currentMode = norm;
                    }
                    else
                    {
                        Log.Write("EyeCare SetDeviceGammaRamp({0}) failed", norm);
                    }
                    return ok;
                }
                catch (Exception ex)
                {
                    Log.Write("EyeCare apply error: " + ex.Message);
                    return false;
                }
                finally
                {
                    ReleaseDC(IntPtr.Zero, hdc);
                }
            }
        }

        public static bool Restore()
        {
            lock (sync)
            {
                if (!applied) return true;
                return RestoreLocked();
            }
        }

        static bool RestoreLocked()
        {
            IntPtr hdc = GetDC(IntPtr.Zero);
            if (hdc == IntPtr.Zero) return false;
            try
            {
                RAMP target = hasOriginal ? originalRamp : BuildIdentity();
                bool ok = SetDeviceGammaRamp(hdc, ref target);
                if (ok)
                {
                    applied = false;
                    currentMode = "off";
                }
                return ok;
            }
            catch (Exception ex)
            {
                Log.Write("EyeCare restore error: " + ex.Message);
                return false;
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, hdc);
            }
        }
    }
}
