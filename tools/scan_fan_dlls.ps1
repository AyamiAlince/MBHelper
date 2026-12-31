$dirs = 'C:\Program Files\Honor\HunterCamp','C:\Program Files\Honor\PCManager','C:\Program Files\Honor\BasicService'
$pat = 'SetFan|FanSpeed|Fan0Target|FanRpm|FanControl'
foreach ($d in $dirs) {
  Get-ChildItem $d -Filter *.dll -Recurse -ErrorAction SilentlyContinue | ForEach-Object {
    try {
      $a = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($_.FullName))
      if ($a -match $pat) { $_.FullName }
    } catch {}
  }
}
