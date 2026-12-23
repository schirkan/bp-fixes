param(
  [string]$BpDir = "C:\Program Files\Blue Prism Limited\Blue Prism Automate",
  [string]$PatchDir = (Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts\patchdir"),
  [switch]$PrepareOnly
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

$plan = Join-Path $root "patches\fix-02-studio-filter-memory\patch.json"
$planTarget = Join-Path $PatchDir "patch.json"
Copy-Item $plan $planTarget -Force

$args = @(
  "--bp-dir", "`"$BpDir`"",
  "--patch-dir", "`"$PatchDir`"",
  "--plan", "`"$planTarget`""
)
if ($PrepareOnly) { $args += "--prepare-only" }

Write-Host "=== Fix 02: Blue Prism ueber den Patch-Launcher starten ==="
Write-Host "Plan    : $plan"
Write-Host "PatchDir: $PatchDir"
Write-Host ""
$p = Start-Process -FilePath (Join-Path $PatchDir "BpLauncher.exe") -ArgumentList $args -PassThru -Wait
Write-Host "Launcher ExitCode: $($p.ExitCode)"

Write-Host ""
Write-Host "=== Studio-Filter-Log (bp-patch.log) ==="
$log = Join-Path $PatchDir "bp-patch.log"
if (Test-Path $log) {
  Select-String -Path $log -Pattern "StudioFilter" | Select-Object -Last 10 | ForEach-Object { $_.Line }
  Write-Host ""
  Write-Host "Erwartet nach dem Filtern im Studio: 'StudioFilter.Filtertext gemerkt: <Text>'"
  Write-Host "und nach dem Verlassen/Wiedereinsteigen: 'StudioFilter.Filter wiederhergestellt: <Text>'"
} else {
  Write-Host "Kein Log gefunden: $log"
}
