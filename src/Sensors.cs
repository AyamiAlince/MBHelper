using System;
using System.Collections.Generic;
using System.Threading;

namespace MBHelper
{
    /// <summary>
    /// 统一传感器采样层：CPU/GPU/电池温度走 BIOS opcode（管理员），独显温度/功耗/频率走 NVML（非管理员）。
    /// 纯读；全部失败也返回 -1 / NaN，不抛异常。
    /// </summary>
    static class Sensors
    {
        static readonly object historySync = new object();
        static readonly List<Snapshot> history = new List<Snapshot>();

        /// <summary>历史缓冲上限（约 2 分钟 @1s）。</summary>
        public const int HistoryMax = 120;

        /// <summary>一次采样快照（-1 表示该项未知）。</summary>
        public struct Snapshot
        {
            public int CpuTemp;        // -1 未知
            public int GpuTempBios;    // -1 未知（BIOS 0x0202 sensor 6）
            public int BatteryTemp;    // -1 未知（sensor 0x0E）
            public int Fan0Rpm;        // -1 未知
            public int Fan1Rpm;        // -1 未知
            public int DgpuTemp;       // -1 未知（NVML）
            public int DgpuPowerW;     // -1 未知
            public int DgpuClockMhz;   // -1 未知
            public DateTime Time;
        }

        /// <summary>独显读数组合体（来自 Nvml）。</summary>
        public struct DgpuInfo
        {
            public bool Available;
            public int Temp;         // ℃，int.MinValue 表示不可用
            public double Power;     // W，double.NaN 表示不可用
            public int Clock;        // MHz，int.MinValue 表示不可用
            public int FanPercent;   // -1 表示无独立风扇
            public string Name;      // null 表示不可用
        }

        static int TempOrMinusOne(int sensor)
        {
            try
            {
                int t = Bios.GetTemperature(sensor);
                return t == int.MinValue ? -1 : t;
            }
            catch (Exception ex)
            {
                Log.Write("Sensors temp sensor {0}: {1}", sensor, ex.Message);
                return -1;
            }
        }

        static int FanOrMinusOne(int index)
        {
            try { return Bios.GetFanRpm(index); }
            catch (Exception ex)
            {
                Log.Write("Sensors fan {0}: {1}", index, ex.Message);
                return -1;
            }
        }

        /// <summary>CPU 温度（℃），不可用返回 -1。</summary>
        public static int Cpu()
        {
            return TempOrMinusOne(Bios.SENSOR_CPU);
        }

        /// <summary>核显/GPU 温度（℃），不可用返回 -1。</summary>
        public static int Gpu()
        {
            return TempOrMinusOne(Bios.SENSOR_GPU);
        }

        /// <summary>电池温度（℃），不可用返回 -1。</summary>
        public static int Battery()
        {
            return TempOrMinusOne(Bios.SENSOR_BATTERY);
        }

        /// <summary>风扇转速（RPM），找不到该风扇返回 -1。</summary>
        public static int Fan(int index)
        {
            if (index < 0) return -1;
            return FanOrMinusOne(index);
        }

        /// <summary>独显温度（℃）；不可用返回 int.MinValue。</summary>
        public static int DgpuTemp()
        {
            return Nvml.Temp();
        }

        /// <summary>独显功耗（W）；不可用返回 double.NaN。</summary>
        public static double DgpuPower()
        {
            return Nvml.Power();
        }

        /// <summary>独显频率（MHz）；不可用返回 int.MinValue。</summary>
        public static int DgpuClock()
        {
            return Nvml.Clock();
        }

        /// <summary>独显组合读数：温度 / 功耗 / 频率 / 名称。</summary>
        public static DgpuInfo Dgpu()
        {
            var d = new DgpuInfo();
            d.Available = Nvml.Init();
            d.Temp = int.MinValue;
            d.Power = double.NaN;
            d.Clock = int.MinValue;
            d.FanPercent = -1;
            d.Name = null;
            if (!d.Available) return d;
            d.Temp = Nvml.Temp();
            d.Power = Nvml.Power();
            d.Clock = Nvml.Clock();
            d.FanPercent = Nvml.Fan();
            d.Name = Nvml.Name();
            return d;
        }

        /// <summary>历史快照副本（线程安全）。</summary>
        public static List<Snapshot> History
        {
            get { lock (historySync) return new List<Snapshot>(history); }
        }

        /// <summary>清空历史缓冲。</summary>
        public static void ClearHistory()
        {
            lock (historySync) history.Clear();
        }

        /// <summary>采样一次并写入历史缓冲；任何硬件失败都只留 -1，不抛异常。</summary>
        public static Snapshot Read()
        {
            var s = new Snapshot();
            s.CpuTemp = -1; s.GpuTempBios = -1; s.BatteryTemp = -1;
            s.Fan0Rpm = -1; s.Fan1Rpm = -1;
            s.DgpuTemp = -1; s.DgpuPowerW = -1; s.DgpuClockMhz = -1;
            s.Time = DateTime.Now;

            try
            {
                string why;
                if (Bios.IsAvailable(out why))
                {
                    s.CpuTemp = TempOrMinusOne(Bios.SENSOR_CPU);
                    s.GpuTempBios = TempOrMinusOne(Bios.SENSOR_GPU);
                    s.BatteryTemp = TempOrMinusOne(Bios.SENSOR_BATTERY);
                    s.Fan0Rpm = FanOrMinusOne(0);
                    s.Fan1Rpm = FanOrMinusOne(1);
                }
            }
            catch (Exception ex) { Log.Write("Sensors.Read bios: " + ex.Message); }

            try
            {
                var nv = Nvml.Sample();
                if (nv.Ok) { s.DgpuTemp = nv.Celsius; s.DgpuPowerW = nv.PowerW; s.DgpuClockMhz = nv.SmClockMhz; }
            }
            catch (Exception ex) { Log.Write("Sensors.Read nvml: " + ex.Message); }

            lock (historySync)
            {
                history.Add(s);
                if (history.Count > HistoryMax) history.RemoveAt(0);
            }
            return s;
        }

        /// <summary>后台采样线程；返回线程句柄供调用方管理。间隔小于 500ms 按 500ms 处理。</summary>
        public static Thread Start(int intervalMs)
        {
            int iv = intervalMs < 500 ? 500 : intervalMs;
            var t = new Thread(delegate ()
            {
                while (true)
                {
                    try { Read(); }
                    catch (Exception ex) { Log.Write("Sensors.Start: " + ex.Message); }
                    Thread.Sleep(iv);
                }
            });
            t.IsBackground = true;
            t.Name = "sensors";
            t.Start();
            return t;
        }

        /// <summary>供托盘提示用的一行文本。</summary>
        public static string Summary()
        {
            var s = Read();
            string cpu = s.CpuTemp < 0 ? "?" : s.CpuTemp.ToString();
            string gpu = s.GpuTempBios < 0 ? "?" : s.GpuTempBios.ToString();
            string fan = s.Fan0Rpm < 0 ? "?" : s.Fan0Rpm.ToString();
            return string.Format("CPU {0}°C · GPU {1}°C · 风扇 {2} RPM", cpu, gpu, fan);
        }
    }
}
