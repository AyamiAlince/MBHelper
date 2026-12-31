using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace MBHelper
{
    /// <summary>
    /// HDR / 高级彩色（advanced colour）状态与开关，走 DisplayConfig 而非注册表。
    /// 本机实测：DisplayConfigGetDeviceInfo(type=9) 返回 value=0x1（bit0 supported=1、bit1 enabled=0），
    /// colorEncoding=0(RGB)、bpc=8 → 硬件支持、当前关闭。
    /// 约定：所有公开方法只返回 bool / int，永不抛异常；失败写 Log.Write 并给出 error 文本。
    /// </summary>
    static class Display
    {
        const uint QDC_ONLY_ACTIVE_PATHS = 2;
        const uint GET_ADVANCED_COLOR_INFO = 9;
        const uint SET_ADVANCED_COLOR_STATE = 10;

        // ---- DisplayConfig 结构体（本机实测尺寸：PATHINFO=72、MODEINFO=64、GET/SET=32） ----

        [StructLayout(LayoutKind.Sequential)]
        struct LUID { public uint LowPart; public int HighPart; }

        [StructLayout(LayoutKind.Sequential)]
        struct RATIONAL { public uint Numerator; public uint Denominator; }

        [StructLayout(LayoutKind.Sequential)]
        struct PATH_SOURCE_INFO { public LUID adapterId; public uint id; public uint modeInfoIdx; public uint statusFlags; }

        [StructLayout(LayoutKind.Sequential)]
        struct PATH_TARGET_INFO
        {
            public LUID adapterId; public uint id; public uint modeInfoIdx;
            public uint outputTechnology; public uint rotation; public uint scaling;
            public RATIONAL refreshRate; public uint scanLineOrdering;
            public int targetAvailable; public uint statusFlags;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct PATH_INFO
        {
            public PATH_SOURCE_INFO sourceInfo;
            public PATH_TARGET_INFO targetInfo;
            public uint flags;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MODE_INFO
        {
            public uint infoType; public uint id; public LUID adapterId;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 48)] public byte[] pad;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct GET_ADVANCED_COLOR
        {
            public uint type; public uint size; public LUID adapterId; public uint id;
            public uint value;          // bit0 supported, bit1 enabled, bit2 forceDisabled
            public uint colorEncoding;  // 0 = RGB, 1 = YCbCr444, 2 = YCbCr422, 3 = YCbCr420
            public uint bitsPerColorChannel;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct SET_ADVANCED_COLOR
        {
            public uint type; public uint size; public LUID adapterId; public uint id;
            public uint value;          // bit0 enableAdvancedColor
        }

        [DllImport("user32.dll")]
        static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);
        [DllImport("user32.dll")]
        static extern int QueryDisplayConfig(uint flags, ref uint numPathArrayElements,
            [Out] PATH_INFO[] pathInfoArray, ref uint numModeInfoArrayElements,
            [Out] MODE_INFO[] modeInfoArray, IntPtr currentTopologyId);
        [DllImport("user32.dll")]
        static extern int DisplayConfigGetDeviceInfo(ref GET_ADVANCED_COLOR request);
        [DllImport("user32.dll")]
        static extern int DisplayConfigSetDeviceInfo(ref SET_ADVANCED_COLOR request);

        /// <summary>枚举激活输出路径；失败返回 null（并写日志），调用方当「没有显示器」处理。</summary>
        static PATH_INFO[] ActivePaths(out string error)
        {
            error = null;
            try
            {
                uint np, nm;
                if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out np, out nm) != 0)
                {
                    error = "GetDisplayConfigBufferSizes 失败";
                    return null;
                }
                if (np == 0)
                {
                    error = "没有激活的显示输出";
                    return null;
                }
                var paths = new PATH_INFO[np];
                var modes = new MODE_INFO[nm > 0 ? nm : 1];
                uint np2 = np, nm2 = nm;
                if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref np2, paths, ref nm2, modes, IntPtr.Zero) != 0)
                {
                    error = "QueryDisplayConfig 失败";
                    return null;
                }
                if (np2 == 0)
                {
                    error = "没有激活的显示输出";
                    return null;
                }
                return paths;
            }
            catch (Exception ex)
            {
                error = "DisplayConfig 不可用: " + ex.Message;
                Log.Write("Display.ActivePaths: " + ex.Message);
                return null;
            }
        }

        /// <summary>读第一块支持高级彩色的输出。支持 → true 且 enabled 为其当前状态。</summary>
        public static bool HdrSupported(out bool enabled, out string error)
        {
            enabled = false;
            error = null;
            try
            {
                string why;
                var paths = ActivePaths(out why);
                if (paths == null)
                {
                    error = why;
                    return false;
                }
                for (int i = 0; i < paths.Length; i++)
                {
                    var req = new GET_ADVANCED_COLOR();
                    req.type = GET_ADVANCED_COLOR_INFO;
                    req.size = (uint)Marshal.SizeOf(typeof(GET_ADVANCED_COLOR));
                    req.adapterId = paths[i].targetInfo.adapterId;
                    req.id = paths[i].targetInfo.id;
                    if (DisplayConfigGetDeviceInfo(ref req) != 0) continue;
                    if ((req.value & 1u) == 0) continue;      // 该输出不支持高级彩色
                    enabled = (req.value & 2u) != 0;
                    error = null;
                    return true;
                }
                error = "当前输出不支持 HDR";
                return false;
            }
            catch (Exception ex)
            {
                error = "HDR 探测异常: " + ex.Message;
                Log.Write("Display.HdrSupported: " + ex.Message);
                return false;
            }
        }

        /// <summary>HDR 是否已开启：1 开 / 0 关 / -1 不支持或读不到。</summary>
        public static int HdrEnabled()
        {
            bool en;
            string err;
            if (!HdrSupported(out en, out err)) return -1;
            return en ? 1 : 0;
        }

        /// <summary>是否支持 HDR。</summary>
        public static bool IsHdrSupported()
        {
            bool en;
            string err;
            return HdrSupported(out en, out err);
        }

        /// <summary>
        /// 对第一块支持高级彩色的输出开/关 HDR。切换时屏幕会黑 1–2 秒；
        /// 写入后回读确认，未保持则返回 false 并给 error。
        /// </summary>
        public static bool SetHdr(bool on, out string error)
        {
            error = null;
            try
            {
                string why;
                var paths = ActivePaths(out why);
                if (paths == null)
                {
                    error = why;
                    return false;
                }
                for (int i = 0; i < paths.Length; i++)
                {
                    var get = new GET_ADVANCED_COLOR();
                    get.type = GET_ADVANCED_COLOR_INFO;
                    get.size = (uint)Marshal.SizeOf(typeof(GET_ADVANCED_COLOR));
                    get.adapterId = paths[i].targetInfo.adapterId;
                    get.id = paths[i].targetInfo.id;
                    if (DisplayConfigGetDeviceInfo(ref get) != 0) continue;
                    if ((get.value & 1u) == 0) continue;      // 不支持则看下一块输出

                    var set = new SET_ADVANCED_COLOR();
                    set.type = SET_ADVANCED_COLOR_STATE;
                    set.size = (uint)Marshal.SizeOf(typeof(SET_ADVANCED_COLOR));
                    set.adapterId = paths[i].targetInfo.adapterId;
                    set.id = paths[i].targetInfo.id;
                    set.value = on ? 1u : 0u;
                    int rc = DisplayConfigSetDeviceInfo(ref set);
                    if (rc != 0)
                    {
                        error = "SET_ADVANCED_COLOR_STATE 被拒绝 (rc=" + rc + ")";
                        Log.Write("Display.SetHdr: " + error);
                        return false;
                    }

                    Thread.Sleep(1200);
                    int now = HdrEnabled();
                    if (now == (on ? 1 : 0))
                    {
                        Log.Write("Display.SetHdr: HDR -> {0}", on);
                        return true;
                    }
                    error = "写入后回读不一致（HDR=" + now + "）";
                    Log.Write("Display.SetHdr: " + error);
                    return false;
                }
                error = "当前输出不支持 HDR";
                return false;
            }
            catch (Exception ex)
            {
                error = "HDR 写入异常: " + ex.Message;
                Log.Write("Display.SetHdr: " + ex.Message);
                return false;
            }
        }

        /// <summary>当前输出数（0 表示读不到）。</summary>
        public static int OutputCount()
        {
            try
            {
                string why;
                var paths = ActivePaths(out why);
                return paths == null ? 0 : paths.Length;
            }
            catch (Exception ex) { Log.Write("Display.OutputCount: " + ex.Message); return 0; }
        }

        /// <summary>诊断用一行描述：supported / enabled / encoding / bpc。</summary>
        public static string Describe()
        {
            try
            {
                string why;
                var paths = ActivePaths(out why);
                if (paths == null) return "display: " + why;
                for (int i = 0; i < paths.Length; i++)
                {
                    var req = new GET_ADVANCED_COLOR();
                    req.type = GET_ADVANCED_COLOR_INFO;
                    req.size = (uint)Marshal.SizeOf(typeof(GET_ADVANCED_COLOR));
                    req.adapterId = paths[i].targetInfo.adapterId;
                    req.id = paths[i].targetInfo.id;
                    if (DisplayConfigGetDeviceInfo(ref req) != 0) continue;
                    return string.Format("supported={0} enabled={1} encoding={2} bpc={3} forceDisabled={4}",
                        (req.value & 1u) != 0, (req.value & 2u) != 0, req.colorEncoding, req.bitsPerColorChannel, (req.value & 4u) != 0);
                }
                return "display: 没有输出报告高级彩色信息";
            }
            catch (Exception ex)
            {
                Log.Write("Display.Describe: " + ex.Message);
                return "display: " + ex.Message;
            }
        }
    }
}
