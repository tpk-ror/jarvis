<#
Builds release\Jarvis-Setup.exe: one file that installs Jarvis on any 64-bit Windows 10 or 11 PC,
with nothing else needed. Only files that git tracks go into it.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }

$work = Join-Path ([IO.Path]::GetTempPath()) "jarvis-installer-$([guid]::NewGuid().ToString('N'))"
try {
    $files = git -C $root ls-files -- claude-code voice scripts/setup-voice.ps1 LICENSE README.md
    if ($LASTEXITCODE -or -not $files) { throw 'git did not list the files.' }
    foreach ($file in $files) {
        $to = Join-Path $work "files\$file"
        [void](New-Item -ItemType Directory -Force (Split-Path $to))
        Copy-Item (Join-Path $root $file) $to
    }
    Compress-Archive "$work\files\*" "$work\payload.zip"

    & $dotnet publish (Join-Path $root 'src\Jarvis.App') -c Release -r win-x64 --self-contained -p:Payload="$work\payload.zip" -o "$work\out" --verbosity quiet --nologo
    if ($LASTEXITCODE) { throw 'The build failed.' }
    foreach ($part in 'Jarvis.Core\bin\Release', 'Jarvis.Audio\bin\Release', 'Jarvis.App\obj\Installer') {
        foreach ($file in Get-ChildItem (Join-Path $root "src\$part") -Recurse -Filter 'Jarvis*.dll') {
            if ([Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($file)).Contains($root, 'OrdinalIgnoreCase')) { throw "$($file.Name) names the folder it was built in." }
        }
    }

    $release = Join-Path $root 'release'
    [void](New-Item -ItemType Directory -Force $release)
    $setup = Join-Path $release 'Jarvis-Setup.exe'
    Move-Item "$work\out\Jarvis.App.exe" $setup -Force
    "Built $setup ($([math]::Round((Get-Item $setup).Length / 1MB)) MB)"
    "SHA-256 $((Get-FileHash $setup).Hash)"
}
finally { Remove-Item $work -Recurse -Force -ErrorAction Ignore }
