"""Generate a reproducible local MP4 + SRT, using only synthetic Windows speech.

Invoked by New-VideoFixture.ps1; ffmpeg is explicitly supplied, never downloaded here.
"""
import json
import pathlib
import re
import shutil
import subprocess
import sys
import wave

root = pathlib.Path(sys.argv[1]).resolve()
ffmpeg = pathlib.Path(sys.argv[2]).resolve(strict=True)
folder = root / "artifacts" / "video-fixture"
srt = root / "samples" / "ten-cues.en.srt"
blocks = re.findall(r"(\d+):(\d+):(\d+),(\d+) --> (\d+):(\d+):(\d+),(\d+)", srt.read_text(encoding="utf-8"))
audio = bytearray(70 * 16000 * 2)
timings = []
for index, stamps in enumerate(blocks):
    n = list(map(int, stamps))
    start = n[0] * 3600 + n[1] * 60 + n[2] + n[3] / 1000
    end = n[4] * 3600 + n[5] * 60 + n[6] + n[7] / 1000
    with wave.open(str(folder / f"english-{index}.wav"), "rb") as wav:
        assert wav.getframerate() == 16000 and wav.getnchannels() == 1 and wav.getsampwidth() == 2
        data = wav.readframes(wav.getnframes())
    assert len(data) / 32000 <= end - start, "English fixture exceeds its subtitle window"
    offset = round(start * 32000)
    audio[offset:offset + len(data)] = data
    timings.append(dict(id=index + 1, scheduledStart=start, wavEnd=start + len(data) / 32000))
with wave.open(str(folder / "english.wav"), "wb") as wav:
    wav.setnchannels(1)
    wav.setsampwidth(2)
    wav.setframerate(16000)
    wav.writeframes(audio)
subprocess.run([str(ffmpeg), "-hide_banner", "-loglevel", "error", "-y", "-f", "lavfi", "-i",
                "testsrc2=size=640x360:rate=15", "-i", str(folder / "english.wav"), "-c:v", "libx264",
                "-preset", "ultrafast", "-pix_fmt", "yuv420p", "-c:a", "aac", "-shortest", str(folder / "ten-cues.mp4")], check=True)
shutil.copyfile(srt, folder / "ten-cues.srt")
(folder / "source-timings.json").write_text(json.dumps(dict(synthetic=True, timings=timings), indent=2), encoding="utf-8")
print(folder / "ten-cues.mp4")
