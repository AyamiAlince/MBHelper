$pat = 'IntelligentFanControl|SmartFanMode|SubSmartFanMode|UserFanIndex|FanLevel|FanSpeedConfig|NLDFanSettings'
$dirs = 'C:\Program Files\Honor\PCManager','C:\Program Files\Honor\BasicService','C:\Program Files\Honor\HunterCamp','C:\Program Files\Honor\HnRSMService','C:\Program Files\Honor\ZoneHost','C:\Program Files\Honor\Magicore'
foreach ($d in $dirs) {
  if (!(Test-Path $d)) { continue }
  Get-ChildItem $d -Recurse -Include *.dll,*.exe -ErrorAction SilentlyContinue | ForEach-Object {
    try {
      $b = [IO.File]::ReadAllBytes($_.FullName)
      $a = [Text.Encoding]::ASCII.GetString($b)
      $u = [Text.Encoding]::Unicode.GetString($b)
      if ($a -match $pat -or $u -match $pat) { $_.FullName }
    } catch {}
  }
}
