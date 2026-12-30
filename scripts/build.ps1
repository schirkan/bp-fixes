# Baut alle Projekte der Solution und legt das Ergebnis in artifacts\patchdir ab.

# Die eigentlichen Build-Schritte (Sammeln der Binaries, Kopieren der Config) stehen in
# src\Directory.Solution.targets. Sie greifen bei jedem Build der Solution - auch wenn
# sie direkt aus Visual Studio oder per "dotnet build" ausgefuehrt wird.
#
# Dieser Wrapper ist nur noch der kurze Weg fuer die Kommandozeile.

param([string]$Configuration = "Release")

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $root "src\bp-fixes.sln"

if (-not (Test-Path $solution)) { throw "Solution nicht gefunden: $solution" }

Write-Host "build $solution ($Configuration)"
dotnet build $solution -c $Configuration -v minimal | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Build fehlgeschlagen (Exit $LASTEXITCODE)" }

$out = Join-Path $root "artifacts\patchdir"
Write-Host ""
Write-Host "Deployment-Ordner: $out"
Get-ChildItem $out | Select-Object Name,Length | Format-Table -AutoSize | Out-Host
