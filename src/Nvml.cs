using System;
using System.Runtime.InteropServices;
using System.Text;

namespace MBHelper
{
    /// <summary>
    /// NVIDIA Management Library 只读封装（nvml.dll 随显卡驱动安装）。
    /// 本机实测：init 成功、1 张卡、温度 54℃、功耗 15W、SM 频率 1050MHz、风扇 NOT_SUPPORTED（笔记本独显无独立风扇）。
    /// 所有方法不抛异常；不支持时返回 int.MinValue / double.NaN / null。
    /// </summary>
    static class Nvml
    {
        const string Dll = "nvml.dll";

        [DllImport(Dll)] static extern int nvmlInit_v2();
        [DllImport(Dll)] static extern int nvmlShutdown();
        [DllImport(Dll)] static extern int nvmlDeviceGetCount_v2(out uint count);
        [DllImport(Dll)] static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);
        [DllImport(Dll)] static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint celsius);
        [DllImport(Dll)] static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint milliwatts);
        [DllImport(Dll)] static extern int nvmlDeviceGetFanSpeed(IntPtr device, out uint percent);
        [DllImport(Dll)] static extern int nvmlDeviceGetClockInfo(IntPtr device, int clockType, out uint mhz);
        [DllImport(Dll, CharSet = CharSet.Ansi, EntryPoint = "nvmlDeviceGetName")]
        static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

        const int NVML_SUCCESS = 0;
        const int NVML_TEMPERATURE_GPU = 0;
        const int NVML_CLOCK_SM = 1;
        const int NVML_CLOCK_GRAPHICS = 0;

        static bool tried;
        static bool available;
        static IntPtr device = IntPtr.Zero;
        static string name = "";
        static string why = "";

        /// <summary>一次性探测并缓存结果；之后每次调用直接返回缓存。</summary>
        public static bool Available()
        {
            return Init();
        }

        /// <summary>一次性探测并缓存结果。why 为不可用原因（可用时为 null）。</summary>
        public static bool Init(out string whyText)
        {
            Init();
            whyText = available ? null : why;
            return available;
        }

        /// <summary>一次性探测并缓存结果；机器上没有 NVIDIA 卡时不会重复尝试加载 DLL。</summary>
        public static bool Init()
        {
            if (tried) return available;
            tried = true;
            try
            {
                if (nvmlInit_v2() != NVML_SUCCESS)
                {
                    why = "nvmlInit 失败（无 NVIDIA 驱动）";
                }
                else
                {
                    uint count;
                    if (nvmlDeviceGetCount_v2(out count) != NVML_SUCCESS || count == 0)
                    {
                        why = "未检测到 NVIDIA 设备";
                    }
                    else if (nvmlDeviceGetHandleByIndex_v2(0, out device) != NVML_SUCCESS)
                    {
                        why = "取设备句柄失败";
                    }
                    else
                    {
                        var sb = new StringBuilder(96);
                        if (nvmlDeviceGetName(device, sb, 96) == NVML_SUCCESS) name = sb.ToString();
                        available = true;
                        why = null;
                    }
                }
            }
            catch (Exception ex)
            {
                available = false;
                why = "nvml.dll 不可用: " + ex.Message;
            }
            Log.Write("Nvml.Init: available={0} name={1} why={2}", available, name, why);
            return available;
        }

        /// <summary>独显温度（℃）；不可用返回 int.MinValue。</summary>
        public static int Temp()
        {
            if (!Init()) return int.MinValue;
            try
            {
                uint c;
                return nvmlDeviceGetTemperature(device, NVML_TEMPERATURE_GPU, out c) == NVML_SUCCESS ? (int)c : int.MinValue;
            }
            catch (Exception ex) { Log.Write("Nvml.Temp: " + ex.Message); return int.MinValue; }
        }

        /// <summary>独显功耗（W，整数，原值 mW / 1000）；不可用返回 double.NaN。</summary>
        public static double Power()
        {
            if (!Init()) return double.NaN;
            try
            {
                uint mw;
                if (nvmlDeviceGetPowerUsage(device, out mw) != NVML_SUCCESS) return double.NaN;
                return mw / 1000.0;
            }
            catch (Exception ex) { Log.Write("Nvml.Power: " + ex.Message); return double.NaN; }
        }

        /// <summary>SM 时钟（MHz）；不可用返回 int.MinValue。</summary>
        public static int Clock()
        {
            if (!Init()) return int.MinValue;
            try
            {
                uint mhz;
                return nvmlDeviceGetClockInfo(device, NVML_CLOCK_SM, out mhz) == NVML_SUCCESS ? (int)mhz : int.MinValue;
            }
            catch (Exception ex) { Log.Write("Nvml.Clock: " + ex.Message); return int.MinValue; }
        }

        /// <summary>独显风扇百分比；笔记本独显无风扇，返回 int.MinValue。</summary>
        public static int Fan()
        {
            if (!Init()) return int.MinValue;
            try
            {
                uint pct;
                return nvmlDeviceGetFanSpeed(device, out pct) == NVML_SUCCESS ? (int)pct : int.MinValue;
            }
            catch (Exception ex) { Log.Write("Nvml.Fan: " + ex.Message); return int.MinValue; }
        }

        /// <summary>显卡名称；不可用返回 null。</summary>
        public static string Name()
        {
            if (!Init()) return null;
            return name.Length > 0 ? name : null;
        }

        /// <summary>C# 5 兼容的采样结构（文档里的 readonly struct 是 C# 7.2 语法，这里改普通 struct）。</summary>
        public struct Reading
        {
            public bool Ok;
            public string Name;
            public int Celsius;
            public int PowerW;
            public int FanPercent;   // -1 表示设备没有自己的风扇
            public int SmClockMhz;
        }

        /// <summary>一次读出温度 / 功耗 / 频率 / 风扇，不可用项为 -1。</summary>
        public static Reading Sample()
        {
            var r = new Reading();
            r.Ok = false;
            r.Name = "";
            r.Celsius = -1;
            r.PowerW = -1;
            r.FanPercent = -1;
            r.SmClockMhz = -1;
            if (!Init()) return r;
            try
            {
                uint celsius = 0, milliwatts = 0, fan = 0, mhz = 0;
                if (nvmlDeviceGetTemperature(device, NVML_TEMPERATURE_GPU, out celsius) == NVML_SUCCESS) { r.Ok = true; r.Celsius = (int)celsius; }
                if (nvmlDeviceGetPowerUsage(device, out milliwatts) == NVML_SUCCESS) r.PowerW = (int)(milliwatts / 1000);
                if (nvmlDeviceGetFanSpeed(device, out fan) == NVML_SUCCESS) r.FanPercent = (int)fan;
                if (nvmlDeviceGetClockInfo(device, NVML_CLOCK_SM, out mhz) == NVML_SUCCESS) r.SmClockMhz = (int)mhz;
                r.Name = name;
            }
            catch (Exception ex) { Log.Write("Nvml.Sample: " + ex.Message); }
            return r;
        }

        /// <summary>诊断用一行描述。</summary>
        public static string Describe()
        {
            string whyText;
            bool ok = Init(out whyText);
            if (!ok) return "nvml unavailable: " + whyText;
            return string.Format("name={0} temp={1} power={2} clock={3} fan={4}",
                Name(), Temp(), Power(), Clock(), Fan());
        }
    }
}
