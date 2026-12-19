<#
Sets up the voice that reads replies aloud in the terminal: Qwen3-TTS (Apache 2.0),
run by faster-qwen3-tts (MIT), in its own Python 3.12 environment. Needs an NVIDIA GPU.
Safe to run again; finished steps are skipped. Works in Windows PowerShell too.
#>
param([switch]$Wait) # Keeps the window open at the end, for when it was opened just for this.

$ErrorActionPreference = 'Stop'
$voice = Join-Path (Split-Path $PSScriptRoot) 'voice'
$venv = Join-Path $voice '.speech'
$python = Join-Path $venv 'Scripts\python.exe'
$model = Join-Path $voice 'models\qwen3-tts-0.6b'

function Assert-Success([string]$What) { if ($LASTEXITCODE) { throw "$What did not finish (code $LASTEXITCODE). Check your connection and free disk space, then run this again." } }

# The tool that fetches Python and its packages.
function Get-Uv {
    $places = "$env:USERPROFILE\.local\bin\uv.exe", "$env:LOCALAPPDATA\Microsoft\WinGet\Links\uv.exe"
    $found = Get-Command uv -ErrorAction SilentlyContinue
    if ($found) { return $found.Source }
    $places | Where-Object { Test-Path $_ } | Select-Object -First 1
}

$failed = $false
try {
    $uv = Get-Uv
    if (-not $uv) {
        if (-not (Get-Command winget -ErrorAction SilentlyContinue)) { throw 'This needs uv. Install it from https://docs.astral.sh/uv/ and run this again.' }
        Write-Host 'First: uv, the tool that fetches the rest'
        winget install --id astral-sh.uv --exact --source winget --accept-source-agreements --accept-package-agreements
        $uv = Get-Uv
        if (-not $uv) { throw 'uv was not installed. Install it from https://docs.astral.sh/uv/ and run this again.' }
    }

    Write-Host '1/3 Python packages'
    if (-not (Test-Path $python)) { & $uv venv --quiet --python 3.12 $venv; Assert-Success 'Python' }
    # RTX 50 cards need the CUDA 12.8 build. Transformers is held at the version the authors
    # tested, because later ones fail to load the model. Gradio is only for their demo page.
    $overrides = New-TemporaryFile
    Set-Content $overrides @('torch==2.7.1+cu128', 'torchaudio==2.7.1+cu128', "gradio ; python_version < '3'")
    & $uv pip install --python $python 'faster-qwen3-tts==0.5.4' 'transformers==5.15.1' --override $overrides --index https://download.pytorch.org/whl/cu128 --index-strategy unsafe-best-match
    Assert-Success 'Fetching the packages'
    Remove-Item $overrides

    Write-Host '2/3 Voice model (2.5 GB)'
    & $uv tool run --quiet --from huggingface_hub hf download Qwen/Qwen3-TTS-12Hz-0.6B-Base --revision 5d83992436eae1d760afd27aff78a71d676296fc --local-dir $model
    Assert-Success 'Fetching the model'

    Write-Host '3/3 Checking'
    & $python -c "import torch, faster_qwen3_tts; assert torch.cuda.is_available(), 'PyTorch cannot use the GPU'; print('Voice is ready on', torch.cuda.get_device_name(0))"
    Assert-Success 'The check'
    Write-Host 'Done. Jarvis reads the reply to your next dictated prompt aloud.'
}
catch {
    $failed = $true
    Write-Host "The voice is not ready: $_" -ForegroundColor Yellow
}
if ($Wait) { [void](Read-Host 'Press Enter to close this window') }
if ($failed) { exit 1 }
