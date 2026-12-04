# Compila Earshot en Release y lo instala para tu usuario en %LOCALAPPDATA%\Programs\Earshot.
# Uso: powershell -NoProfile -ExecutionPolicy Bypass -File tools/install.ps1 [-Dotnet C:\ruta\dotnet.exe]
param(
    [string]$Dotnet = $(if (Get-Command dotnet -ErrorAction SilentlyContinue) { (Get-Command dotnet).Source } else { "$env:USERPROFILE\tools\dotnet\dotnet.exe" }),
    [string]$Target = "$env:LOCALAPPDATA\Programs\Earshot"
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

Get-Process Earshot -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$Target*" } | Stop-Process -Force
Start-Sleep -Milliseconds 500

& $Dotnet publish (Join-Path $root 'src\Earshot\Earshot.csproj') -c Release -o $Target -p:DebugType=none --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "La compilación falló." }
& $Dotnet publish (Join-Path $root 'src\Earshot.Cli\Earshot.Cli.csproj') -c Release -o $Target -p:DebugType=none --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "La compilación del CLI falló." }

Start-Process (Join-Path $Target 'Earshot.exe')
Write-Output "Earshot instalado en $Target y en marcha."
