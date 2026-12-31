using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;

namespace MBHelper
{
    /// <summary>
    /// 驱动 / 设备健康检查：基于 pnputil（非管理员可跑）+ Win32_PnPEntity 交叉校验，不做任何写操作。
    /// 注意：pnputil 输出跟系统语言走，必须做中英文标签双匹配。
    /// </summary>
    static class DeviceCheck
    {
        /// <summary>一个有问题的设备条目（pnputil 输出 + WMI 问题码）。</summary>
        public class ProblemDevice
        {
            public string Name = "";
            public string InstanceId = "";
            public string ClassName = "";
            public string Manufacturer = "";
            public string InfName = "";
            public string Status = "";
            public int WmiCode = -1;      // Win32_PnPEntity.ConfigManagerErrorCode 交叉校验
            public string Meaning = "";
            public string Suggestion = "";
        }

        /// <summary>运行 pnputil /enum-devices /problem 并解析本地化输出；失败返回空表 + 日志。</summary>
        public static List<ProblemDevice> Problems()
        {
            var list = new List<ProblemDevice>();
            string stdout;
            if (!Run("pnputil.exe", "/enum-devices /problem", out stdout))
            {
                Log.Write("DeviceCheck.Problems: pnputil failed");
                return list;
            }
            try
            {
                // 标签随系统语言变化：中英文都收
                string[] nameLabels = new string[] { "Device Description", "设备描述" };
                string[] instLabels = new string[] { "Instance ID", "实例 ID" };
                string[] clsLabels = new string[] { "Class Name", "类名" };
                string[] guidLabels = new string[] { "Class GUID", "类 GUID" };
                string[] manLabels = new string[] { "Manufacturer Name", "制造商名称" };
                string[] drvLabels = new string[] { "Driver Name", "驱动程序名称" };
                string[] staLabels = new string[] { "Status", "状态" };
                string[] probLabels = new string[] { "Problem Code", "问题代码" };

                ProblemDevice cur = null;
                string[] lines = stdout.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);
                for (int li = 0; li < lines.Length; li++)
                {
                    string line = lines[li].Trim();
                    if (line.Length == 0)
                    {
                        if (cur != null && cur.InstanceId.Length > 0) { list.Add(Finish(cur)); cur = null; }
                        continue;
                    }
                    int colon = line.IndexOf(':');
                    if (colon <= 0) continue;
                    string label = line.Substring(0, colon).Trim();
                    string value = line.Substring(colon + 1).Trim();
                    if (Matches(label, instLabels))
                    {
                        if (cur != null && cur.InstanceId.Length > 0) list.Add(Finish(cur));
                        cur = new ProblemDevice();
                        cur.InstanceId = value;
                        continue;
                    }
                    if (cur == null) continue;
                    if (Matches(label, nameLabels)) cur.Name = value;
                    else if (Matches(label, clsLabels)) cur.ClassName = value;
                    else if (Matches(label, manLabels)) cur.Manufacturer = value;
                    else if (Matches(label, drvLabels)) cur.InfName = value;
                    else if (Matches(label, staLabels)) cur.Status = value;
                    else if (Matches(label, probLabels))
                    {
                        // "Problem Code: 22 (CM_PROB_DISABLED)" 之类，取开头数字即可
                        int code;
                        if (TryLeadingInt(value, out code)) cur.WmiCode = code;
                    }
                }
                if (cur != null && cur.InstanceId.Length > 0) list.Add(Finish(cur));
            }
            catch (Exception ex)
            {
                Log.Write("DeviceCheck.Problems parse: " + ex.Message);
            }
            Log.Write("DeviceCheck.Problems: {0} problem device(s)", list.Count);
            return list;
        }

        /// <summary>Problems() 的别名（部分调用方按 List 命名）。</summary>
        public static List<ProblemDevice> List()
        {
            return Problems();
        }

        /// <summary>问题设备的修复提示文本（每条一行）。</summary>
        public static List<string> RepairHints()
        {
            var hints = new List<string>();
            var list = Problems();
            for (int i = 0; i < list.Count; i++)
            {
                ProblemDevice d = list[i];
                hints.Add(d.Name + " [" + d.InstanceId + "]: " + d.Suggestion);
            }
            if (hints.Count == 0) hints.Add("设备状态正常，未发现 PnP 问题设备。");
            return hints;
        }

        /// <summary>问题设备汇总的一行文本，用于 OSD/托盘。</summary>
        public static string Summary()
        {
            int n = Problems().Count;
            return n == 0 ? "设备状态正常" : string.Format("{0} 个设备有问题", n);
        }

        static ProblemDevice Finish(ProblemDevice d)
        {
            if (d.WmiCode < 0) d.WmiCode = ErrorCodeOf(d.InstanceId);
            d.Meaning = CodeMeaning(d.WmiCode);
            d.Suggestion = Suggest(d);
            return d;
        }

        static bool TryLeadingInt(string s, out int value)
        {
            value = -1;
            if (string.IsNullOrEmpty(s)) return false;
            int i = 0;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            if (i == 0) return false;
            return int.TryParse(s.Substring(0, i), out value);
        }

        static bool Matches(string label, string[] candidates)
        {
            for (int i = 0; i < candidates.Length; i++)
                if (string.Equals(label, candidates[i], StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        /// <summary>用 Win32_PnPEntity 交叉取 ConfigManagerErrorCode；实体未上报返回 -1。</summary>
        static int ErrorCodeOf(string instanceId)
        {
            try
            {
                string q = "SELECT ConfigManagerErrorCode FROM Win32_PnPEntity WHERE DeviceID='" +
                           instanceId.Replace("\\", "\\\\").Replace("'", "\\'") + "'";
                using (var s = new ManagementObjectSearcher(q))
                    foreach (ManagementObject mo in s.Get())
                        return Convert.ToInt32(mo["ConfigManagerErrorCode"]);
            }
            catch (Exception ex) { Log.Write("DeviceCheck.ErrorCodeOf: " + ex.Message); }
            return -1;
        }

        /// <summary>ConfigManagerErrorCode 的白话含义（只列确定值）。</summary>
        public static string CodeMeaning(int code)
        {
            switch (code)
            {
                case 0: return "工作正常";
                case 1: return "设备未配置";
                case 3: return "驱动程序损坏或内存不足";
                case 10: return "设备无法启动";
                case 18: return "驱动程序需重新安装";
                case 22: return "设备已禁用";
                case 24: return "设备不存在";
                case 28: return "驱动程序未安装";
                case 31: return "无可用驱动程序";
                default: return code < 0 ? "WMI 未报告" : "问题码 " + code + "（详见设备管理器）";
            }
        }

        /// <summary>每台设备的保守修复提示；不自动修复。</summary>
        public static string Suggest(ProblemDevice d)
        {
            if (d == null) return "";
            if (d.WmiCode == 22) return "被禁用：需要时用「启用设备」恢复（pnputil /enable-device \"" + d.InstanceId + "\"）";
            if (d.WmiCode == 28 || d.WmiCode == 31) return "缺驱动：安装对应驱动包后可消除";
            if (d.WmiCode == 18) return "重装驱动";
            if (string.IsNullOrEmpty(d.InfName)) return "无 INF 记录，检查 OEM 驱动包是否被移除";
            return "按问题码处理";
        }

        /// <summary>运行外部工具并抓 stdout；非零退出或超时返回 false。</summary>
        public static bool Run(string exe, string args, out string stdout)
        {
            stdout = "";
            try
            {
                var psi = new ProcessStartInfo(exe, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                using (var p = Process.Start(psi))
                {
                    stdout = p.StandardOutput.ReadToEnd();
                    if (!p.WaitForExit(15000))
                    {
                        try { p.Kill(); } catch { }
                        return false;
                    }
                    return p.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                Log.Write("DeviceCheck.Run({0}): {1}", exe, ex.Message);
                return false;
            }
        }
    }
}
