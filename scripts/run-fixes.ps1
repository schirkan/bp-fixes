# Startet Blue Prism ueber den eigenen Launcher mit dem combined-Plan.
#
# Ersetzt durch: BpTools.exe run
# Diese Datei bleibt als Kompatibilitaets-Wrapper erhalten.
param(
  [string]$BpDir = "C:\Program Files\Blue Prism Limited\Blue Prism Automate",
  [string]$PatchDir = (Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts\patchdir"),
  [switch]$PrepareOnly
)

$ErrorActionPreference = "Stop"
$tools = Join-Path $PatchDir "BpTools.exe"
if (-not (Test-Path $tools)) { throw "BpTools.exe fehlt: $tools (erst die Solution bauen: dotnet build src\bp-fixes.slnx)" }

$args = @("run", "--bp-dir", $BpDir, "--patch-dir", $PatchDir)
if ($PrepareOnly) { $args += "--prepare-only" }
& $tools @args
exit $LASTEXITCODE
