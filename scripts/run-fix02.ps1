# Startet Blue Prism mit dem combined-Plan, aber nur Fix 02 aktiv.
#
# Es gibt nur einen Patch-Plan (combined). Welche Fixes greifen, entscheidet die
# zentrale Config ueber die Feature-Flags - sie wirken schon beim Patchen: eine Regel
# mit ausgeschaltetem Flag wird nicht angewendet.
#
# Dieses Skript ist eine Testhilfe: es legt eine eigene Config an, in der nur
# fix02StudioFilterMemory aktiv ist, und uebergibt sie per Umgebungsvariable
# BP_PATCH_CONFIG (die hat Vorrang vor der Config neben dem Launcher).
param(
  [string]$BpDir = "C:\Program Files\Blue Prism Limited\Blue Prism Automate",
  [string]$PatchDir = (Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts\patchdir"),
  [switch]$PrepareOnly
)

$ErrorActionPreference = "Stop"
$tools = Join-Path $PatchDir "BpTools.exe"
if (-not (Test-Path $tools)) { throw "BpTools.exe fehlt: $tools (erst scripts\build.ps1 ausfuehren)" }

# Temporaere Config: nur Fix 02 aktiv. Nicht angegebene Flags waeren aktiv -
# deshalb werden alle acht explizit gesetzt.
$tempDir = Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) "temp"
if (-not (Test-Path $tempDir)) { New-Item -ItemType Directory -Force -Path $tempDir | Out-Null }
$cfg = Join-Path $tempDir "bp-patch-fix02.json"
$features = [ordered]@{
    fix01StudioFilterPerformance = $false
    fix02StudioFilterMemory       = $true
    fix03ControlRoomRenderPerformance = $false
    fix04EditorToolbarLayout      = $false
    fix05NoStudioRefreshOnEditorClose = $false
    fix06ResetZoomOnLoad          = $false
    fix07GlobalZoom               = $false
    fix08ShiftWheelTabSwitch      = $false
}
$doc = [ordered]@{ _comment = "Nur Fix 02 aktiv - erzeugt von scripts/run-fix02.ps1"; features = $features }
$doc | ConvertTo-Json -Depth 5 | Set-Content -Path $cfg -Encoding UTF8
$env:BP_PATCH_CONFIG = $cfg

$args = @("run", "--bp-dir", $BpDir, "--patch-dir", $PatchDir)
if ($PrepareOnly) { $args += "--prepare-only" }
& $tools @args
exit $LASTEXITCODE
