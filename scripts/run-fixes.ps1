# Startet Blue Prism ueber den eigenen Launcher mit den gepatchten Assemblies.
#
# Ersetzt durch: BpTools.exe run --plan combined
# Diese Datei bleibt als Kompatibilitaets-Wrapper erhalten (Aufruf in alten
# Anleitungen und im UIA-Test-Harness).
param(
  [string]$BpDir = "C:\Program Files\Blue Prism Limited\Blue Prism Automate",
  [string]$PatchDir = (Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts\patchdir"),
  [switch]$PrepareOnly
)

$ErrorActionPreference = "Stop"
$tools = Join-Path $PatchDir "BpTools.exe"
if (-not (Test-Path $tools)) { throw "BpTools.exe fehlt: $tools (erst scripts\build.ps1 ausfuehren)" }

$args = @("run", "--bp-dir", $BpDir, "--patch-dir", $PatchDir, "--plan", "combined")
if ($PrepareOnly) { $args += "--prepare-only" }
& $tools @args
exit $LASTEXITCODE
