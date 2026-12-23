param(
  [string]$Target = "C:\BP-Patches",
  [string]$BpDir = "C:\Program Files\Blue Prism Limited\Blue Prism Automate"
)

$ErrorActionPreference = "Stop"
$src = Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts\patchdir"

Write-Host "Deployment nach $Target"
New-Item -ItemType Directory -Force -Path $Target | Out-Null
foreach ($f in "BpLauncher.exe","BpPatch.Runtime.dll","BpPatch.Demo.exe","dnlib.dll","patch.json") {
  $p = Join-Path $src $f
  if (Test-Path $p) { Copy-Item $p $Target -Force; Write-Host "  kopiert: $f" }
}

$bat = Join-Path $Target "Start-BluePrism-gepatcht.cmd"
@
@echo off
rem Startet Blue Prism ueber den Patch-Launcher (kein Eingriff in die Installation)
"%~dp0BpLauncher.exe" --bp-dir "__BPDIR__" --patch-dir "%~dp0" --plan "%~dp0patch.json"
@ | Set-Content -Path $bat -Encoding ASCII
(Get-Content $bat) -replace "__BPDIR__", $BpDir | Set-Content -Path $bat -Encoding ASCII

Write-Host "Startskript: $bat"
Write-Host "Hinweis: Beim ersten Start wird der Shadow-Ordner (Junctions/Hardlinks) angelegt."