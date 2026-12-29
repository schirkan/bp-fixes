param([string]$Configuration = "Release")

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root "src"
$out = Join-Path $root "artifacts\patchdir"

New-Item -ItemType Directory -Force -Path $out | Out-Null
foreach ($proj in "BpPatch.Runtime","BpPatch.Demo","BpPatch.Inspect","BpPatch.Test","BpPatch.UiaTest","BpTools","BpLauncher") {
  $p = Join-Path $src "$proj\$proj.csproj"
  Write-Host "build $proj"
  dotnet build $p -c $Configuration -v minimal | Out-Host
  if ($LASTEXITCODE -ne 0) { throw "Build fehlgeschlagen: $proj" }
  $bin = Join-Path $src "$proj\bin\$Configuration"
  # Manche Projekte legen die Ausgabe unter bin\<Config>\net48 ab
  if (Test-Path (Join-Path $bin "net48")) { $bin = Join-Path $bin "net48" }
  Copy-Item (Join-Path $bin "*.dll") $out -Force
  Copy-Item (Join-Path $bin "*.exe") $out -Force
}

# Zentrale Config (Feature-Flags aller Fixes) ins Deployment legen.
# Existiert dort bereits eine Datei, bleibt sie unveraendert - eigene Werte bleiben erhalten.
$cfgTemplate = Join-Path $root "config\bp-patch.config.json"
$cfgTarget = Join-Path $out "bp-patch.config.json"
if (Test-Path $cfgTemplate) {
  if (Test-Path $cfgTarget) {
    Write-Host "Config $cfgTarget existiert bereits - unveraendert gelassen"
  } else {
    Copy-Item $cfgTemplate $cfgTarget -Force
    Write-Host "Config kopiert: $cfgTarget"
  }
}

Write-Host "Deployment-Ordner: $out"
Get-ChildItem $out | Select-Object Name,Length | Format-Table -AutoSize | Out-Host