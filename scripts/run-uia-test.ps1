# Startet Blue Prism ueber den Launcher (mit den Patches) und fuehrt danach den
# UI-Automation-Test aus: Studio-Tab, Filter setzen, Tab wechseln, zurueck, pruefen.
#
# WICHTIG: Dieses Skript muss in der interaktiven Sitzung laufen (Session des
# angemeldeten Benutzers). Der OpenClaw-Gateway laeuft in Session 0 und sieht den
# Desktop des Benutzers nicht - UIA und Screenshots brauchen aber genau diesen.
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

$ErrorActionPreference = 'Stop'
# Anfuehrungszeichen aus dem Filtertext entfernen (kommt er ueber die Kommandozeile).
$Filter = $Filter.Trim().Trim("'").Trim('"')
# Vergleichsmodus an den Blue-Prism-Prozess durchreichen (Vererbung der Prozessumgebung).
if ($Baseline) { $env:BP_PATCH_BASELINE = '1' } else { Remove-Item Env:\BP_PATCH_BASELINE -ErrorAction SilentlyContinue }
# PSScriptRoot ist nicht in allen Aufrufkontexten gesetzt (z. B. Scheduled Task)
$here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = Split-Path -Parent $here
$patchDir = Join-Path $root 'artifacts\patchdir'
if (-not $LogPath) { $LogPath = Join-Path $patchDir 'uia-test.log' }
Remove-Item $LogPath -ErrorAction SilentlyContinue

function Log($m) {
  $line = (Get-Date -Format 'HH:mm:ss.fff') + ' | ' + $m
  Write-Output $line
  Add-Content -Path $LogPath -Value $line -Encoding UTF8
}

Log 'UIA-Test startet'

# 1) Patchplan in den Deployment-Ordner legen
$plan = Join-Path $root 'patches\combined\patch.json'
Copy-Item $plan (Join-Path $patchDir 'patch.json') -Force
Log ('Patchplan: ' + $plan)

# 2) Blue Prism ueber den Launcher starten (eigene AppDomain, gepatchte Assemblies)
$bpDir = 'C:\Program Files\Blue Prism Limited\Blue Prism Automate'
$launcher = Join-Path $patchDir 'BpLauncher.exe'
$launcherOut = Join-Path $patchDir 'uia-launcher-out.txt'
$launcherErr = Join-Path $patchDir 'uia-launcher-err.txt'
# Argumentliste als einzelner String: Pfade enthalten Leerzeichen und muessen
# einzeln quotiert werden (ein Array wuerde sie unquotiert uebergeben).
$launcherArgs = '--bp-dir "' + $bpDir + '" --patch-dir "' + $patchDir + '" --plan "' + (Join-Path $patchDir 'patch.json') + '"'
$proc = Start-Process -FilePath $launcher -ArgumentList $launcherArgs -PassThru -RedirectStandardOutput $launcherOut -RedirectStandardError $launcherErr
Log ('Launcher gestartet, PID ' + $proc.Id)

# 3) Auf das Blue-Prism-Fenster warten
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$deadline = (Get-Date).AddSeconds($TimeoutSec)
$window = $null
while ((Get-Date) -lt $deadline) {
  if ($proc.HasExited) { Log ('Launcher beendet, ExitCode ' + $proc.ExitCode); break }
  $roots = [System.Windows.Automation.AutomationElement]::RootElement.FindAll(
    [System.Windows.Automation.TreeScope]::Children,
    [System.Windows.Automation.Condition]::TrueCondition)
  foreach ($r in $roots) {
    try {
      if ($r.Current.ProcessId -eq $proc.Id -and $r.Current.Name) { $window = $r; break }
    } catch { }
  }
  if ($window) { break }
  Start-Sleep -Milliseconds 800
}
if (-not $window) {
  Log 'FEHLER: kein Blue-Prism-Fenster gefunden'
  Log ('Launcher-Ausgabe: ' + ((Get-Content $launcherOut -ErrorAction SilentlyContinue) -join ' | '))
  Log ('Launcher-Fehler: ' + ((Get-Content $launcherErr -ErrorAction SilentlyContinue) -join ' | '))
  exit 3
}
Log ('Fenster gefunden: ' + $window.Current.Name)

# 4) UI-Automation-Test
$uia = Join-Path $patchDir 'BpPatch.UiaTest.exe'
$cred = Join-Path $root 'context\credentials.md'
$uiaLog = Join-Path $patchDir 'uia-test-detail.log'
$testArgs = @('--scenario', '--filter', $Filter, '--log', $uiaLog)
if ($EditorOnly) { $testArgs = @('--editor-only', '--log', $uiaLog) }
if (Test-Path $cred) { $testArgs += @('--credentials', $cred) }
Log ('UIA-Test: ' + ($testArgs -join ' '))
$out = & $uia @testArgs 2>&1
$out | ForEach-Object { Log $_ }
Log ('UIA-Test ExitCode: ' + $LASTEXITCODE)
if ($Baseline) { Log 'Vergleichslauf aktiv (BP_PATCH_BASELINE=1) - der Filter lief ueber den Originalpfad.' }

# 5) Blue Prism wieder beenden (die Datei BpPatch.Runtime.dll bleibt sonst gesperrt)
if (-not $proc.HasExited) {
  Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
  Log 'Blue Prism beendet'
}

# 6) Patch-Log auswerten (Beweis, dass die Hooks gelaufen sind)
$patchLog = Join-Path $patchDir 'bp-patch.log'
if (Test-Path $patchLog) {
  Log '--- relevante Zeilen aus bp-patch.log ---'
  Get-Content $patchLog | Select-String -Pattern 'StudioFilter|StudioFilterPerf|ControlRoomPerf|MainWindowTitle|Resolver|PRUEFUNG' |
    Select-Object -Last 40 | ForEach-Object { Log $_.Line }
}

exit $LASTEXITCODE
