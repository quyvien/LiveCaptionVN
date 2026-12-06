"""Offline JSON-lines worker for either OPUS-MT or the preset VieNeu Turbo voice."""
import base64
import contextlib
import io
import json
import os
from pathlib import Path
import re
import sys
import traceback

os.environ["HF_HUB_OFFLINE"] = "1"
os.environ["TRANSFORMERS_OFFLINE"] = "1"
os.environ["HF_HUB_DISABLE_TELEMETRY"] = "1"
root = Path(sys.argv[1])
os.environ["HF_HUB_CACHE"] = str(root / "models" / "youtube-hf")
operation = sys.argv[2]
protocol = sys.stdout


def reply(payload):
    print(json.dumps(payload, ensure_ascii=False), file=protocol, flush=True)


def load_translation():
    import torch
    from transformers import MarianMTModel, MarianTokenizer
    from subtitle_translation import rewrite_outside_terms, translate_subtitle

    torch.set_num_threads(min(4, os.cpu_count() or 1))
    path = root / "models" / "opus-mt-en-vi"
    tokenizer = MarianTokenizer.from_pretrained(path, local_files_only=True)
    model = MarianMTModel.from_pretrained(path, local_files_only=True).eval()

    def translate(text):
        inputs = tokenizer(text, return_tensors="pt", max_length=384, truncation=True)
        budget = min(384, max(24, inputs.input_ids.shape[1] * 3 + 12))
        with torch.inference_mode():
            result = model.generate(**inputs, max_new_tokens=budget, num_beams=2, no_repeat_ngram_size=4)
        return tokenizer.batch_decode(result, skip_special_tokens=True)[0]

    def run(text, glossary):
        # Keep technical phrases together so an isolated acronym does not change their meaning.
        # A glossary entry for the phrase wins over this rewrite.
        text = rewrite_outside_terms(text, [(re.compile(r"\bAPI latency\b", re.I), "API response delay")], glossary)
        return {"text": translate_subtitle(text, translate, preserve_numbers=True, glossary=glossary)}

    return lambda request: run(request["text"].strip(), request.get("glossary") or ())


def load_voice():
    import soundfile
    from vieneu import Vieneu

    path = root / "models" / "vieneu-v3-turbo"
    tts = Vieneu(mode="v3turbo", device="cpu", backend="onnx",
                 backbone_repo=str(path), onnx_dir=str(path / "onnx_update"), threads=4)
    voices = {name: tts.get_preset_voice(name) for name in ("Xuân Vĩnh", "Quỳnh Anh")}

    def synthesize(request):
        text = " ".join(request["text"].split())
        if not any(char.isalnum() for char in text):
            raise ValueError("No speakable text.")
        # A live cue often ends at a wrap or comma. Give the model a closed phrase.
        text = text.rstrip(" ,;:")
        if text[-1].isalnum():
            text += "."
        voice = voices.get(request.get("voice") or "Xuân Vĩnh")
        if voice is None:
            raise ValueError("Unknown preset voice.")
        audio = tts.infer(text, voice=voice, temperature=0.65)
        buffer = io.BytesIO()
        soundfile.write(buffer, audio, tts.sample_rate, format="WAV", subtype="PCM_16")
        return {"wav": base64.b64encode(buffer.getvalue()).decode("ascii")}

    return synthesize


with contextlib.redirect_stdout(sys.stderr):
    try:
        run = {"translate": load_translation, "synthesize": load_voice}[operation]()
        reply({"ready": True})
    except Exception:
        traceback.print_exc()
        reply({"ready": False})
        sys.exit(1)
    for line in sys.stdin:
        try:
            request = json.loads(line)
            if request["op"] != operation:
                raise ValueError("Wrong worker operation.")
            reply(run(request))
        except Exception:
            traceback.print_exc()
            reply({"error": "Local inference failed."})
