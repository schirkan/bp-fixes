# Fuehrt ein Skript in der interaktiven Windows-Sitzung aus.
#
# Der OpenClaw-Gateway laeuft in Session 0 und kann den Desktop des angemeldeten
# Benutzers weder sehen noch bedienen. Ein geplanter Task mit LogonType=Interactive
# laeuft dagegen in der Sitzung des Benutzers - dort funktionieren UI Automation
# und Screenshots.
param(
  [Parameter(Mandatory = $true)][string]$Script,
  [string]$ScriptArgs = '',
  [string]$LogPath = '',
  [string]$TaskName = 'openclaw-bp-uia',
  [int]$TimeoutSec = 900
)
$ErrorActionPreference = 'Stop'

if (-not [System.IO.Path]::IsPathRooted($Script)) { $Script = Join-Path (Get-Location) $Script }
if (-not $LogPath) { $LogPath = Join-Path $env:TEMP 'bp-uia-bridge.log' }
$LogPath = [System.IO.Path]::GetFullPath($LogPath)
Remove-Item $LogPath -ErrorAction SilentlyContinue

if (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue) { Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false }

# Eine EXE wird direkt gestartet, ein PowerShell-Skript ueber powershell.exe.
# So kann BpTools.exe (uia-test) in der interaktiven Sitzung laufen, ohne dass
# ein ExecutionPolicy-Bypass noetig ist.
$isExe = $Script.ToLowerInvariant().EndsWith('.exe')
if ($isExe) {
  $action = New-ScheduledTaskAction -Execute $Script -Argument $ScriptArgs
} else {
  $argument = '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + $Script + '"'
  if ($ScriptArgs) { $argument += ' ' + $ScriptArgs }
  $action = New-ScheduledTaskAction -Execute 'powershell.exe' -Argument $argument
}
# RunLevel Limited: mit "Highest" blockiert UIPI die UIA-Fokus- und Tastatureingabe
# (Blue Prism laeuft als normaler Benutzerprozess, "Zugriff verweigert").
$principal = New-ScheduledTaskPrincipal -UserId 'OPENCLAWPC\Admin' -LogonType Interactive -RunLevel Limited
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 20)
Register-ScheduledTask -TaskName $TaskName -Action $action -Principal $principal -Settings $settings -Force | Out-Null
Write-Output ('task registered: ' + $TaskName)
Start-ScheduledTask -TaskName $TaskName

$deadline = (Get-Date).AddSeconds($TimeoutSec)
while ((Get-Date) -lt $deadline) {
  $state = (Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue).State
  if ($state -eq 'Ready') { break }
  Start-Sleep -Seconds 2
}
Start-Sleep -Seconds 2
if (Test-Path $LogPath) { Write-Output '--- log ---'; Get-Content $LogPath | Out-String } else { Write-Output 'NO LOG FILE' }
$info = Get-ScheduledTaskInfo -TaskName $TaskName -ErrorAction SilentlyContinue
if ($info) { Write-Output ('last result: ' + $info.LastTaskResult) }
# Der Task kann schon entfernt sein (z. B. wenn er manuell gestoppt wurde) - das
# ist kein Fehler, deshalb wird der Fehler hier geschluckt.
Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue
Write-Output 'task removed'
