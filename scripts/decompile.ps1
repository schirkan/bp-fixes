param(
  [string[]]$Assemblies = @("BluePrism.Core"),
  [string]$BpDir = "C:\Program Files\Blue Prism Limited\Blue Prism Automate",
  [string]$OutDir = (Join-Path $PSScriptRoot "..\src\decompiled")
)

$ErrorActionPreference = "Stop"
$env:PATH = [System.Environment]::GetEnvironmentVariable("PATH","Machine") + ";" + [System.Environment]::GetEnvironmentVariable("PATH","User")
if (-not (Get-Command ilspycmd -ErrorAction SilentlyContinue)) { throw "ilspycmd fehlt: dotnet tool install -g ilspycmd" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
foreach ($a in $Assemblies) {
  $src = Join-Path $BpDir "$a.dll"
  if (-not (Test-Path $src)) { Write-Warning "nicht gefunden: $src"; continue }
  $dst = Join-Path $OutDir $a
  Write-Host "decompiliere $a -> $dst"
  ilspycmd -o $dst $src | Out-Null
}