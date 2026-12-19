<#
Sets up the voice that reads replies aloud in the terminal: Qwen3-TTS (Apache 2.0),
run by faster-qwen3-tts (MIT), in its own Python 3.12 environment. Needs an NVIDIA GPU.
Safe to run again; finished steps are skipped.
#>
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$voice = Join-Path (Split-Path $PSScriptRoot) 'voice'
$venv = Join-Path $voice '.speech'
$python = Join-Path $venv 'Scripts\python.exe'
$model = Join-Path $voice 'models\qwen3-tts-0.6b'

if (-not (Get-Command uv -ErrorAction Ignore)) { throw 'uv is required: https://docs.astral.sh/uv/' }

Write-Host '1/3 Python packages'
if (-not (Test-Path $python)) { uv venv --quiet --python 3.12 $venv }
# RTX 50 cards need the CUDA 12.8 build. Transformers is held at the version the authors
# tested, because later ones fail to load the model. Gradio is only for their demo page.
$overrides = New-TemporaryFile
Set-Content $overrides @('torch==2.7.1+cu128', 'torchaudio==2.7.1+cu128', "gradio ; python_version < '3'")
uv pip install --quiet --python $python 'faster-qwen3-tts==0.5.4' 'transformers==5.15.1' --override $overrides --index https://download.pytorch.org/whl/cu128 --index-strategy unsafe-best-match
Remove-Item $overrides

Write-Host '2/3 Voice model (2.5 GB)'
# Merge the tool's notices into normal output, so only its exit code can fail the script.
uv tool run --quiet --from huggingface_hub hf download Qwen/Qwen3-TTS-12Hz-0.6B-Base --revision 5d83992436eae1d760afd27aff78a71d676296fc --local-dir $model 2>&1 | Out-String | Write-Verbose

Write-Host '3/3 Checking'
& $python -c "import torch, faster_qwen3_tts; assert torch.cuda.is_available(), 'PyTorch cannot use the GPU'; print('Voice is ready on', torch.cuda.get_device_name(0))"
