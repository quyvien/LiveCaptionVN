"""One-time public model download. No API token required; runtime is offline."""
import argparse
import json
import pathlib
import urllib.request
from huggingface_hub import snapshot_download

import os
root = pathlib.Path(os.environ.get("LIVECAPTIONVN_DATA") or pathlib.Path(__file__).resolve().parents[1])
models = root / "models"
parser = argparse.ArgumentParser()
parser.add_argument("--sample", action="store_true")
args = parser.parse_args()

def fetch(url, destination):
    destination.parent.mkdir(parents=True, exist_ok=True)
    if destination.is_file() and destination.stat().st_size > 0:
        return
    print(f"Downloading {destination.name}", flush=True)
    temporary = destination.with_name(destination.name + ".partial")
    urllib.request.urlretrieve(url, temporary)
    temporary.replace(destination)

fetch("https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-base.en.bin", models / "whisper" / "ggml-base.en.bin")
print("Downloading NLLB-200 distilled 600M (CC-BY-NC-4.0, personal/research use)", flush=True)
snapshot_download("facebook/nllb-200-distilled-600M", local_dir=str(models / "nllb-200-distilled-600M"),
                  allow_patterns=["config.json", "generation_config.json", "pytorch_model.bin", "sentencepiece.bpe.model", "special_tokens_map.json", "tokenizer.json", "tokenizer_config.json", "README.md"], token=False)
voice = "vi_VN-vais1000-medium"
base = "https://huggingface.co/rhasspy/piper-voices/resolve/main/vi/vi_VN/vais1000/medium/"
for name in [voice + ".onnx", voice + ".onnx.json", "MODEL_CARD"]:
    fetch(base + name, models / "piper" / name)
if args.sample:
    fetch("https://raw.githubusercontent.com/ggerganov/whisper.cpp/master/samples/jfk.wav", root / "artifacts" / "samples" / "jfk.wav")
print("Models ready. No key is required.", flush=True)
