# Vergleichsmessung Fix 01: optimierter Filterlauf gegen den Originalpfad.
#
# Ersetzt durch: BpTools.exe measure
# Diese Datei bleibt als Kompatibilitaets-Wrapper erhalten.
#
# Beide Laeufe laufen auf demselben Rechner, mit demselben Blue-Prism-Aufbau und
# demselben Filtertext. Der einzige Unterschied ist die Umgebungsvariable
# BP_PATCH_BASELINE=1:
#
#   ohne Baseline : der optimierte Filterlauf (Fix 01)
#   mit Baseline  : der Originalpfad (ClearGroupCache + FilterByNode mit ExpandAll)
#
# Dieses Skript muss in der interaktiven Sitzung laufen (UIA braucht den Desktop).
param(
  [string]$Filter = 'system'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$patchDir = Join-Path $root 'artifacts\patchdir'
$tools = Join-Path $patchDir "BpTools.exe"
if (-not (Test-Path $tools)) { throw "BpTools.exe fehlt: $tools (erst die Solution bauen: dotnet build src\bp-fixes.slnx)" }

& $tools measure --filter $Filter
exit $LASTEXITCODE
