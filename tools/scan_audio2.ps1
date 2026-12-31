$pat = 'DtsSoundStyle|DtsSoundEffectStatus|StereoSoundStyle|PlayOutEffect|HeadphoneSoundEffect'
$dirs = 'C:\Program Files\Honor\PCManager','C:\Program Files\Honor\BasicService','C:\Program Files\Honor\HunterCamp','C:\Program Files\Honor\HnLcdEnhancement','C:\Program Files\Honor\OSD'
foreach ($d in $dirs) {
  Get-ChildItem $d -Recurse -Include *.dll,*.exe -ErrorAction SilentlyContinue | ForEach-Object {
    try {
      $b = [IO.File]::ReadAllBytes($_.FullName)
      $a = [Text.Encoding]::ASCII.GetString($b)
      $u = [Text.Encoding]::Unicode.GetString($b)
      if ($a -match $pat -or $u -match $pat) { $_.FullName }
    } catch {}
  }
}
