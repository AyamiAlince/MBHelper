$ErrorActionPreference = 'Continue'
$out = Join-Path $PSScriptRoot 'probe_fan2_result.txt'
function Log($s) { Add-Content -Path $out -Value $s -Encoding UTF8 }
Set-Content -Path $out -Value ("admin=" + ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) -Encoding UTF8

$src = @'
using System;
using System.Management;
public static class P2 {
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
}
'@
try { Add-Type -TypeDefinition $src -ReferencedAssemblies System.Management } catch { Log ("ADDTYPE ERR: " + $_.Exception.Message); exit 1 }

function Rpm() { return [P2]::Rpm() }
Log ("rpm start=" + (Rpm))

for ($lv = 0; $lv -le 4; $lv++) {
  $r = [P2]::Raw([byte[]]@(0x07,0x0D, [byte]$lv))
  Log ("0D07 lv=$lv -> " + [P2]::Hex($r))
  Start-Sleep -Milliseconds 1200
  Log ("   rpm=" + (Rpm))
}
[P2]::Raw([byte[]]@(0x07,0x0D, 0)) | Out-Null
Start-Sleep -Milliseconds 800

foreach ($v in 1,0) {
  $r = [P2]::Raw([byte[]]@(0x02,0x1A, 2, 2, 2, [byte]$v))
  Log ("1A02 full=$v -> " + [P2]::Hex($r))
  Start-Sleep -Milliseconds 1500
  Log ("   rpm=" + (Rpm))
}

foreach ($v in 1,0) {
  $r = [P2]::Raw([byte[]]@(0x02,0x1A, 2, [byte]$v))
  Log ("1A02 cos=$v -> " + [P2]::Hex($r))
  Start-Sleep -Milliseconds 800
}

Log ("0E07 -> " + [P2]::Hex([P2]::Raw([byte[]]@(0x07,0x0E))))
Log ("0E07 arg0 -> " + [P2]::Hex([P2]::Raw([byte[]]@(0x07,0x0E,0))))
Log ("0E0D -> " + [P2]::Hex([P2]::Raw([byte[]]@(0x0D,0x0E))))
