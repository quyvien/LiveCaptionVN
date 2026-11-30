# Packs the browser extension into a zip ready for Chrome Web Store / Edge Add-ons upload.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$source = Join-Path $root 'browser-extension'
$manifest = Get-Content -Raw -Encoding UTF8 (Join-Path $source 'manifest.json') | ConvertFrom-Json
$version = $manifest.version
if (-not $version) { throw 'manifest.json has no version.' }

$outDir = Join-Path $root 'artifacts\extension'
New-Item -ItemType Directory -Force $outDir | Out-Null
$zip = Join-Path $outDir "livecaptionvn-$version.zip"
if (Test-Path $zip) { Remove-Item -Force $zip }

$files = @(Get-Item (Join-Path $source 'manifest.json'))
$files += Get-ChildItem $source -Filter '*.html' -File
$files += Get-ChildItem $source -Filter '*.js' -File | Where-Object { $_.Extension -eq '.js' }
$icons = @(Get-ChildItem (Join-Path $source 'icons') -Filter 'icon-*.png' -File)

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($file in $files) {
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $archive, $file.FullName, $file.Name, [System.IO.Compression.CompressionLevel]::Optimal)
    }
    foreach ($icon in $icons) {
        [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $archive, $icon.FullName, "icons/$($icon.Name)", [System.IO.Compression.CompressionLevel]::Optimal)
    }
}
finally { $archive.Dispose() }
Write-Host "Created $zip"
