using System;
using System.IO;
using System.Text;
namespace MBHelper {
    static class TestMain {
        static StringBuilder sb = new StringBuilder();
        static void Dump(string title) {
            sb.AppendLine("=== " + title);
            foreach (HonorServiceInfo s in HonorServices.List()) sb.AppendLine("  " + s.Line());
        }
        static void Main() {
            Config.InitPaths();
            Dump("before");
            string r; bool ok = HonorServices.Disable(out r);
            sb.AppendLine("DISABLE ok=" + ok); sb.AppendLine(r);
            Dump("after disable");
            ok = HonorServices.Restore(out r);
            sb.AppendLine("RESTORE ok=" + ok); sb.AppendLine(r);
            Dump("after restore");
            File.WriteAllText(@"D:\BIOS 1.15(Service) _Firmware\MBHelper\tools\test_honorsvc_result.txt", sb.ToString(), Encoding.UTF8);
        }
    }
}
