# Vergleichsmessung Fix 01: optimierter Filterlauf gegen den Originalpfad.
#
# Beide Laeufe laufen auf demselben Rechner, mit demselben Blue-Prism-Aufbau und
# demselben Filtertext. Der einzige Unterschied ist die Umgebungsvariable
# BP_PATCH_BASELINE=1:
#
#   ohne Baseline : der optimierte Filterlauf (Fix 01)
#   mit Baseline  : der Originalpfad (ClearGroupCache + FilterByNode mit ExpandAll)
#
# Dieses Skript muss in der interaktiven Sitzung laufen (UIA braucht den Desktop).
# Aufruf:
#   .\scripts\measure-filter-comparison.ps1 -Filter 'system'
param(
  [string]$Filter = 'system'
)

$ErrorActionPreference = 'Stop'
# Anfuehrungszeichen aus dem Filtertext entfernen (der Wert kommt ueber die
# Kommandozeile und kann dort mit Quotes ankommen).
$Filter = $Filter.Trim().Trim("'").Trim('"')
$here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = Split-Path -Parent $here
$patchDir = Join-Path $root 'artifacts\patchdir'
$uiaScript = Join-Path $here 'run-uia-test.ps1'
$patchLog = Join-Path $patchDir 'bp-patch.log'

function Invoke-Messung($name, [switch]$Baseline) {
  Remove-Item $patchLog -ErrorAction SilentlyContinue
  $scriptArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $uiaScript, '-Filter', $Filter)
  if ($Baseline) { $scriptArgs += '-Baseline' }
  Write-Output ''
  Write-Output ('=== Lauf: ' + $name + ' ===')
  & powershell @scriptArgs | Out-Null
  $dest = Join-Path $patchDir ('measure-' + $name + '.log')
  if (Test-Path $patchLog) { Copy-Item $patchLog $dest -Force }
  Get-Content $patchLog -ErrorAction SilentlyContinue |
    Select-String -Pattern 'StudioFilterPerf\.' |
    ForEach-Object { $_.Line }
}

Invoke-Messung 'optimiert'
Invoke-Messung 'baseline' -Baseline

Write-Output ''
Write-Output '=== Auswertung (Filterlauf-Dauern) ==='
foreach ($name in @('optimiert', 'baseline')) {
  $file = Join-Path $patchDir ('measure-' + $name + '.log')
  if (-not (Test-Path $file)) { Write-Output ($name + ': keine Messdaten'); continue }
  $times = @(Get-Content $file |
    Select-String -Pattern 'Dauer=(\d+) ms' -AllMatches |
    ForEach-Object { [int]$_.Matches[0].Groups[1].Value })
  if ($times.Count -eq 0) { Write-Output ($name + ': keine Zeiten'); continue }
  $sorted = @($times | Sort-Object)
  $median = $sorted[[int][math]::Floor($sorted.Count / 2)]
  Write-Output ($name + ': Laeufe=' + $sorted.Count + ' min=' + $sorted[0] + ' median=' + $median + ' max=' + $sorted[-1] + ' ms')
}
