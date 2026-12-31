using System; using System.IO; using System.Text; using System.Collections.Generic;
namespace MBHelper { static class DocDump { static void Main() {
var sb=new StringBuilder();
string[] files=Directory.GetFiles("src","*.cs");
Array.Sort(files);
foreach(string f in files){ sb.AppendLine("### "+Path.GetFileName(f)); foreach(var l in File.ReadLines(f,null)){ string t=l.Trim(); if((t.StartsWith("///")||t.StartsWith("//"))&&t.Length>12) sb.AppendLine("  "+t); else if(t.StartsWith("public static class")||t.StartsWith("public sealed class")||t.StartsWith("public class")) sb.AppendLine("  "+t); } }
File.WriteAllText("tools\\_docdump.txt",sb.ToString(),Encoding.UTF8);
} } }
