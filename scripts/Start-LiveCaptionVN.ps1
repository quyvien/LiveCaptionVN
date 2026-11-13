[CmdletBinding()]
param(
    [string]$Region,
    [switch]$CheckConfiguration
)

$ErrorActionPreference = 'Stop'
$captionProject = Join-Path $PSScriptRoot '..\LiveCaptionVN\LiveCaptionVN.csproj'

if ($CheckConfiguration) {
    # Report presence only. Never write the key or a credential object to the pipeline.
    foreach ($captionName in @('SPEECH_KEY', 'SPEECH_REGION')) {
        foreach ($captionScope in @('Process', 'User', 'Machine')) {
            $captionValue = [Environment]::GetEnvironmentVariable($captionName, $captionScope)
            $captionPresence = if ([string]::IsNullOrWhiteSpace($captionValue)) { 'missing/blank' } else { 'configured' }
            Write-Output "$captionName [$captionScope]: $captionPresence"
        }
    }
    return
}

if ([string]::IsNullOrWhiteSpace($env:SPEECH_KEY)) {
    $captionSecureKey = Read-Host 'Azure Speech key (hidden)' -AsSecureString
    try { $env:SPEECH_KEY = [System.Net.NetworkCredential]::new('', $captionSecureKey).Password.Trim() }
    finally { $captionSecureKey.Dispose() }
}
if (-not [string]::IsNullOrWhiteSpace($Region)) { $env:SPEECH_REGION = $Region.Trim() }
if ([string]::IsNullOrWhiteSpace($env:SPEECH_REGION)) {
    $env:SPEECH_REGION = (Read-Host 'Azure Speech region (example: southeastasia)').Trim()
}
if ([string]::IsNullOrWhiteSpace($env:SPEECH_KEY) -or [string]::IsNullOrWhiteSpace($env:SPEECH_REGION)) {
    throw 'SPEECH_KEY or SPEECH_REGION is still missing. App was not launched.'
}

Write-Output 'Azure variables present in this PowerShell process; credentials have not been validated by Azure.'
# Child app inherits this exact process environment. No registry/User/Machine writes.
& dotnet run --project $captionProject --configuration Release -- --azure
if ($LASTEXITCODE -ne 0) { throw "LiveCaptionVN exited with code $LASTEXITCODE." }
