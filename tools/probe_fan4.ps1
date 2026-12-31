$ErrorActionPreference = 'Continue'
$out = Join-Path $PSScriptRoot 'probe_fan4_result.txt'
function Log($s) { Add-Content -Path $out -Value $s -Encoding UTF8 }
Set-Content -Path $out -Value ("admin=" + ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) -Encoding UTF8

$src = @'
using System;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
public static class P4 {
  static ManagementObject inst;
  static void Init(){ if(inst!=null) return; var s=new ManagementScope(@"\\.\root\WMI"); var c=new ManagementClass(s,new ManagementPath("OemWMIMethod"),null); foreach(ManagementObject m in c.GetInstances()){inst=m;break;} }
  public static byte[] Raw(byte[] b){
    Init(); if(inst==null) return null;
    try {
      var p=inst.GetMethodParameters("OemWMIfun");
      byte[] inp=new byte[64]; Array.Copy(b, inp, Math.Min(b.Length,64));
      p["u8Input"]=inp; var r=inst.InvokeMethod("OemWMIfun",p,null); return (byte[])r["u8Output"];
    } catch(Exception e) { Console.WriteLine("ERR "+e.Message); return null; }
  }
  public static int Rpm(){ var r=Raw(new byte[]{0x02,0x08}); if(r==null) return -1; return r[1] | (r[2]<<8); }
  public static int Temp(){ var r=Raw(new byte[]{0x02,0x02}); if(r==null) return -1; return r[1]; }
  public static string Hex(byte[] r){ if(r==null) return "null"; var s=""; for(int i=0;i<12 && i<r.Length;i++) s+=r[i].ToString("X2")+" "; return s; }
  [DllImport(@"C:\Program Files\Honor\HunterCamp\HNSDK.dll")] public static extern int HNSDK_Init();
  [DllImport(@"C:\Program Files\Honor\HunterCamp\HNSDK.dll")] public static extern int HNSDK_AdjustSmartFan(byte level);
  [DllImport(@"C:\Program Files\Honor\HunterCamp\HNSDK.dll")] public static extern int HNSDK_SetFanFull(byte on);
  public static void Stress(int ms){
    int n = Environment.ProcessorCount; var th = new Thread[n];
    for (int i=0;i<n;i++){ th[i]=new Thread(delegate(){ var sw=System.Diagnostics.Stopwatch.StartNew(); double x=0; while(sw.ElapsedMilliseconds<ms){ x+=Math.Sqrt(x+1.0); } }); th[i].Start(); }
    for (int i=0;i<n;i++) th[i].Join();
  }
}
'@
try { Add-Type -TypeDefinition $src -ReferencedAssemblies System.Management } catch { Log ("ADDTYPE ERR: " + $_.Exception.Message); exit 1 }

function Say($s) { Log $s; Write-Host $s }
Say ("init=" + [P4]::HNSDK_Init())
Say ("baseline rpm=" + [P4]::Rpm() + " temp=" + [P4]::Temp())

Say ("level=4 ret=" + [P4]::HNSDK_AdjustSmartFan(4))
Start-Sleep -Milliseconds 500
Say ("before stress rpm=" + [P4]::Rpm() + " temp=" + [P4]::Temp())
[P4]::Stress(8000) | Out-Null
Say ("after 8s stress(lv4) rpm=" + [P4]::Rpm() + " temp=" + [P4]::Temp())
Start-Sleep -Milliseconds 1000
Say ("  +1s rpm=" + [P4]::Rpm() + " temp=" + [P4]::Temp())

Say ("level=0 ret=" + [P4]::HNSDK_AdjustSmartFan(0))
Start-Sleep -Milliseconds 500
Say ("before stress(lv0) rpm=" + [P4]::Rpm() + " temp=" + [P4]::Temp())
[P4]::Stress(8000) | Out-Null
Say ("after 8s stress(lv0) rpm=" + [P4]::Rpm() + " temp=" + [P4]::Temp())
Start-Sleep -Milliseconds 1000
Say ("  +1s rpm=" + [P4]::Rpm() + " temp=" + [P4]::Temp())

# full fan with correct byte layout: 02 1A 02 02 00 on
foreach ($v in 1,0) {
  $r = [P4]::Raw([byte[]]@(0x02,0x1A,0x02,0x02,0x00,[byte]$v))
  Say ("1A02 full=$v -> " + [P4]::Hex($r) + " rpm=" + [P4]::Rpm())
  Start-Sleep -Milliseconds 1200
}
# also 0x0D07 with arg on/off style
Say ("0D07 lv=4 -> " + [P4]::Hex([P4]::Raw([byte[]]@(0x07,0x0D,4))))
Start-Sleep -Milliseconds 800
Say ("rpm=" + [P4]::Rpm() + " temp=" + [P4]::Temp())
Say ("0D07 lv=0 -> " + [P4]::Hex([P4]::Raw([byte[]]@(0x07,0x0D,0))))
