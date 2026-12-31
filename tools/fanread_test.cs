using System;
using System.Management;
static class P {
  static void Main() {
    try {
      var s = new ManagementScope(@"\\.\root\WMI");
      var c = new ManagementClass(s, new ManagementPath("OemWMIMethod"), null);
      foreach (ManagementObject m in c.GetInstances()) {
        var p = m.GetMethodParameters("OemWMIfun");
        byte[] b = new byte[64]; b[0] = 0x02; b[1] = 0x08;
        p["u8Input"] = b;
        var r = m.InvokeMethod("OemWMIfun", p, null);
        var o = (byte[])r["u8Output"];
        Console.WriteLine("fan0 status=" + o[0] + " rpm=" + (o[1] | (o[2] << 8)));
        break;
      }
    } catch (Exception e) { Console.WriteLine("ERR " + e.Message); }
  }
}
