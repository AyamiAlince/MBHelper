$files = @(
 'C:\Program Files\Honor\HunterCamp\HNSDK.dll',
 'C:\Program Files\Honor\HunterCamp\HardwareSdk.dll',
 'C:\Program Files\Honor\PCManager\plugins\hn_plugin_doctor.dll',
 'C:\Program Files\Honor\PCManager\plugins\PerfCommonPlugin.dll',
 'C:\Program Files\Honor\PCManager\HardwareSdk.dll',
 'C:\Program Files\Honor\PCManager\HardwareHal.dll'
)
foreach ($f in $files) {
  if (!(Test-Path $f)) { continue }
  $bytes = [IO.File]::ReadAllBytes($f)
  $u = [Text.Encoding]::Unicode.GetString($bytes)
  $hits = [regex]::Matches($u, '[\u0020-\u007E]{5,}') | ForEach-Object Value | Where-Object { $_ -match 'Fan|风扇|转速|RPM|SmartAudio|智慧音频' } | Select-Object -Unique -First 40
  Write-Host "=== $f"
  $hits | ForEach-Object { $_ }
}
