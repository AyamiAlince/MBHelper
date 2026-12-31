$out = "D:\BIOS 1.15(Service) _Firmware\MBHelper\tools\elev_result.txt"
$log = New-Object System.Collections.Generic.List[string]
function W($s){ $log.Add($s) }
try {
  $isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
  W "IsAdmin=$isAdmin"
  Add-Type -AssemblyName System.Windows.Forms
  # fan read through WMI
  $scope = New-Object System.Management.ManagementScope("\\.\root\WMI")
  $cls = New-Object System.Management.ManagementClass($scope, (New-Object System.Management.ManagementPath("OemWMIMethod")), $null)
  foreach($m in $cls.GetInstances()){
    $p = $m.GetMethodParameters("OemWMIfun")
    $b = New-Object byte[] 64; $b[0]=0x02; $b[1]=0x08; $p["u8Input"]=$b
    $r = $m.InvokeMethod("OemWMIfun", $p, $null)
    $o = [byte[]]$r["u8Output"]
    W ("fan0 status=" + $o[0] + " rpm=" + ($o[1] -bor ($o[2] -shl 8)))
    $b2 = New-Object byte[] 64; $b2[0]=0x02; $b2[1]=0x08; $b2[2]=1; $p["u8Input"]=$b2
    $r2 = $m.InvokeMethod("OemWMIfun", $p, $null)
    $o2 = [byte[]]$r2["u8Output"]
    W ("fan1 status=" + $o2[0] + " rpm=" + ($o2[1] -bor ($o2[2] -shl 8)))
    break
  }
} catch { W ("ERR " + $_.Exception.Message) }
$log | Set-Content -Path $out -Encoding UTF8
