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
        var cls = new ManagementClass(new ManagementScope(@"root\WMI"), new ManagementPath("OemWMIMethod"), null);
        foreach (ManagementObject mo in cls.GetInstances()) { inst = mo; break; }
        var sb = new StringBuilder();
        sb.AppendLine("get 0x1306 = " + Hex(Call(0x1306, -1, -1), 16));
        sb.AppendLine("get 0x1206 = " + Hex(Call(0x1206, -1, -1), 16));
        for (int v = 0; v <= 5; v++)
        {
            var w = Call(0x1406, v, -1);
            System.Threading.Thread.Sleep(500);
            var g = Call(0x1306, -1, -1);
            sb.AppendLine("set 0x1406 " + v + " => w=" + Hex(w, 8) + " r=" + Hex(g, 8));
        }
        // try setting back to original value 4
        var back = Call(0x1406, 4, -1);
        sb.AppendLine("restore 0x1406 4 => w=" + Hex(back, 8) + " r=" + Hex(Call(0x1306, -1, -1), 8));
        System.IO.File.WriteAllText(@"C:\Users\chenheike\kbd_probe.txt", sb.ToString());
    }
}
