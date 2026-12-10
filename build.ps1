<#
.SYNOPSIS
  Builds VM Vault: tests, self-contained publish (win-x64), installer (Inno Setup) and portable ZIP.
.EXAMPLE
  .\build.ps1                 # full build
  .\build.ps1 -SkipTests      # skip unit tests
#>
param([switch]$SkipTests, [string]$Configuration = "Release")
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$version = ([xml](Get-Content "$root\Directory.Build.props")).Project.PropertyGroup.Version
$art = "$root\artifacts"
$pub = "$art\publish"

Write-Host "== VM Vault $version ==" -ForegroundColor Cyan
Remove-Item $art -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory $art | Out-Null

if (-not $SkipTests) {
    Write-Host "-- Tests"
    dotnet test "$root\VMVault.sln" -c $Configuration
    if ($LASTEXITCODE) { throw "Tests fallidos" }
}

Write-Host "-- Publish (self-contained win-x64)"
dotnet publish "$root\src\VMVault.App\VMVault.App.csproj" -c $Configuration -r win-x64 --self-contained true `
    -p:DebugType=none -p:SatelliteResourceLanguages=es -o $pub
if ($LASTEXITCODE) { throw "Publish fallido" }
Copy-Item "$root\LICENSE" "$pub\LICENSE.txt"   # MIT: el aviso viaja con el instalador y la portable

Write-Host "-- Portable ZIP"
$portable = "$art\portable\VMVault"
New-Item -ItemType Directory $portable -Force | Out-Null
Copy-Item "$pub\*" $portable -Recurse
New-Item "$portable\portable.flag" -ItemType File | Out-Null
Set-Content "$portable\LEEME-PORTABLE.txt" -Encoding utf8 -Value @"
VM Vault $version - versión portable
La bóveda y la configuración se guardan en la subcarpeta Data junto al ejecutable.
Para usar la ubicación estándar (%LOCALAPPDATA%\VMVault) elimina el archivo portable.flag.
"@
Compress-Archive "$portable" "$art\VMVault-$version-portable-win-x64.zip"
Remove-Item "$art\portable" -Recurse -Force

Write-Host "-- Installer (Inno Setup)"
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw "No se encuentra ISCC.exe (Inno Setup 6)" }
& $iscc /Q "/DAppVersion=$version" "/DPublishDir=$pub" "$root\installer\VMVault.iss"
if ($LASTEXITCODE) { throw "Inno Setup falló" }

Get-ChildItem $art -File | ForEach-Object {
    "{0}  {1:N1} MB  SHA256 {2}" -f $_.Name, ($_.Length / 1MB), (Get-FileHash $_.FullName -Algorithm SHA256).Hash
} | Tee-Object "$art\SHA256SUMS.txt"
