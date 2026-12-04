"""One-time public model download. No API token required; runtime is offline.

Every source is pinned: Hugging Face repos to an immutable commit, single files and
pickle weights to a SHA256. A changed upstream file fails the download instead of
being loaded.
"""
import argparse
import hashlib
import os
import pathlib
import urllib.request

from huggingface_hub import snapshot_download

root = pathlib.Path(os.environ.get("LIVECAPTIONVN_DATA") or pathlib.Path(__file__).resolve().parents[1])
models = root / "models"
parser = argparse.ArgumentParser()
parser.add_argument("--sample", action="store_true")
parser.add_argument("--multilingual", action="store_true", help="also fetch Whisper small for speech other than English")
args = parser.parse_args()

NLLB_REVISION = "f8d333a098d19b4fd9a8b18f94170487ad3f821d"
NLLB_WEIGHTS_SHA256 = "c266c2cfd19758b6d09c1fc31ecdf1e485509035f6b51dfe84f1ada83eefcc42"
# Hugging Face commits holding the exact files below. Never download from a moving branch such as
# main: upstream retrains replace files in place, and the SHA-256 check then fails for every new user.
WHISPER_REVISION = "5359861c739e955e79d9a303bcbc70fb988958b1"
PIPER_REVISION = "42301ec547bc2939386cf0ae9f9050ca05b1d3af"  # before the 2026-11-20 vi_VN vais1000 retrain
WHISPER_SHA256 = "a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002"
WHISPER_SMALL_SHA256 = "1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b"
PIPER_SHA256 = {
    "vi_VN-vais1000-medium.onnx": "ec7c89e2c85f4d1edc24b6120c18aaf1bda614f06b511567eb9c7c0de15e2dab",
    "vi_VN-vais1000-medium.onnx.json": "fafb9da1354ed4b77c31af228ed41fb41cd825c14cffa105454b25e6ae751ee0",
    "MODEL_CARD": "302db8a930ffc2b1c2181db26deaf8272116eca2b08b8f80da6375b0a994af7b",
}


def sha256(path):
    digest = hashlib.sha256()
    with open(path, "rb") as file:
        for block in iter(lambda: file.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest()


def verify(path, expected):
    if sha256(path) != expected:
        path.unlink(missing_ok=True)
        raise SystemExit(f"Checksum mismatch for {path.name}; the file was removed. Run setup again.")


def fetch(url, destination, expected):
    destination.parent.mkdir(parents=True, exist_ok=True)
    if destination.is_file() and destination.stat().st_size > 0 and sha256(destination) == expected:
        return
    print(f"Downloading {destination.name}", flush=True)
    temporary = destination.with_name(destination.name + ".partial")
    urllib.request.urlretrieve(url, temporary)
    verify(temporary, expected)
    temporary.replace(destination)


fetch(f"https://huggingface.co/ggerganov/whisper.cpp/resolve/{WHISPER_REVISION}/ggml-base.en.bin",
      models / "whisper" / "ggml-base.en.bin", WHISPER_SHA256)
if args.multilingual:
    fetch(f"https://huggingface.co/ggerganov/whisper.cpp/resolve/{WHISPER_REVISION}/ggml-small.bin",
          models / "whisper" / "ggml-small.bin", WHISPER_SMALL_SHA256)
print("Downloading NLLB-200 distilled 600M (CC-BY-NC-4.0, personal/research use)", flush=True)
nllb = models / "nllb-200-distilled-600M"
snapshot_download("facebook/nllb-200-distilled-600M", revision=NLLB_REVISION, local_dir=str(nllb), token=False,
                  allow_patterns=["config.json", "generation_config.json", "pytorch_model.bin", "sentencepiece.bpe.model",
                                  "special_tokens_map.json", "tokenizer.json", "tokenizer_config.json", "README.md"])
verify(nllb / "pytorch_model.bin", NLLB_WEIGHTS_SHA256)
base = f"https://huggingface.co/rhasspy/piper-voices/resolve/{PIPER_REVISION}/vi/vi_VN/vais1000/medium/"
for name, expected in PIPER_SHA256.items():
    fetch(base + name, models / "piper" / name, expected)
if args.sample:
    sample = root / "artifacts" / "samples" / "jfk.wav"
    sample.parent.mkdir(parents=True, exist_ok=True)
    if not sample.is_file():
        urllib.request.urlretrieve("https://raw.githubusercontent.com/ggerganov/whisper.cpp/master/samples/jfk.wav", sample)
print("Models ready. No key is required.", flush=True)
