# Kopiert den Deployment-Ordner auf ein Zielsystem.
#
# Ersetzt durch: BpTools.exe deploy --target <Verzeichnis>
# Diese Datei bleibt als Kompatibilitaets-Wrapper erhalten.
#
# Wichtig: die zentrale Config (bp-patch.config.json) wird mitkopiert - ohne sie
# koennen die Feature-Flags auf dem Zielsystem nicht abgeschaltet werden.
param(
  [string]$Target = "C:\BP-Patches",
  [string]$BpDir = "C:\Program Files\Blue Prism Limited\Blue Prism Automate",
  [string]$PatchDir = (Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts\patchdir")
)

$ErrorActionPreference = "Stop"
$tools = Join-Path $PatchDir "BpTools.exe"
if (-not (Test-Path $tools)) { throw "BpTools.exe fehlt: $tools (erst die Solution bauen: dotnet build src\bp-fixes.slnx)" }

& $tools deploy --target $Target --bp-dir $BpDir --patch-dir $PatchDir
exit $LASTEXITCODE
