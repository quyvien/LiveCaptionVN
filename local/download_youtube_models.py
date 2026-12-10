"""Download the public YouTube models into the data root.

Each repo is pinned to an immutable commit; the OPUS-MT pickle weights are also
checked against a SHA256 before they can be loaded.
"""
import hashlib
import os
from pathlib import Path
import sys

from huggingface_hub import hf_hub_download, snapshot_download

models = Path(os.environ.get("LIVECAPTIONVN_DATA") or Path(__file__).resolve().parents[1]) / "models"

OPUS_REVISION = "989c9fb9ec63987901022baf0182dcec3e149be6"
OPUS_WEIGHTS_SHA256 = "50eec80a5807001b9efdf06e76a2d3a7ed61d798af6bc96539ea7679f7d97a99"
VIENEU_REVISION = "61b85e3d937fbbacb387714180e8182823512523"
# Voice cloning ("Giọng người nói"): VieNeu looks for these beside onnx_update/.
SPEAKER_VOICE_SHA256 = {
    "speaker_encoder.onnx": "a6ac6a63997761ae2997373e2ee1c47040854b4b759ea41ec48e4e42df0f4d73",
    "denoiser.onnx": "b7621953291cfe05e695a9c0ff4255aa2f93239fc17c26627e18b7b6b8f72f0b",
}
MOSS_REVISION = "ceff0d0749bfb3fa2d61149794ec6feef0d1e1ae"


def verify(path, expected):
    digest = hashlib.sha256()
    with open(path, "rb") as file:
        for block in iter(lambda: file.read(1 << 20), b""):
            digest.update(block)
    if digest.hexdigest() != expected:
        path.unlink(missing_ok=True)
        raise SystemExit(f"Checksum mismatch for {path.name}; the file was removed. Run setup again.")


def download_speaker_voice():
    for name, sha in SPEAKER_VOICE_SHA256.items():
        path = Path(hf_hub_download("pnnbao-ump/VieNeu-TTS-v3-Turbo", name, revision=VIENEU_REVISION,
                                    local_dir=models / "vieneu-v3-turbo", token=False))
        verify(path, sha)


download_speaker_voice()
if "--speaker-voice-only" in sys.argv:
    sys.exit(0)

opus = models / "opus-mt-en-vi"
snapshot_download("Helsinki-NLP/opus-mt-en-vi", revision=OPUS_REVISION, local_dir=opus, token=False,
                  allow_patterns=["*.json", "*.spm", "pytorch_model.bin", "README.md"])
verify(opus / "pytorch_model.bin", OPUS_WEIGHTS_SHA256)
snapshot_download("pnnbao-ump/VieNeu-TTS-v3-Turbo", revision=VIENEU_REVISION, local_dir=models / "vieneu-v3-turbo",
                  token=False, allow_patterns=["onnx_update/*", "README.md"])
snapshot_download("OpenMOSS-Team/MOSS-Audio-Tokenizer-Nano-ONNX", revision=MOSS_REVISION, cache_dir=models / "youtube-hf",
                  token=False, allow_patterns=["*.onnx", "*.data", "*.json", "README.md"])
# VieNeu resolves the tokenizer offline through refs/main; point it at the pinned commit.
ref = models / "youtube-hf" / "models--OpenMOSS-Team--MOSS-Audio-Tokenizer-Nano-ONNX" / "refs" / "main"
ref.parent.mkdir(parents=True, exist_ok=True)
ref.write_text(MOSS_REVISION)
