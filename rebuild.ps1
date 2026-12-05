# rebuild.ps1 — build ToddlerLock and compile the Inno Setup installer
# Run from the repo root: .\rebuild.ps1

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

Write-Host "Building ToddlerLock..." -ForegroundColor Cyan
dotnet publish "$root\ToddlerLock.csproj" --configuration Release
if ($LASTEXITCODE -ne 0) { Write-Error "dotnet publish failed"; exit 1 }

Write-Host "Compiling installer..." -ForegroundColor Cyan
$iscc = "C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
if (-not (Test-Path $iscc)) { Write-Error "Inno Setup not found at $iscc"; exit 1 }

& $iscc "$root\installer.iss"
if ($LASTEXITCODE -ne 0) { Write-Error "Inno Setup compilation failed"; exit 1 }

Write-Host ""
Write-Host "Done. Installer is in $root\installer-output\" -ForegroundColor Green
