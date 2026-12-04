# Compile PoE2Guide.exe avec le compilateur C# fourni par Windows (.NET Framework 4).
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$csc  = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$out  = Join-Path $root "dist"
New-Item -ItemType Directory -Force $out | Out-Null

& $csc /nologo /target:winexe /optimize+ /codepage:65001 /win32icon:"$root\src\app.ico" `
  /out:"$out\PoE2Guide.exe" `
  /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll `
  "$root\src\PoE2Guide.cs"
if ($LASTEXITCODE -ne 0) { throw "Compilation échouée" }

Copy-Item "$root\src\guide.json" "$out\guide.json" -Force
Copy-Item "$root\src\guide.en.json" "$out\guide.en.json" -Force
Copy-Item "$root\src\gems.tsv" "$out\gems.tsv" -Force
if (Test-Path "$out\layouts.json") { Remove-Item "$out\layouts.json" -Force }
"OK -> $out\PoE2Guide.exe"
