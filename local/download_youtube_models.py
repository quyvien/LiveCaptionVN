"""Download the public YouTube models into the project-local model directory."""
from pathlib import Path

from huggingface_hub import snapshot_download

import os

models = Path(os.environ.get("LIVECAPTIONVN_DATA") or Path(__file__).resolve().parents[1]) / "models"
snapshot_download("Helsinki-NLP/opus-mt-en-vi", local_dir=models / "opus-mt-en-vi", token=False,
                  allow_patterns=["*.json", "*.spm", "pytorch_model.bin", "README.md"])
snapshot_download("pnnbao-ump/VieNeu-TTS-v3-Turbo", local_dir=models / "vieneu-v3-turbo", token=False,
                  allow_patterns=["onnx_update/*", "README.md"])
snapshot_download("OpenMOSS-Team/MOSS-Audio-Tokenizer-Nano-ONNX", cache_dir=models / "youtube-hf",
                  token=False, allow_patterns=["*.onnx", "*.data", "*.json", "README.md"])
