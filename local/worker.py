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
from subtitle_translation import translate_subtitle

def reply(value):
    print(json.dumps(value, ensure_ascii=False), flush=True)

try:
    import torch
    from transformers import AutoTokenizer, AutoModelForSeq2SeqLM
    from piper import PiperVoice
    root = pathlib.Path(sys.argv[1])
    torch.set_num_threads(max(1, min(6, (os.cpu_count() or 4) - 2)))
    model_path = root / "models" / "nllb-200-distilled-600M"
    tokenizer = AutoTokenizer.from_pretrained(str(model_path), src_lang="eng_Latn", local_files_only=True)
    model = AutoModelForSeq2SeqLM.from_pretrained(str(model_path), local_files_only=True).eval()
    # CPU-only dynamic int8 for Linear layers; embeddings remain in floating point.
    # Same NLLB checkpoint, lower memory/compute demand for this personal prototype.
    model = torch.ao.quantization.quantize_dynamic(model, {torch.nn.Linear}, dtype=torch.qint8, inplace=True)
    voice = PiperVoice.load(str(root / "models" / "piper" / "vi_VN-vais1000-medium.onnx"))
    target_language = tokenizer.convert_tokens_to_ids("vie_Latn")

    def translate(text):
        inputs = tokenizer(text, return_tensors="pt", truncation=True, max_length=256)
        with torch.inference_mode():
            result = model.generate(**inputs, forced_bos_token_id=target_language,
                                    max_new_tokens=256, num_beams=3)
        return tokenizer.batch_decode(result, skip_special_tokens=True)[0]

    reply({"ready": True})
    for line in sys.stdin:
        request = json.loads(line)
        started = time.perf_counter()
        try:
            text = request["text"].strip()
            if request["op"] == "translate":
                reply({"text": translate_subtitle(text, translate), "seconds": time.perf_counter() - started})
            elif request["op"] == "synthesize":
                audio = io.BytesIO()
                with wave.open(audio, "wb") as output:
                    voice.synthesize_wav(text, output)
                reply({"wav": base64.b64encode(audio.getvalue()).decode("ascii"), "seconds": time.perf_counter() - started})
            else:
                reply({"error": "Unknown local operation"})
        except Exception:
            traceback.print_exc(file=sys.stderr)
            reply({"error": "Local inference failed; check runtime and model files."})
except Exception:
    traceback.print_exc(file=sys.stderr)
    reply({"error": "Local models could not be loaded. Run scripts/Setup-LocalMode.ps1."})
    sys.exit(1)
