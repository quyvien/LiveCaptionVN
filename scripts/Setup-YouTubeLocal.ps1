$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$runtime = Join-Path $root '.local-runtime'
$uv = Join-Path $runtime 'uv/uv.exe'
$basePython = Join-Path $runtime 'venv/Scripts/python.exe'
if (!(Test-Path -LiteralPath $uv) -or !(Test-Path -LiteralPath $basePython)) {
    & (Join-Path $PSScriptRoot 'Setup-LocalMode.ps1') -RuntimeOnly
}
$env:UV_CACHE_DIR = Join-Path $runtime 'cache'
$env:PYTHONUTF8 = '1'
$env:HF_HUB_DISABLE_TELEMETRY = '1'
$env:HF_HUB_DISABLE_XET = '1'
$env:HF_HUB_DOWNLOAD_TIMEOUT = '120'
$python = Join-Path $runtime 'youtube/Scripts/python.exe'
if (!(Test-Path -LiteralPath $python)) {
    & $uv venv --python $basePython (Join-Path $runtime 'youtube')
    if ($LASTEXITCODE -ne 0) { throw 'Cannot create the YouTube runtime.' }
}
& $uv pip install --python $python 'torch==2.6.0+cpu' --index-url https://download.pytorch.org/whl/cpu
if ($LASTEXITCODE -ne 0) { throw 'Cannot install CPU PyTorch.' }
& $uv pip install --python $python -r (Join-Path $root 'local/youtube_requirements.txt')
if ($LASTEXITCODE -ne 0) { throw 'Cannot install YouTube inference dependencies.' }
& $python (Join-Path $root 'local/download_youtube_models.py')
if ($LASTEXITCODE -ne 0) { throw 'YouTube model download failed. Run setup again to resume.' }
