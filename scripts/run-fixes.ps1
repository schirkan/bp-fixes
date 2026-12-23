param(
  [string]$BpDir = "C:\Program Files\Blue Prism Limited\Blue Prism Automate",
  [string]$PatchDir = (Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts\patchdir"),
  [switch]$PrepareOnly
)

# Startet Blue Prism ueber den eigenen Launcher mit den gepatchten Assemblies.
# Enthaelt Fix 01 (Performance der Studio-Filterung) und Fix 02 (Filterwert im Memory).

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

$plan = Join-Path $root "patches\combined\patch.json"
$planTarget = Join-Path $PatchDir "patch.json"
Copy-Item $plan $planTarget -Force

$args = @(
  "--bp-dir", "`"$BpDir`"",
  "--patch-dir", "`"$PatchDir`"",
  "--plan", "`"$planTarget`""
)
if ($PrepareOnly) { $args += "--prepare-only" }

& (Join-Path $PatchDir "BpLauncher.exe") @args
