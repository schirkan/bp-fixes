param(
  [string]$BpDir = "C:\Program Files\Blue Prism Limited\Blue Prism Automate",
  [string]$PatchDir = (Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts\patchdir"),
  [switch]$PrepareOnly
)

# Startet Blue Prism ueber den eigenen Launcher mit den gepatchten Assemblies.
# Enthaelt Fix 01 (Performance der Studio-Filterung) und Fix 02 (Filterwert im Memory).
#
# Aufruf:
#   .\scripts\run-fixes.ps1                  # beide Fixes, startet Blue Prism
#   .\scripts\run-fixes.ps1 -PrepareOnly     # nur patchen, ohne Blue Prism zu starten
#
# Die Originalinstallation in $BpDir wird nie veraendert - die gepatchten Assemblies
# liegen ausschliesslich unter $PatchDir. Zum Rueckbau einfach Blue Prism ueber die
# regulaere Verknuepfung starten.

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

# Zentrale Config (Feature-Flags) bereitstellen - vorhandene Datei bleibt unveraendert.
$cfgTemplate = Join-Path $root "config\bp-patch.config.json"
$cfgTarget = Join-Path $PatchDir "bp-patch.config.json"
if (Test-Path $cfgTemplate) {
  if (-not (Test-Path $cfgTarget)) { Copy-Item $cfgTemplate $cfgTarget -Force }
}

$plan = Join-Path $root "patches\combined\patch.json"
$planTarget = Join-Path $PatchDir "patch.json"
Copy-Item $plan $planTarget -Force

$args = @(
  "--bp-dir", "`"$BpDir`"",
  "--patch-dir", "`"$PatchDir`"",
  "--plan", "`"$planTarget`""
)
if ($PrepareOnly) { $args += "--prepare-only" }

Write-Host "=== Fix 01 + Fix 02: Blue Prism ueber den Patch-Launcher starten ==="
Write-Host "Plan     : $plan"
Write-Host "PatchDir : $PatchDir"
Write-Host "BP-Dir   : $BpDir"
Write-Host ""
$p = Start-Process -FilePath (Join-Path $PatchDir "BpLauncher.exe") -ArgumentList $args -PassThru -Wait
Write-Host "Launcher ExitCode: $($p.ExitCode)"

if ($PrepareOnly) { Write-Host "Prepare-only: keine Anwendung gestartet."; return }

Write-Host ""
Write-Host "=== Studio-Filter-Log (bp-patch.log) ==="
$log = Join-Path $PatchDir "bp-patch.log"
if (Test-Path $log) {
  Select-String -Path $log -Pattern "StudioFilter" | Select-Object -Last 15 | ForEach-Object { $_.Line }
  Write-Host ""
  Write-Host "Erwartet beim Filtern im Studio:"
  Write-Host "  StudioFilterPerf.Filter angewandt: <Text> Treffer=<n> Knoten=<n> Dauer=<n> ms"
  Write-Host "  StudioFilter.Filtertext gemerkt: <Text>"
  Write-Host "und nach dem Verlassen/Wiedereinsteigen in den Studio-Tab:"
  Write-Host "  StudioFilter.Filter wiederhergestellt: <Text>"
} else {
  Write-Host "Kein Log gefunden: $log"
}
