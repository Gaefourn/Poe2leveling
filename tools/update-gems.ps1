# Régénère src\gems.tsv (noms en jeu + tier des gems) depuis les données open source de Path of Building PoE2.
# À lancer à la main après un patch qui ajoute des gems, puis relancer build.ps1.
# L'app elle-même ne fait aucun appel réseau : elle lit seulement gems.tsv.
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$tmp = Join-Path $env:TEMP ("pob-gems-" + [guid]::NewGuid())
New-Item -ItemType Directory -Force $tmp | Out-Null
$lua = Join-Path $tmp "Gems.lua"
Invoke-WebRequest "https://raw.githubusercontent.com/PathOfBuildingCommunity/PathOfBuilding-PoE2/dev/src/Data/Gems.lua" -OutFile $lua -UseBasicParsing
$t = Get-Content $lua -Raw
$sb = New-Object Text.StringBuilder
[void]$sb.AppendLine("# gameId`tnom en jeu`ttier`tsupport  (source : Path of Building PoE2, src/Data/Gems.lua, licence MIT)")
$seen = @{}
foreach ($b in [regex]::Matches($t, '(?s)\t\["([^"]+)"\] = \{(.*?)\n\t\},')) {
  $body = $b.Groups[2].Value
  $gid = [regex]::Match($body, 'gameId = "([^"]+)"').Groups[1].Value
  if (-not $gid -or $seen[$gid]) { continue }
  $seen[$gid] = 1
  $n = [regex]::Match($body, '\bname = "([^"]+)"').Groups[1].Value
  $tier = [regex]::Match($body, 'Tier = (\d+)').Groups[1].Value; if (-not $tier) { $tier = "0" }
  [void]$sb.AppendLine("$gid`t$n`t$tier`t$([int]($body -match 'support = true'))")
}
[IO.File]::WriteAllText((Join-Path $root "src\gems.tsv"), $sb.ToString(), (New-Object Text.UTF8Encoding $false))
Remove-Item $tmp -Recurse -Force
"gems.tsv : $($seen.Count) gems"
