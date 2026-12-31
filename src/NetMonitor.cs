using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace MBHelper
{
    /// <summary>Snapshot of one network interface (per-adapter traffic counters and last measured rates).</summary>
    public sealed class NetAdapter
    {
        public int Index;
        public string Name;
        public int Type;
        public bool Up;
        public long Speed;
        public long InOctets;
        public long OutOctets;
        public long RxBps;
        public long TxBps;
    }

    /// <summary>
    /// Cheap live network speed sampler. Uses iphlpapi!GetIfTable (32-bit counters with wrap/reset
    /// handling) and falls back to NetworkInterface.GetIPv4Statistics() when GetIfTable fails.
    /// State is kept between calls; all public members are thread-safe and never throw.
    /// </summary>
    public static class NetMonitor
    {
        const int RowSize = 604;          // sizeof(MIB_IFROW) on Windows
        const int OffIndex = 512;
        const int OffType = 516;
        const int OffSpeed = 524;
        const int OffOperStatus = 544;
        const int OffInOctets = 552;
        const int OffOutOctets = 576;
        const int IF_TYPE_SOFTWARE_LOOPBACK = 24;
        const int IF_OPER_STATUS_UP = 1;

        [DllImport("iphlpapi.dll")]
        static extern uint GetIfTable(IntPtr pIfTable, ref int pdwSize, bool bOrder);

        static readonly object sync = new object();
        // index -> { inOctets, outOctets, rxBps, txBps }
        static readonly Dictionary<int, long[]> prevIf = new Dictionary<int, long[]>();
        static readonly Dictionary<string, long[]> prevNic = new Dictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
        static DateTime prevIfAt = DateTime.MinValue;
        static DateTime prevNicAt = DateTime.MinValue;
        static bool ifErrorLogged;
        static bool fbErrorLogged;

        /// <summary>
        /// Samples current receive/transmit rates in bytes per second.
        /// Returns true when a counter table was read; the first call yields 0/0 (no previous sample yet).
        /// Returns false (and 0/0) when both backends fail.
        /// </summary>
        public static bool Sample(out long rxBps, out long txBps)
        {
            rxBps = 0;
            txBps = 0;
            lock (sync)
            {
                try
                {
                    long rx, tx;
                    if (SampleIfTable(out rx, out tx))
                    {
                        ifErrorLogged = false;
                        rxBps = rx;
                        txBps = tx;
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    if (!ifErrorLogged) { ifErrorLogged = true; Log.Write("netmonitor: GetIfTable failed: " + ex.Message); }
                }
                try
                {
                    if (SampleFallback(out rxBps, out txBps))
                    {
                        fbErrorLogged = false;
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    if (!fbErrorLogged) { fbErrorLogged = true; Log.Write("netmonitor: fallback failed: " + ex.Message); }
                }
                rxBps = 0;
                txBps = 0;
                return false;
            }
        }

        /// <summary>Human readable speed: "812 B/s", "12.3 KB/s", "1.2 MB/s", "1.05 GB/s".</summary>
        public static string Format(long bps)
        {
            try
            {
                if (bps < 0) bps = 0;
                if (bps < 1024L) return bps.ToString(CultureInfo.InvariantCulture) + " B/s";
                if (bps < 1048576L) return (bps / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KB/s";
                if (bps < 1073741824L) return (bps / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MB/s";
                return (bps / 1073741824.0).ToString("0.00", CultureInfo.InvariantCulture) + " GB/s";
            }
            catch
            {
                return "0 B/s";
            }
        }

        /// <summary>Lists non-loopback interfaces with counters and last measured per-adapter rates.</summary>
        public static List<NetAdapter> Adapters()
        {
            var list = new List<NetAdapter>();
            lock (sync)
            {
                try
                {
                    int count;
                    IntPtr buf = ReadIfTable(out count);
                    if (buf != IntPtr.Zero)
                    {
                        try
                        {
                            for (int i = 0; i < count; i++)
                            {
                                IntPtr row = new IntPtr(buf.ToInt64() + 4 + i * RowSize);
                                int type = Marshal.ReadInt32(row, OffType);
                                if (type == IF_TYPE_SOFTWARE_LOOPBACK) continue;
                                int index = Marshal.ReadInt32(row, OffIndex);
                                string name = Marshal.PtrToStringUni(row);
                                var a = new NetAdapter();
                                a.Index = index;
                                a.Name = name ?? "";
                                a.Type = type;
                                a.Up = Marshal.ReadInt32(row, OffOperStatus) == IF_OPER_STATUS_UP;
                                a.Speed = (long)(uint)Marshal.ReadInt32(row, OffSpeed);
                                a.InOctets = (long)(uint)Marshal.ReadInt32(row, OffInOctets);
                                a.OutOctets = (long)(uint)Marshal.ReadInt32(row, OffOutOctets);
                                long[] old;
                                if (prevIf.TryGetValue(index, out old))
                                {
                                    a.RxBps = old[2];
                                    a.TxBps = old[3];
                                }
                                list.Add(a);
                            }
                            return list;
                        }
                        finally
                        {
                            Marshal.FreeHGlobal(buf);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("netmonitor: Adapters(GetIfTable) failed: " + ex.Message);
                }

                try
                {
                    foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                    {
                        if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                            nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                        var a = new NetAdapter();
                        a.Name = nic.Name ?? "";
                        a.Type = (int)nic.NetworkInterfaceType;
                        a.Up = nic.OperationalStatus == OperationalStatus.Up;
                        try { a.Speed = nic.Speed; } catch { }
                        try
                        {
                            IPv4InterfaceStatistics st = nic.GetIPv4Statistics();
                            a.InOctets = st.BytesReceived;
                            a.OutOctets = st.BytesSent;
                        }
                        catch { }
                        long[] old;
                        if (prevNic.TryGetValue(nic.Id ?? a.Name, out old))
                        {
                            a.RxBps = old[2];
                            a.TxBps = old[3];
                        }
                        list.Add(a);
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("netmonitor: Adapters(fallback) failed: " + ex.Message);
                }
            }
            return list;
        }

        // ------------------------------------------------------------------ GetIfTable backend

        static IntPtr ReadIfTable(out int count)
        {
            count = 0;
            for (int attempt = 0; attempt < 2; attempt++)
            {
                int size = 0;
                GetIfTable(IntPtr.Zero, ref size, false);
                if (size <= 4) return IntPtr.Zero;
                IntPtr buf = Marshal.AllocHGlobal(size);
                int rc = (int)GetIfTable(buf, ref size, false);
                if (rc == 0)
                {
                    int n = Marshal.ReadInt32(buf);
                    if (n < 0) n = 0;
                    count = n;
                    return buf;
                }
                Marshal.FreeHGlobal(buf);
                if (rc != 122) return IntPtr.Zero;   // ERROR_INSUFFICIENT_BUFFER -> table grew, retry once
            }
            return IntPtr.Zero;
        }

        static bool SampleIfTable(out long rxBps, out long txBps)
        {
            rxBps = 0;
            txBps = 0;
            int count;
            IntPtr buf = ReadIfTable(out count);
            if (buf == IntPtr.Zero) return false;
            try
            {
                DateTime now = DateTime.UtcNow;
                double dt = (now - prevIfAt).TotalSeconds;
                bool first = prevIfAt == DateTime.MinValue;
                if (dt <= 0 || dt > 30) dt = 1.0;
                long rx = 0, tx = 0;
                var seen = new HashSet<int>();
                for (int i = 0; i < count; i++)
                {
                    IntPtr row = new IntPtr(buf.ToInt64() + 4 + i * RowSize);
                    int index = Marshal.ReadInt32(row, OffIndex);
                    int type = Marshal.ReadInt32(row, OffType);
                    int opers = Marshal.ReadInt32(row, OffOperStatus);
                    if (type == IF_TYPE_SOFTWARE_LOOPBACK || opers != IF_OPER_STATUS_UP)
                    {
                        prevIf.Remove(index);
                        continue;
                    }
                    long inOct = (long)(uint)Marshal.ReadInt32(row, OffInOctets);
                    long outOct = (long)(uint)Marshal.ReadInt32(row, OffOutOctets);
                    long dIn = 0, dOut = 0;
                    long[] old;
                    if (!first && prevIf.TryGetValue(index, out old))
                    {
                        dIn = Delta(old[0], inOct);
                        dOut = Delta(old[1], outOct);
                    }
                    prevIf[index] = new long[] { inOct, outOct, (long)(dIn / dt), (long)(dOut / dt) };
                    seen.Add(index);
                    rx += dIn;
                    tx += dOut;
                }
                if (prevIf.Count > seen.Count)
                {
                    var dead = new List<int>();
                    foreach (int k in prevIf.Keys) if (!seen.Contains(k)) dead.Add(k);
                    for (int i = 0; i < dead.Count; i++) prevIf.Remove(dead[i]);
                }
                prevIfAt = now;
                rxBps = (long)(rx / dt);
                txBps = (long)(tx / dt);
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        // ------------------------------------------------------------------ NetworkInterface fallback

        static bool SampleFallback(out long rxBps, out long txBps)
        {
            rxBps = 0;
            txBps = 0;
            DateTime now = DateTime.UtcNow;
            double dt = (now - prevNicAt).TotalSeconds;
            bool first = prevNicAt == DateTime.MinValue;
            if (dt <= 0 || dt > 30) dt = 1.0;
            long rx = 0, tx = 0;
            bool any = false;
            NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
            for (int i = 0; i < nics.Length; i++)
            {
                NetworkInterface nic = nics[i];
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                    nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                long inOct, outOct;
                try
                {
                    IPv4InterfaceStatistics st = nic.GetIPv4Statistics();
                    inOct = st.BytesReceived;
                    outOct = st.BytesSent;
                }
                catch { continue; }
                any = true;
                string key = nic.Id ?? nic.Name ?? "";
                long dIn = 0, dOut = 0;
                long[] old;
                if (!first && prevNic.TryGetValue(key, out old))
                {
                    dIn = Delta(old[0], inOct);
                    dOut = Delta(old[1], outOct);
                }
                prevNic[key] = new long[] { inOct, outOct, (long)(dIn / dt), (long)(dOut / dt) };
                rx += dIn;
                tx += dOut;
            }
            prevNicAt = now;
            if (!any) return false;
            rxBps = (long)(rx / dt);
            txBps = (long)(tx / dt);
            return true;
        }

        /// <summary>Handles 32-bit counter wrap and adapter counter reset.</summary>
        static long Delta(long prev, long cur)
        {
            if (cur >= prev) return cur - prev;
            if (prev - cur > 0x80000000L) return (0x100000000L - prev) + cur;   // 32-bit wrap
            return cur;                                                         // counter reset
        }
    }
}
