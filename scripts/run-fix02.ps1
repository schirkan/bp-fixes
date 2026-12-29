# Startet Blue Prism nur mit Fix 02 (Filterwert im Arbeitsspeicher).
#
# Ersetzt durch: BpTools.exe run --plan fix-02
# Diese Datei bleibt als Kompatibilitaets-Wrapper erhalten.
param(
  [string]$BpDir = "C:\Program Files\Blue Prism Limited\Blue Prism Automate",
  [string]$PatchDir = (Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts\patchdir"),
  [switch]$PrepareOnly
)

$ErrorActionPreference = "Stop"
$tools = Join-Path $PatchDir "BpTools.exe"
if (-not (Test-Path $tools)) { throw "BpTools.exe fehlt: $tools (erst scripts\build.ps1 ausfuehren)" }

$args = @("run", "--bp-dir", $BpDir, "--patch-dir", $PatchDir, "--plan", "fix-02")
if ($PrepareOnly) { $args += "--prepare-only" }
& $tools @args
exit $LASTEXITCODE
