# Publie une nouvelle version : met à jour AppVersion, compile, commit + tag, crée la GitHub Release.
# Usage : .\release.ps1 1.0.1 "Ce qui a changé"
param(
  [Parameter(Mandatory = $true)][string]$Version,
  [string]$Notes = ""
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
Set-Location $root
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Version attendue au format 1.2.3" }
if (git tag --list "v$Version") { throw "Le tag v$Version existe déjà" }

# 1. Numéro de version dans le code (lu par le bouton de mise à jour)
$src = Join-Path $root "src\PoE2Guide.cs"
$code = [IO.File]::ReadAllText($src, [Text.Encoding]::UTF8)
$code = [Regex]::Replace($code, 'AppVersion = "[^"]*"', "AppVersion = `"$Version`"")
[IO.File]::WriteAllText($src, $code, (New-Object Text.UTF8Encoding($true)))

# 2. Compilation (l'exe en cours d'exécution est mis de côté s'il bloque la copie)
$exe = Join-Path $root "dist\PoE2Guide.exe"
if (Test-Path $exe) { try { Remove-Item $exe -Force } catch { Move-Item $exe (Join-Path $env:TEMP ("PoE2Guide_old_" + (Get-Random) + ".exe")) -Force } }
& (Join-Path $root "build.ps1")

# 2b. Installeur (Inno Setup 6)
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe") | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "Inno Setup 6 introuvable (winget install JRSoftware.InnoSetup)" }
& $iscc /Q "/DMyVersion=$Version" (Join-Path $root "installer\PoE2Guide.iss")
if ($LASTEXITCODE -ne 0) { throw "Compilation de l'installeur échouée" }

# 3. Commit + tag + push
git add -A
git commit -m "v$Version $Notes"
git tag "v$Version"
git push
git push origin "v$Version"

# 4. Release GitHub avec les 3 fichiers que l'app télécharge
if (-not $Notes) { $Notes = "Version $Version" }
gh release create "v$Version" "dist\PoE2Guide-Setup.exe" "dist\PoE2Guide.exe" "dist\guide.json" "dist\guide.en.json" "dist\gems.tsv" --title "v$Version" --notes $Notes
"Release v$Version publiée."
