using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using Microsoft.Win32;

namespace MBHelper
{
    /// <summary>
    /// 独显 / 集显输出模式（独显直连）。只有 BIOS 暴露 GPUMode 时才真正可切。
    /// 本机实测：HKLM\SOFTWARE\HONOR\BIOS 下没有 GPUMode、\\.\MNDevice 不存在
    /// → 与荣耀运行时输出 bios setup not support 一致，正确行为是「探测不支持 → UI 隐藏」。
    /// 四重门控：A 注册表 GPUMode / B \\.\MNDevice / C \\.\WDT0001 / D NVML+VEN_10DE。
    /// 三级写回退：① HnPerfPowerNexus.exe 命令行 ② 写注册表 GPUMode ③ \\.\WDT0001（待实机验证）。
    /// </summary>
    static class GpuMode
    {
        /// <summary>显卡输出模式。</summary>
        public enum Mode { Unknown = 0, Integrated = 1, Hybrid = 2, Discrete = 3, Auto = 4 }

        const string BiosKey = @"SOFTWARE\HONOR\BIOS";
        const string GpuModeValue = "GPUMode";
        const string AutoValue = "GPUAutoModeState";
        const string BackupValue = "GpuModeBackup";
        const string NexusExe = @"C:\Program Files\Honor\PCManager\HnPerfPowerNexus.exe";

        static int cached = -1;
        static string cachedWhy = null;

        /// <summary>A 探针：BIOS 是否暴露 GPUMode 值（最强信号）。</summary>
        public static bool BiosExposesMode()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(BiosKey))
                    return k != null && k.GetValue(GpuModeValue) != null;
            }
            catch (Exception ex) { Log.Write("GpuMode.BiosExposesMode: " + ex.Message); }
            return false;
        }

        /// <summary>B/C 探针：设备通道能否打开。</summary>
        static bool CanOpen(string device)
        {
            try
            {
                using (var h = File.Open(device, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) { }
                return true;
            }
            catch { return false; }
        }

        /// <summary>D 探针：NVML 能否枚举到 NVIDIA 卡。</summary>
        public static bool HasNvml()
        {
            return Nvml.Init();
        }

        /// <summary>完整探测（缓存一次）。why 是给人看的原因句，同时写进 --diag 与隐藏菜单的提示。</summary>
        public static bool Supported(out string why)
        {
            if (cached >= 0)
            {
                why = cachedWhy;
                return cached == 1;
            }
            bool mode = BiosExposesMode();
            bool mn = CanOpen(@"\\.\MNDevice");
            bool wdt = CanOpen(@"\\.\WDT0001");
            bool dgpu = HasNvml();
            cached = (mode || (mn && wdt)) && dgpu ? 1 : 0;
            if (mode) cachedWhy = "BIOS 暴露 GPUMode";
            else if (mn && wdt && dgpu) cachedWhy = "IOCTL 通道可用（MNDevice+WDT0001）";
            else if (!dgpu) cachedWhy = "未检测到独立显卡";
            else cachedWhy = "BIOS 未暴露 GPUMode，且 \\\\.\\MNDevice 不存在（bios setup not support）";
            Log.Write("GpuMode.Supported: mode={0} mn={1} wdt={2} dgpu={3} -> {4} ({5})", mode, mn, wdt, dgpu, cached, cachedWhy);
            why = cachedWhy;
            return cached == 1;
        }

        /// <summary>清掉探测缓存（驱动装完 / 换了机器后调用）。</summary>
        public static void ResetProbe()
        {
            cached = -1;
            cachedWhy = null;
        }

        /// <summary>注册表里的原始 GPUMode 数值；没有该值返回 -1。</summary>
        public static int RawValue()
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(BiosKey))
                {
                    if (k == null) return -1;
                    object v = k.GetValue(GpuModeValue);
                    if (v == null) return -1;
                    return Convert.ToInt32(v);
                }
            }
            catch (Exception ex) { Log.Write("GpuMode.RawValue: " + ex.Message); return -1; }
        }

        /// <summary>当前模式。0=混合 1=独显直连 2=集显 3=自动（语义待实机验证）。</summary>
        public static Mode Get()
        {
            int n = RawValue();
            if (n < 0) return Mode.Unknown;
            if (n == 0) return Mode.Hybrid;
            if (n == 1) return Mode.Discrete;
            if (n == 2) return Mode.Integrated;
            if (n == 3) return Mode.Auto;
            return Mode.Unknown;
        }

        /// <summary>模式名（菜单 / OSD 文案）。</summary>
        public static string Name(Mode m)
        {
            switch (m)
            {
                case Mode.Integrated: return "集显模式";
                case Mode.Hybrid: return "混合模式";
                case Mode.Discrete: return "独显直连";
                case Mode.Auto: return "自动";
                default: return "未知";
            }
        }

        /// <summary>命令行 id（inte / dual / disk / auto）→ Mode。</summary>
        public static Mode ById(string id)
        {
            if (string.IsNullOrEmpty(id)) return Mode.Unknown;
            string s = id.Trim().ToLowerInvariant();
            if (s == "inte" || s == "integrated" || s == "igpu") return Mode.Integrated;
            if (s == "dual" || s == "hybrid") return Mode.Hybrid;
            if (s == "disk" || s == "discrete" || s == "dgpu") return Mode.Discrete;
            if (s == "auto") return Mode.Auto;
            return Mode.Unknown;
        }

        /// <summary>Mode → 命令行 id（存 settings.ini 用）。</summary>
        public static string IdOf(Mode m)
        {
            switch (m)
            {
                case Mode.Integrated: return "inte";
                case Mode.Hybrid: return "dual";
                case Mode.Discrete: return "disk";
                case Mode.Auto: return "auto";
                default: return "";
            }
        }

        /// <summary>Mode → BIOS 注册表数值。</summary>
        static int RegValueOf(Mode m)
        {
            if (m == Mode.Hybrid) return 0;
            if (m == Mode.Discrete) return 1;
            if (m == Mode.Integrated) return 2;
            return 3;
        }

        /// <summary>
        /// 写显卡模式：三级回退（①荣耀命令行 ②注册表 GPUMode ③WDT0001，第三级待实机验证）。
        /// 机器没有 GPUMode 值时直接拒绝并给 error。写前把旧值存 settings.ini 的 GpuModeBackup。
        /// </summary>
        public static bool Set(Mode m, out string error)
        {
            error = null;
            string why;
            if (!Supported(out why))
            {
                error = why;
                return false;
            }
            if (m == Mode.Unknown)
            {
                error = "未知的显卡模式";
                return false;
            }
            if (!BiosExposesMode())
            {
                // 没有 GPUMode 值：注册表写会造出假状态，命令行通道也没有可写的目标
                error = "本机 BIOS 未暴露 GPUMode（bios setup not support），拒绝写入";
                Log.Write("GpuMode.Set refused: " + error);
                return false;
            }

            // 写前备份旧值，黑屏时可用 --restore-gpu 回滚
            int old = RawValue();
            try
            {
                Config cfg = Config.Load();
                cfg.Set(BackupValue, old >= 0 ? old.ToString() : "");
                cfg.Set("GpuModeLast", IdOf(m));
            }
            catch (Exception ex) { Log.Write("GpuMode.Set backup: " + ex.Message); }

            // ① 官方通道：荣耀组件在装时最稳
            if (File.Exists(NexusExe))
            {
                string arg = m == Mode.Integrated ? "/inteGpuMode"
                           : m == Mode.Hybrid ? "/dualGpuMode"
                           : m == Mode.Discrete ? "/diskGpuMode"
                           : "/switchGpuMode";
                try
                {
                    var psi = new ProcessStartInfo(NexusExe, arg);
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    using (var p = Process.Start(psi))
                    {
                        p.WaitForExit(3000);
                    }
                    Log.Write("GpuMode.Set: nexus {0} ok", arg);
                    return true;
                }
                catch (Exception ex) { Log.Write("GpuMode.Set: nexus failed: " + ex.Message); }
            }

            // ② 写 BIOS 可见的值，固件在下一次 POST 读取
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(BiosKey, true))
                {
                    if (k == null || k.GetValue(GpuModeValue) == null)
                    {
                        error = "BIOS 未暴露 GPUMode";
                        return false;
                    }
                    int n = RegValueOf(m);
                    k.SetValue(GpuModeValue, n, RegistryValueKind.DWord);
                    Log.Write("GpuMode.Set: wrote GPUMode={0} (需要重启生效)", n);
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = "写 GPUMode 失败: " + ex.Message;
                Log.Write("GpuMode.Set: reg failed: " + ex.Message);
                return false;
            }

            // ③ \\.\WDT0001 IOCTL：命令码未知，必须在支持机型上抓 HnPerfPowerNexus 后再实现
        }

        /// <summary>按命令行 id（inte / dual / disk / auto）写模式。</summary>
        public static bool SetById(string id, out string error)
        {
            Mode m = ById(id);
            if (m == Mode.Unknown)
            {
                error = "未知模式: " + id;
                return false;
            }
            return Set(m, out error);
        }

        /// <summary>从 settings.ini 的 GpuModeBackup 回滚到上次写入前的值。</summary>
        public static bool Restore(out string error)
        {
            error = null;
            try
            {
                Config cfg = Config.Load();
                string saved = cfg.Get(BackupValue);
                if (string.IsNullOrEmpty(saved))
                {
                    error = "没有可回滚的备份";
                    return false;
                }
                int old;
                if (!int.TryParse(saved, out old))
                {
                    error = "备份值无法解析: " + saved;
                    return false;
                }
                using (var k = Registry.LocalMachine.OpenSubKey(BiosKey, true))
                {
                    if (k == null || k.GetValue(GpuModeValue) == null)
                    {
                        error = "BIOS 未暴露 GPUMode";
                        return false;
                    }
                    k.SetValue(GpuModeValue, old, RegistryValueKind.DWord);
                    Log.Write("GpuMode.Restore: GPUMode={0}", old);
                    return true;
                }
            }
            catch (Exception ex)
            {
                error = "回滚失败: " + ex.Message;
                Log.Write("GpuMode.Restore: " + ex.Message);
                return false;
            }
        }

        /// <summary>
        /// 独立显卡是否存在（Win32_VideoController 里找 VEN_10DE）。
        /// </summary>
        public static bool HasDgpu(out string name)
        {
            name = "";
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_VideoController"))
                    foreach (ManagementObject mo in s.Get())
                    {
                        string id = Convert.ToString(mo["PNPDeviceID"]);
                        if (id != null && id.IndexOf("VEN_10DE", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            name = Convert.ToString(mo["Name"]);
                            return true;
                        }
                    }
            }
            catch (Exception ex) { Log.Write("GpuMode.HasDgpu: " + ex.Message); }
            return false;
        }

        /// <summary>所有显示适配器名称（--diag 用）。</summary>
        public static List<string> Adapters()
        {
            var list = new List<string>();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name FROM Win32_VideoController"))
                    foreach (ManagementObject mo in s.Get())
                        list.Add(Convert.ToString(mo["Name"]));
            }
            catch (Exception ex) { Log.Write("GpuMode.Adapters: " + ex.Message); }
            return list;
        }

        /// <summary>--diag 一行报告。</summary>
        public static string Describe()
        {
            string why, dg;
            bool sup = Supported(out why);
            HasDgpu(out dg);
            return string.Format("supported={0} why={1} mode={2} raw={3} dgpu={4} mn={5} wdt={6} nvml={7}",
                sup, why, Name(Get()), RawValue(), dg,
                CanOpen(@"\\.\MNDevice"), CanOpen(@"\\.\WDT0001"), Nvml.Name());
        }
    }
}
