# Startet Blue Prism ueber den Launcher und fuehrt danach den
# UI-Automation-Test aus: Studio-Tab, Filter setzen, Tab wechseln, zurueck, pruefen.
#
# Ersetzt durch: BpTools.exe uia-test
# Diese Datei bleibt als Kompatibilitaets-Wrapper erhalten.
#
# WICHTIG: Das Skript muss in der interaktiven Sitzung laufen (Session des
# angemeldeten Benutzers). Der OpenClaw-Gateway laeuft in Session 0 und sieht
# den Desktop des Benutzers nicht - UIA und Screenshots brauchen aber genau diesen.
param(
  [string]$Filter = 'system',
  [string]$LogPath = '',
  [int]$TimeoutSec = 600,
  # Vergleichsmessung: BP_PATCH_BASELINE=1 laesst den Filter ueber den Originalpfad
  # laufen (ClearGroupCache + FilterByNode mit ExpandAll) - damit gibt es auf demselben
  # Baum mit demselben Filtertext einen echten Vorher/Nachher-Vergleich.
  [switch]$Baseline,
  # Nur der Editor-Test (Fix 04/05): kein Filter- und Control-Room-Test.
  [switch]$EditorOnly
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$patchDir = Join-Path $root 'artifacts\patchdir'
$tools = Join-Path $patchDir "BpTools.exe"
if (-not (Test-Path $tools)) { throw "BpTools.exe fehlt: $tools (erst die Solution bauen: dotnet build src\bp-fixes.slnx)" }

$args = @("uia-test", "--filter", $Filter, "--timeout", $TimeoutSec)
if ($LogPath) { $args += @("--log", $LogPath) }
if ($Baseline) { $args += "--baseline" }
if ($EditorOnly) { $args += "--editor-only" }
& $tools @args
exit $LASTEXITCODE
