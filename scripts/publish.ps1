<# Builds Jarvis as a standalone program in dist\, which needs no .NET install to run. #>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
if (Get-Process Jarvis.App -ErrorAction Ignore) { throw 'Quit Jarvis from the tray first.' }
& $dotnet publish (Join-Path $root 'src\Jarvis.App') -c Release -r win-x64 --self-contained -o (Join-Path $root 'dist') --verbosity quiet --nologo
if ($LASTEXITCODE) { throw 'The build failed.' }
Write-Host "Built $(Join-Path $root 'dist\Jarvis.App.exe')"
