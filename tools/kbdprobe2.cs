using System;
using System.Management;
using System.Text;

class P
{
    static ManagementObject inst;

    static byte[] Call(uint cmd, int a2, int a3)
    {
        var b = new byte[64];
        b[0] = (byte)cmd; b[1] = (byte)(cmd >> 8); b[2] = (byte)(cmd >> 16); b[3] = (byte)(cmd >> 24);
        if (a2 >= 0) b[2] = (byte)a2;
        if (a3 >= 0) b[3] = (byte)a3;
        var inP = inst.GetMethodParameters("OemWMIfun");
        inP["u8Input"] = b;
        var outP = inst.InvokeMethod("OemWMIfun", inP, null);
        return outP["u8Output"] as byte[];
    }

    static string Hex(byte[] r, int n)
    {
        if (r == null) return "null";
        var sb = new StringBuilder();
        for (int i = 0; i < n && i < r.Length; i++) sb.Append(r[i].ToString("X2")).Append(' ');
        return sb.ToString().Trim();
    }

    static void Main()
    {
        var sb = new StringBuilder();
        try
        {
            var cls = new ManagementClass(new ManagementScope(@"root\WMI"), new ManagementPath("OemWMIMethod"), null);
            foreach (ManagementObject mo in cls.GetInstances()) { inst = mo; break; }

            var orig = Call(0x1306, -1, -1);
            var origT = Call(0x1206, -1, -1);
            sb.AppendLine("orig mode 0x1306 = " + Hex(orig, 16));
            sb.AppendLine("orig timeout 0x1206 = " + Hex(origT, 16));

            foreach (int v in new[] { 0x10, 0x02, 0x03, 0x04 })
            {
                var w = Call(0x1406, v, -1);
                System.Threading.Thread.Sleep(400);
                sb.AppendLine("set 0x1406 " + v.ToString("X2") + " => w=" + Hex(w, 8) + " r=" + Hex(Call(0x1306, -1, -1), 8));
            }

            int origSec = (origT != null && origT.Length > 2) ? (origT[1] | (origT[2] << 8)) : 30;
            sb.AppendLine("origSec=" + origSec);
            foreach (int sec in new[] { 30, 300, 600 })
            {
                var w = Call(0x1106, sec & 0xFF, (sec >> 8) & 0xFF);
                System.Threading.Thread.Sleep(300);
                var g = Call(0x1206, -1, -1);
                int got = (g != null && g.Length > 2) ? (g[1] | (g[2] << 8)) : -1;
                sb.AppendLine("set 0x1106 " + sec + " => w=" + Hex(w, 8) + " timeout=" + got + " raw=" + Hex(g, 8));
            }

            // restore
            int m0 = orig != null && orig.Length > 1 ? orig[1] : 4;
            Call(0x1406, m0, -1);
            Call(0x1106, origSec & 0xFF, (origSec >> 8) & 0xFF);
            System.Threading.Thread.Sleep(300);
            sb.AppendLine("restored mode=" + Hex(Call(0x1306, -1, -1), 8) + " timeout=" + Hex(Call(0x1206, -1, -1), 8));
        }
        catch (Exception ex)
        {
            sb.AppendLine("EX: " + ex.Message);
        }
        System.IO.File.WriteAllText(@"C:\Users\chenheike\kbd_probe2.txt", sb.ToString());
    }
}
