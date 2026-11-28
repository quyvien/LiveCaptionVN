# Builds the self-contained app and packs the Velopack installer into artifacts\releases.
# Usage: scripts\Publish-Release.ps1 -Version 1.0.0 [-Upload]
# -Upload publishes to the public releases repo and needs $env:GITHUB_TOKEN; never run it unprompted.
param(
    [Parameter(Mandatory)][string]$Version,
    [switch]$Upload
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    dotnet tool restore
    if ($LASTEXITCODE) { throw 'dotnet tool restore failed' }
    dotnet publish LiveCaptionVN -c Release -r win-x64 --self-contained -p:Version=$Version -o artifacts\publish
    if ($LASTEXITCODE) { throw 'dotnet publish failed' }
    dotnet vpk pack -u LiveCaptionVN -v $Version -p artifacts\publish -e LiveCaptionVN.exe -i LiveCaptionVN\LiveCaptionVN.ico -o artifacts\releases
    if ($LASTEXITCODE) { throw 'vpk pack failed' }
    if ($Upload) {
        if (-not $env:GITHUB_TOKEN) { throw 'Set GITHUB_TOKEN before using -Upload' }
        dotnet vpk upload github --repoUrl https://github.com/quyvien/LiveCaptionVN-releases --publish --releaseName "LiveCaptionVN $Version" --tag "v$Version" --token $env:GITHUB_TOKEN -o artifacts\releases
        if ($LASTEXITCODE) { throw 'vpk upload failed' }
    }
} finally { Pop-Location }
