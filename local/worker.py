"""Local JSON-lines worker. stdout is protocol only; never sends user data to a server."""
import os
os.environ["HF_HUB_OFFLINE"] = "1"
os.environ["TRANSFORMERS_OFFLINE"] = "1"
os.environ["HF_HUB_DISABLE_TELEMETRY"] = "1"
import sys
import json
import pathlib
import base64
import io
import wave
import time
import traceback
from subtitle_translation import tidy_result, translate_subtitle

def reply(value):
    print(json.dumps(value, ensure_ascii=False), flush=True)


# Mirrors SourceLanguages.All in the app (NLLB codes).
SOURCES = {"eng_Latn", "jpn_Jpan", "kor_Hang", "zho_Hans", "fra_Latn", "deu_Latn", "spa_Latn", "rus_Cyrl", "tha_Thai", "por_Latn"}


def load_translation(root):
    import torch
    from transformers import AutoTokenizer, AutoModelForSeq2SeqLM

    torch.set_num_threads(max(1, min(6, (os.cpu_count() or 4) - 2)))
    model_path = root / "models" / "nllb-200-distilled-600M"
    tokenizer = AutoTokenizer.from_pretrained(str(model_path), src_lang="eng_Latn", local_files_only=True)
    model = AutoModelForSeq2SeqLM.from_pretrained(str(model_path), local_files_only=True).eval()
    # CPU-only dynamic int8 for Linear layers; embeddings remain in floating point.
    # Same NLLB checkpoint, lower memory/compute demand for this personal prototype.
    model = torch.ao.quantization.quantize_dynamic(model, {torch.nn.Linear}, dtype=torch.qint8, inplace=True)
    target_language = tokenizer.convert_tokens_to_ids("vie_Latn")

    def translate(text, src="eng_Latn"):
        tokenizer.src_lang = src
        inputs = tokenizer(text, return_tensors="pt", truncation=True, max_length=256)
        # Greedy decoding: ~30% faster than 3 beams on CPU with near-identical subtitles.
        budget = min(256, max(24, inputs.input_ids.shape[1] * 3 + 12))
        with torch.inference_mode():
            result = model.generate(**inputs, forced_bos_token_id=target_language,
                                    max_new_tokens=budget, num_beams=1)
        return tokenizer.batch_decode(result, skip_special_tokens=True)[0]

    def run(text, request):
        src = request.get("src") or "eng_Latn"
        if src not in SOURCES:
            raise ValueError("Unsupported source language.")
        if src == "eng_Latn":
            return {"text": translate_subtitle(text, translate, glossary=request.get("glossary") or ())}
        # The subtitle clean-up rules are written for English; other languages only lose sound tags and loops.
        return {"text": tidy_result(translate(tidy_result(" ".join(text.split())), src))}

    return run


def load_synthesis(root):
    from piper import PiperVoice

    voice = PiperVoice.load(str(root / "models" / "piper" / "vi_VN-vais1000-medium.onnx"))

    def synthesize(text, request=None):
        audio = io.BytesIO()
        with wave.open(audio, "wb") as output:
            voice.synthesize_wav(text, output)
        return {"wav": base64.b64encode(audio.getvalue()).decode("ascii")}

    return synthesize


try:
    root = pathlib.Path(sys.argv[1])
    loaders = {"translate": load_translation, "synthesize": load_synthesis}
    operations = sys.argv[2:] or loaders
    handlers = {op: loaders[op](root) for op in operations}
    reply({"ready": True})
    for line in sys.stdin:
        started = time.perf_counter()
        try:
            request = json.loads(line)
            result = handlers[request["op"]](request["text"].strip(), request)
            reply({**result, "seconds": time.perf_counter() - started})
        except Exception:
            traceback.print_exc(file=sys.stderr)
            reply({"error": "Local inference failed; check runtime and model files."})
except Exception:
    traceback.print_exc(file=sys.stderr)
    reply({"error": "Local models could not be loaded. Run scripts/Setup-LocalMode.ps1."})
    sys.exit(1)
