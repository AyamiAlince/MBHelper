$ErrorActionPreference = 'Continue'
$out = Join-Path $PSScriptRoot 'probe_admin_result.txt'
function Log($s) { Add-Content -Path $out -Value $s -Encoding UTF8 }
Set-Content -Path $out -Value ("admin=" + ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) -Encoding UTF8

$src = @'
using System;
using System.Management;
using System.Runtime.InteropServices;
public static class P {
  static ManagementObject inst;
  static void Init(){ if(inst!=null) return; var s=new ManagementScope(@"\\.\root\WMI"); var c=new ManagementClass(s,new ManagementPath("OemWMIMethod"),null); foreach(ManagementObject m in c.GetInstances()){inst=m;break;} }
  public static byte[] Call(int cmd,int a2,int a3){
    Init(); if(inst==null) return null;
    try {
      var p=inst.GetMethodParameters("OemWMIfun");
      byte[] b=new byte[64]; b[0]=(byte)(cmd&0xFF); b[1]=(byte)((cmd>>8)&0xFF); b[2]=(byte)a2; b[3]=(byte)a3;
      p["u8Input"]=b; var r=inst.InvokeMethod("OemWMIfun",p,null); return (byte[])r["u8Output"];
    } catch(Exception e) { Console.WriteLine("ERR "+e.Message); return null; }
  }
  [DllImport("C:\\Program Files\\Honor\\HunterCamp\\HNSDK.dll")] public static extern int HNSDK_Init();
  [DllImport("C:\\Program Files\\Honor\\HunterCamp\\HNSDK.dll")] public static extern int HNSDK_GetPerformanceMode();
  [DllImport("C:\\Program Files\\Honor\\HunterCamp\\HNSDK.dll")] public static extern int HNSDK_GetHunterSurpportFanLevel();
  [DllImport("C:\\Program Files\\Honor\\HunterCamp\\HNSDK.dll")] public static extern int HNSDK_IsFanLevelEnable();
  [DllImport("C:\\Program Files\\Honor\\HunterCamp\\HNSDK.dll")] public static extern int HNSDK_AdjustSmartFan(byte level);
  [DllImport("C:\\Program Files\\Honor\\HunterCamp\\HNSDK.dll")] public static extern int HNSDK_SetFanFull(byte on);
  [DllImport("C:\\Program Files\\Honor\\HunterCamp\\HNSDK.dll")] public static extern int HNSDK_GetFanSpeed(int fanId);
}
'@
try { Add-Type -TypeDefinition $src -ReferencedAssemblies System.Management } catch { Log ("ADDTYPE ERR: " + $_.Exception.Message); exit 1 }

function Hex($o) { if ($null -eq $o) { return "null" }; return (($o[0..5] | ForEach-Object { $_.ToString('X2') }) -join ' ') }
function Rpm($o) { if ($null -eq $o) { return -1 }; return ([int]$o[1] + 256 * [int]$o[2]) }

try { Log ("init=" + [P]::HNSDK_Init()) } catch { Log ("init ERR " + $_.Exception.Message) }
Log ("mode=" + [P]::HNSDK_GetPerformanceMode() + " lvlSup=" + [P]::HNSDK_GetHunterSurpportFanLevel() + " lvlEn=" + [P]::HNSDK_IsFanLevelEnable() + " hnFan=" + [P]::HNSDK_GetFanSpeed(0x100))
Log ("rpm(start)=" + (Rpm ([P]::Call(0x0802,0,0))))

$r = [P]::HNSDK_AdjustSmartFan(4); Log ("AdjustSmartFan(4) ret=" + $r)
for ($i = 0; $i -lt 8; $i++) { Start-Sleep -Milliseconds 1000; Log ("  t+" + ($i + 1) + "s rpm=" + (Rpm ([P]::Call(0x0802,0,0))) + " hn=" + [P]::HNSDK_GetFanSpeed(0x100)) }
$r = [P]::HNSDK_AdjustSmartFan(0); Log ("AdjustSmartFan(0) ret=" + $r)
Start-Sleep -Milliseconds 1500; Log ("rpm(restore)=" + (Rpm ([P]::Call(0x0802,0,0))))

$r = [P]::HNSDK_SetFanFull(1); Log ("SetFanFull(1) ret=" + $r)
for ($i = 0; $i -lt 5; $i++) { Start-Sleep -Milliseconds 1000; Log ("  full t+" + ($i + 1) + "s rpm=" + (Rpm ([P]::Call(0x0802,0,0)))) }
$r = [P]::HNSDK_SetFanFull(0); Log ("SetFanFull(0) ret=" + $r)
