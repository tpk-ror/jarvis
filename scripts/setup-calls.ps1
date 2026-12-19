<#
Sets up the voice converter: RVC at a pinned commit, its own Python 3.12
environment, and the model files needed to convert and train voices.
Safe to run again; finished steps are skipped.
#>
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$RvcCommit = '81eed5e8f68b6bed1789f682fe78cdd324495afc'
$ModelRevision = 'e6d0c1a17da07c33557852f9dfa2bd44cc75737d'
$ModelRepo = 'lj1995/VoiceConversionWebUI'

$voice = Join-Path (Split-Path $PSScriptRoot) 'voice'
$rvc = Join-Path $voice 'rvc'
$venv = Join-Path $voice '.venv'
$python = Join-Path $venv 'Scripts\python.exe'

if (-not (Get-Command uv -ErrorAction Ignore)) { throw 'uv is required: https://docs.astral.sh/uv/' }

Write-Host '1/4 RVC source'
if (-not (Test-Path "$rvc\.git")) { git init --quiet $rvc }
$isFetched = $false
try { git -C $rvc cat-file -e "$RvcCommit^{commit}" 2>$null; $isFetched = $true } catch { }
for ($try = 1; -not $isFetched; $try++) {
    try {
        git -C $rvc fetch --quiet --depth 1 https://github.com/RVC-Project/Retrieval-based-Voice-Conversion-WebUI.git $RvcCommit
        $isFetched = $true
    }
    catch {
        if ($try -ge 6) { throw }
        Write-Host "  GitHub did not answer (try $try of 6); trying again"
        Start-Sleep -Seconds ($try * 3)
    }
}
git -C $rvc checkout --quiet --detach $RvcCommit

# The models come from a different server than the packages, so fetch both at once.
Write-Host '2/4 Models (in the background)'
$models = Start-ThreadJob -ArgumentList $rvc, $ModelRepo, $ModelRevision {
    param($rvc, $repo, $revision)
    $ErrorActionPreference = 'Stop'
    $PSNativeCommandUseErrorActionPreference = $true
    function Get-Model([string]$Target, [string[]]$Files) {
        uv tool run --quiet --from huggingface_hub hf download $repo @Files --revision $revision --local-dir $Target 2>&1 | Out-String | Write-Verbose
    }
    Get-Model "$rvc\assets" 'hubert_base/config.json', 'hubert_base/preprocessor_config.json', 'hubert_base/pytorch_model.bin',
        'pretrained_v2/f0G40k.pth', 'pretrained_v2/f0D40k.pth'
    Get-Model "$rvc\assets\rmvpe" 'rmvpe.pt'
    Get-Model "$rvc\.model-downloads" 'mute.zip'
    Expand-Archive "$rvc\.model-downloads\mute.zip" "$rvc\logs" -Force
}

Write-Host '3/4 Python packages'
if (-not (Test-Path $python)) { uv venv --quiet --python 3.12 $venv }
uv pip install --quiet --python $python 'torch==2.7.1+cu128' 'torchaudio==2.7.1+cu128' --index https://download.pytorch.org/whl/cu128
# RVC's list names a mirror; use the official package index instead.
$requirements = Join-Path $rvc '.requirements.official.txt'
Get-Content "$rvc\requirments_cu128_py312.txt" | Where-Object { $_ -notmatch '^\s*--(extra-)?index-url' } | Set-Content $requirements
uv pip install --quiet --python $python -r $requirements

Write-Host '4/4 Waiting for models, then checking'
$models | Receive-Job -Wait -AutoRemoveJob
& $python -c "import torch, sounddevice, faiss, transformers; assert torch.cuda.is_available(), 'PyTorch cannot use the GPU'; print('PyTorch', torch.__version__, 'on', torch.cuda.get_device_name(0))"
foreach ($file in 'hubert_base\pytorch_model.bin', 'rmvpe\rmvpe.pt', 'pretrained_v2\f0G40k.pth', 'pretrained_v2\f0D40k.pth') {
    if (-not (Test-Path "$rvc\assets\$file")) { throw "Missing model file: $file" }
}
if (-not (Test-Path "$rvc\logs\mute")) { throw 'Missing training silence samples' }
Write-Host 'Voice setup is complete.'
