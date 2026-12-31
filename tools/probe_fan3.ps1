$ErrorActionPreference = 'Continue'
$out = Join-Path $PSScriptRoot 'probe_fan3_result.txt'
function Log($s) { Add-Content -Path $out -Value $s -Encoding UTF8 }
Set-Content -Path $out -Value ("admin=" + ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) -Encoding UTF8

$src = @'
using System;
using System.Management;
using System.Runtime.InteropServices;
public static class P3 {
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
  public static string Hex(byte[] r){ if(r==null) return "null"; var s=""; for(int i=0;i<12 && i<r.Length;i++) s+=r[i].ToString("X2")+" "; return s; }

  [DllImport(@"C:\Program Files\Honor\HunterCamp\HNSDK.dll")] public static extern int HNSDK_Init();
  [DllImport(@"C:\Program Files\Honor\HunterCamp\HNSDK.dll")] public static extern int HNSDK_GetPerformanceMode();
  [DllImport(@"C:\Program Files\Honor\HunterCamp\HNSDK.dll")] public static extern int HNSDK_GetHunterSurpportFanLevel();
  [DllImport(@"C:\Program Files\Honor\HunterCamp\HNSDK.dll")] public static extern int HNSDK_IsFanLevelEnable();
  [DllImport(@"C:\Program Files\Honor\HunterCamp\HNSDK.dll")] public static extern int HNSDK_IsCostomFanSupport();
  [DllImport(@"C:\Program Files\Honor\HunterCamp\HNSDK.dll")] public static extern int HNSDK_IsSystemFanSupport();
  [DllImport(@"C:\Program Files\Honor\HunterCamp\HNSDK.dll")] public static extern int HNSDK_AdjustSmartFan(byte level);
  [DllImport(@"C:\Program Files\Honor\HunterCamp\HNSDK.dll")] public static extern int HNSDK_SetFanFull(byte on);
  [DllImport(@"C:\Program Files\Honor\HunterCamp\HNSDK.dll")] public static extern int HNSDK_SetCosFanStatus(byte on);
  [DllImport(@"C:\Program Files\Honor\HunterCamp\HNSDK.dll")] public static extern int HNSDK_SetCostomFanData(byte[] data);
}
'@
try { Add-Type -TypeDefinition $src -ReferencedAssemblies System.Management } catch { Log ("ADDTYPE ERR: " + $_.Exception.Message); exit 1 }

function Rpm() { return [P3]::Rpm() }
function Say($s) { Log $s; Write-Host $s }
Say ("init=" + [P3]::HNSDK_Init())
Say ("mode=" + [P3]::HNSDK_GetPerformanceMode() + " supLvl=" + [P3]::HNSDK_GetHunterSurpportFanLevel() + " lvlEn=" + [P3]::HNSDK_IsFanLevelEnable() + " cosSup=" + [P3]::HNSDK_IsCostomFanSupport() + " sysSup=" + [P3]::HNSDK_IsSystemFanSupport())
Say ("rpm start=" + (Rpm))

Say ("SetCosFanStatus(1)=" + [P3]::HNSDK_SetCosFanStatus(1))
Start-Sleep -Milliseconds 800
Say ("rpm=" + (Rpm))

foreach ($lv in 0,1,2,3,4) {
  $r = [P3]::HNSDK_AdjustSmartFan([byte]$lv)
  Start-Sleep -Milliseconds 1500
  Say ("AdjustSmartFan($lv)=" + $r + " rpm=" + (Rpm))
}

# custom fan data: 10 bytes (try curve-ish values)
$data = [byte[]]@(0,0,0,0,0,0,0,0,0,0)
Say ("SetCostomFanData(zeros)=" + [P3]::HNSDK_SetCostomFanData($data))
Start-Sleep -Milliseconds 800
$data2 = [byte[]]@(30,40,50,60,70,80,90,100,110,120)
Say ("SetCostomFanData(ramp)=" + [P3]::HNSDK_SetCostomFanData($data2))
Start-Sleep -Milliseconds 800
Say ("AdjustSmartFan(4)=" + [P3]::HNSDK_AdjustSmartFan(4))
Start-Sleep -Milliseconds 1500
Say ("rpm=" + (Rpm))

Say ("0D07 lv=3 -> " + [P3]::Hex([P3]::Raw([byte[]]@(0x07,0x0D,3))))
Start-Sleep -Milliseconds 1500
Say ("rpm=" + (Rpm))

Say ("SetFanFull(1)=" + [P3]::HNSDK_SetFanFull(1))
Start-Sleep -Milliseconds 1500
Say ("rpm=" + (Rpm))
Say ("SetFanFull(0)=" + [P3]::HNSDK_SetFanFull(0))
Start-Sleep -Milliseconds 800
Say ("SetCosFanStatus(0)=" + [P3]::HNSDK_SetCosFanStatus(0))
Say ("AdjustSmartFan(0)=" + [P3]::HNSDK_AdjustSmartFan(0))
Start-Sleep -Milliseconds 1500
Say ("rpm end=" + (Rpm))
