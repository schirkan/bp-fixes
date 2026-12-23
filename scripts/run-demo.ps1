param(
  [string]$BpDir = "C:\Program Files\Blue Prism Limited\Blue Prism Automate",
  [string]$PatchDir = (Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts\patchdir")
)

$ErrorActionPreference = "Stop"
Copy-Item (Join-Path (Split-Path -Parent $PSScriptRoot) "patches\demo-trace\patch.json") $PatchDir -Force

Write-Host "--- ohne Patch (Originalverhalten) ---"
& (Join-Path $PatchDir "BpPatch.Demo.exe") $BpDir $PatchDir (Join-Path $PatchDir "plan-leer.json")

Write-Host "--- mit Patch (externer Hook) ---"
& (Join-Path $PatchDir "BpPatch.Demo.exe") $BpDir $PatchDir (Join-Path $PatchDir "patch.json")