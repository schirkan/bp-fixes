param(
  [string]$BpDir = "C:\Program Files\Blue Prism Limited\Blue Prism Automate",
  [string]$PatchDir = (Join-Path (Split-Path -Parent $PSScriptRoot) "artifacts\patchdir")
)

$ErrorActionPreference = "Stop"
Copy-Item (Join-Path (Split-Path -Parent $PSScriptRoot) "patches\demo-trace\patch.json") $PatchDir -Force
$plan = Join-Path $PatchDir "patch.json"

Write-Host "=== Demo: Blue Prism-Prozess ueber Patch-Launcher starten (Shadow-Anwendungsbasis) ==="
$p = Start-Process -FilePath (Join-Path $PatchDir "BpLauncher.exe") -ArgumentList @(
  "--bp-dir", "`"$BpDir`"", "--patch-dir", "`"$PatchDir`"", "--plan", "`"$plan`"",
  "--entry", "BpPatch.Demo.exe", "--", "`"$BpDir`"", "`"$PatchDir`"", "`"$plan`""
) -PassThru -Wait

Write-Host "Launcher ExitCode: $($p.ExitCode)"
Write-Host ""
Write-Host "=== Ergebnis (letzte DEMO-Zeile aus bp-patch.log) ==="
Select-String -Path (Join-Path $PatchDir "bp-patch.log") -Pattern "DEMO \|" | Select-Object -Last 1 | ForEach-Object { $_.Line }
Write-Host ""
Write-Host "Erwartet: IsUnicode=False (gepatcht) und Location ...\shadow\Internationalisation.dll"