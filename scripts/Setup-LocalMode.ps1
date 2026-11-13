[CmdletBinding()]
param([switch]$RuntimeOnly, [switch]$DownloadSample)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$captionRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$captionRuntime = Join-Path $captionRoot '.local-runtime'
New-Item -ItemType Directory -Force -Path $captionRuntime | Out-Null
$captionUv = Join-Path $captionRuntime 'uv\uv.exe'
if (-not (Test-Path -LiteralPath $captionUv)) {
    $captionZip = Join-Path $captionRuntime 'uv.zip'
    Invoke-WebRequest -UseBasicParsing 'https://github.com/astral-sh/uv/releases/download/0.13.8/uv-x86_64-pc-windows-msvc.zip' -OutFile $captionZip
    if ((Get-FileHash -LiteralPath $captionZip -Algorithm SHA256).Hash -ne '529E78A9CEC6CD7E3E014F7ECD8BDA0C113969D4ED0F2EFEEDB85C30943325B8') { throw 'uv download checksum mismatch.' }
    Expand-Archive -LiteralPath $captionZip -DestinationPath (Join-Path $captionRuntime 'uv') -Force
}
$env:UV_PYTHON_INSTALL_DIR = Join-Path $captionRuntime 'python'
$env:UV_CACHE_DIR = Join-Path $captionRuntime 'cache'
$env:PYTHONUTF8 = '1'
$env:HF_HUB_DISABLE_TELEMETRY = '1'
& $captionUv python install 3.11.18 --no-bin --no-registry
if ($LASTEXITCODE -ne 0) { throw 'Cannot install project-local Python.' }
$captionPython = Join-Path $captionRuntime 'venv\Scripts\python.exe'
if (-not (Test-Path -LiteralPath $captionPython)) {
    & $captionUv venv --python 3.11.18 (Join-Path $captionRuntime 'venv')
    if ($LASTEXITCODE -ne 0) { throw 'Cannot create local environment.' }
}
& $captionUv pip install --python $captionPython 'torch==2.6.0+cpu' --index-url https://download.pytorch.org/whl/cpu
if ($LASTEXITCODE -ne 0) { throw 'Cannot install CPU PyTorch.' }
& $captionUv pip install --python $captionPython -r (Join-Path $captionRoot 'local\requirements.txt')
if ($LASTEXITCODE -ne 0) { throw 'Cannot install local inference dependencies.' }
if (-not $RuntimeOnly) {
    Write-Output 'Downloading public models (~2.7 GB). NLLB: CC-BY-NC-4.0, personal/research use.'
    $captionModelArgs = @((Join-Path $captionRoot 'local\download_models.py'))
    if ($DownloadSample) { $captionModelArgs += '--sample' }
    & $captionPython @captionModelArgs
    if ($LASTEXITCODE -ne 0) { throw 'Model download failed. Run setup again to retry.' }
}
Write-Output 'Local setup complete. Select Long tieng tren may in LiveCaptionVN; no API key required.'
