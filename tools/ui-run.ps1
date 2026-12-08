# Rebuilds the app into .run\ (portable mode, test data only) and starts it.
param([switch]$Clean)
$root = Split-Path $PSScriptRoot -Parent
Get-Process VMVault -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
dotnet build "$root\src\VMVault.App" -v q 2>&1 | Select-String " error |Errores"
$run = "$root\.run"
if ($Clean) { Remove-Item $run -Recurse -Force -ErrorAction SilentlyContinue }
New-Item -ItemType Directory "$run\shots" -Force | Out-Null
Copy-Item "$root\src\VMVault.App\bin\Debug\net10.0-windows\*" $run -Recurse -Force
New-Item "$run\portable.flag" -ItemType File -Force | Out-Null
# Freshly copied exes can be briefly locked by the antivirus scan ("Acceso denegado"): retry.
foreach ($i in 1..10) { try { Start-Process "$run\VMVault.exe" -ErrorAction Stop; break } catch { Start-Sleep 2 } }
Start-Sleep 5
