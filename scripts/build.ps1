param([string]$Configuration = "Release")

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root "src"
$out = Join-Path $root "artifacts\patchdir"

New-Item -ItemType Directory -Force -Path $out | Out-Null
foreach ($proj in "BpPatch.Runtime","BpPatch.Demo","BpPatch.Inspect","BpPatch.Test","BpPatch.UiaTest","BpLauncher") {
  $p = Join-Path $src "$proj\$proj.csproj"
  Write-Host "build $proj"
  dotnet build $p -c $Configuration -v minimal | Out-Host
  if ($LASTEXITCODE -ne 0) { throw "Build fehlgeschlagen: $proj" }
  $bin = Join-Path $src "$proj\bin\$Configuration"
  Copy-Item (Join-Path $bin "*.dll") $out -Force
  Copy-Item (Join-Path $bin "*.exe") $out -Force
}

Write-Host "Deployment-Ordner: $out"
Get-ChildItem $out | Select-Object Name,Length | Format-Table -AutoSize | Out-Host