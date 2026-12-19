<#
Checks a whole spoken exchange with a stand-in for Claude Code: dictation, thinking,
waiting, the reply read aloud, and interrupting it, then a voice call. Jarvis speaks at no
volume here. Hang up any real call first, or the rings stay up for that one. The
microphone is opened for a few seconds, as dictation would, and what it hears is thrown
away. Run publish.ps1 and setup-voice.ps1 first.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }
if (Get-Process Jarvis.App -ErrorAction Ignore) { throw 'Quit Jarvis from the tray first.' }

$tool = Join-Path ([IO.Path]::GetTempPath()) 'jarvis-voice-check'
& $dotnet publish (Join-Path $root 'tools\VoiceCheck') -c Release -r win-x64 --self-contained -o $tool --verbosity quiet --nologo
if ($LASTEXITCODE) { throw 'The check did not build.' }

# One left by a Jarvis that was stopped by force would send the check to the wrong address.
Remove-Item (Join-Path $env:APPDATA 'Jarvis\link.json') -ErrorAction Ignore
$result = 1
$timing = New-TemporaryFile
$quitter = Start-Process (Join-Path $root 'dist\Jarvis.App.exe') "--measure `"$timing`" 3" -PassThru
$isQuit = $quitter.WaitForExit(15000)
if ($isQuit) { 'ok    Jarvis quits cleanly while the voice is loading' }
else { $quitter.Kill(); [void]$quitter.WaitForExit(5000); 'FAIL  Jarvis hangs when it quits' }
Remove-Item $timing

$jarvis = Start-Process (Join-Path $root 'dist\Jarvis.App.exe') '--silent' -PassThru
try {
    & (Join-Path $tool 'claude.exe')
    $result = $LASTEXITCODE
    if (-not $isQuit) { $result++ }
}
finally {
    Stop-Process -Id $jarvis.Id -ErrorAction Ignore
    [void]$jarvis.WaitForExit(5000)
    # Even when Jarvis is ended by force, the engine must not stay behind on the GPU.
    $clock = [Diagnostics.Stopwatch]::StartNew()
    do {
        $engines = @(Get-CimInstance Win32_Process -Filter "Name='python.exe'" | Where-Object CommandLine -match 'voice\\speech\.py')
        if ($engines) { Start-Sleep -Milliseconds 200 }
    } while ($engines -and $clock.Elapsed.TotalSeconds -lt 10)
    if ($engines) { $result = 1; 'FAIL  the voice engine is still running after Jarvis closed' }
    else { 'ok    the voice engine ended with Jarvis' }
    Remove-Item -Recurse -Force $tool -ErrorAction Ignore
}
exit $result
