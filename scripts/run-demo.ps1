# Nachweis-Harness: startet BpPatch.Demo.exe ueber den Patch-Launcher.
#
# Ersetzt durch: BpTools.exe demo
# Diese Datei bleibt als Kompatibilitaets-Wrapper erhalten.
param(
  [string]$BpDir = "C:\Program Files\Blue Prism Limited\Blue Prism Automate",
  [string]$PatchDir = (Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts\patchdir")
)

$ErrorActionPreference = "Stop"
$tools = Join-Path $PatchDir "BpTools.exe"
if (-not (Test-Path $tools)) { throw "BpTools.exe fehlt: $tools (erst die Solution bauen: dotnet build src\bp-fixes.slnx)" }

& $tools demo --bp-dir $BpDir --patch-dir $PatchDir
exit $LASTEXITCODE
