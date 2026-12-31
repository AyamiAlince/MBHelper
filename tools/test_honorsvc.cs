using System;
using System.Collections.Generic;
namespace MBHelper {
    static class TestMain {
        static void Main() {
            Config.InitPaths();
            List<HonorServiceInfo> l = HonorServices.List();
            Console.WriteLine("count=" + l.Count);
            foreach (HonorServiceInfo s in l) Console.WriteLine(s.Line());
            Console.WriteLine("anyDisabled=" + HonorServices.AnyDisabled());
        }
    }
}
