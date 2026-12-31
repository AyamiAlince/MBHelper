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
            var origT = Call(0x1206, -1, -1);
            int origSec = (origT != null && origT.Length > 2) ? (origT[1] | (origT[2] << 8)) : 15;
            sb.AppendLine("orig=" + origSec);
            foreach (int sec in new[] { 0, 15 })
            {
                var w = Call(0x1106, sec & 0xFF, (sec >> 8) & 0xFF);
                System.Threading.Thread.Sleep(300);
                var g = Call(0x1206, -1, -1);
                int got = (g != null && g.Length > 2) ? (g[1] | (g[2] << 8)) : -1;
                sb.AppendLine("set " + sec + " => w=" + Hex(w, 8) + " got=" + got);
            }
            Call(0x1106, origSec & 0xFF, (origSec >> 8) & 0xFF);
            System.Threading.Thread.Sleep(200);
            sb.AppendLine("restored=" + Hex(Call(0x1206, -1, -1), 8));
        }
        catch (Exception ex) { sb.AppendLine("EX: " + ex.Message); }
        System.IO.File.WriteAllText(@"C:\Users\chenheike\kbd_probe3.txt", sb.ToString());
    }
}
