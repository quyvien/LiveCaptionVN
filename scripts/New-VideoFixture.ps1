param([string]$Ffmpeg = '')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$fixtureDir = Join-Path $projectRoot 'artifacts\video-fixture'
New-Item -ItemType Directory -Path $fixtureDir -Force | Out-Null
if (-not $Ffmpeg) {
    $candidate = Get-ChildItem -LiteralPath (Join-Path $projectRoot 'artifacts\media-fixture-tools\imageio_ffmpeg\binaries') -Filter 'ffmpeg*.exe' -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($candidate) { $Ffmpeg = $candidate.FullName }
    else { throw 'Pass -Ffmpeg with a local ffmpeg.exe path. This script does not install software.' }
}
Add-Type -AssemblyName System.Speech
$synth = [System.Speech.Synthesis.SpeechSynthesizer]::new()
try {
    $voice = $synth.GetInstalledVoices() | Where-Object { $_.VoiceInfo.Culture.Name -like 'en-*' } | Select-Object -First 1
    if (-not $voice) { throw 'An English Windows desktop voice is required.' }
    $synth.SelectVoice($voice.VoiceInfo.Name)
    $format = [System.Speech.AudioFormat.SpeechAudioFormatInfo]::new(16000, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
    $srt = Get-Content -LiteralPath (Join-Path $projectRoot 'samples\ten-cues.en.srt') -Raw -Encoding UTF8
    $blocks = [regex]::Matches($srt, '\d+\r?\n[^\r\n]+ --> [^\r\n]+\r?\n([^\r\n]+)')
    for ($i = 0; $i -lt $blocks.Count; $i++) {
        $synth.SetOutputToWaveFile((Join-Path $fixtureDir "english-$i.wav"), $format)
        $synth.Speak($blocks[$i].Groups[1].Value)
        $synth.SetOutputToNull()
    }
    Write-Output "Generated English speech with $($voice.VoiceInfo.Name). Synthetic fixture, not YouTube evidence."
}
finally { $synth.Dispose() }
& (Join-Path $projectRoot '.local-runtime\venv\Scripts\python.exe') (Join-Path $PSScriptRoot 'create_video_fixture.py') $projectRoot $Ffmpeg
if ($LASTEXITCODE -ne 0) { throw 'Fixture generation failed.' }
