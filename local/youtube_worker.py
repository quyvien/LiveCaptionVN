"""Offline JSON-lines worker for either OPUS-MT or VieNeu Turbo (preset voices, or one cloned from the speaker)."""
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
    from subtitle_translation import rewrite_outside_terms, translate_many

    torch.set_num_threads(min(4, os.cpu_count() or 1))
    path = root / "models" / "opus-mt-en-vi"
    tokenizer = MarianTokenizer.from_pretrained(path, local_files_only=True)
    model = MarianMTModel.from_pretrained(path, local_files_only=True).eval()
    # Dynamic int8 was measured and rejected: faster, but it garbled sentences fp32 got right.

    def translate_batch(texts):
        # Several sentences in one pass: padding is masked, so each comes out as it would alone.
        inputs = tokenizer(texts, return_tensors="pt", max_length=384, truncation=True, padding=True)
        budget = min(384, max(24, inputs.input_ids.shape[1] * 3 + 12))
        with torch.inference_mode():
            result = model.generate(**inputs, max_new_tokens=budget, num_beams=2, no_repeat_ngram_size=4)
        return tokenizer.batch_decode(result, skip_special_tokens=True)

    # Keep technical phrases together so an isolated acronym does not change their meaning.
    # A glossary entry for the phrase wins over this rewrite.
    rewrites = [(re.compile(r"\bAPI latency\b", re.I), "API response delay")]

    def run(texts, glossary):
        texts = [rewrite_outside_terms(text.strip(), rewrites, glossary) for text in texts]
        return translate_many(texts, translate_batch, preserve_numbers=True, glossary=glossary)

    def handle(request):
        glossary = request.get("glossary") or ()
        if request["op"] == "translate_batch":
            texts = request["texts"]
            if not isinstance(texts, list) or not 0 < len(texts) <= 32 or not all(isinstance(t, str) for t in texts):
                raise ValueError("A batch is 1 to 32 texts.")
            return {"texts": run(texts, glossary)}
        return {"text": run([request["text"]], glossary)[0]}

    return handle


def load_voice():
    import soundfile
    from vieneu import Vieneu

    path = root / "models" / "vieneu-v3-turbo"
    tts = Vieneu(mode="v3turbo", device="cpu", backend="onnx",
                 backbone_repo=str(path), onnx_dir=str(path / "onnx_update"), threads=4)
    voices = {name: tts.get_preset_voice(name) for name in ("Xuân Vĩnh", "Quỳnh Anh")}
    from speaker_voice import SpeakerVoices
    # Raw samples: measured closer to the speaker than denoised ones, and ~1 s instead of tens.
    encode = lambda path: tts.encode_reference(path, denoise=False)  # noqa: E731

    def prepare():
        # The cloning graphs load on first use: enrol 3 s of faint noise (no one's voice) to load them.
        import tempfile
        import numpy
        handle, path = tempfile.mkstemp(suffix=".wav", prefix="lcvn-speaker-warm-")
        os.close(handle)
        try:
            noise = (numpy.random.default_rng(0).standard_normal(3 * 16000) * 300).astype("<i2")
            soundfile.write(path, noise, 16000, subtype="PCM_16")
            encode(path)
        finally:
            try:
                os.remove(path)
            except OSError:
                pass

    speakers = SpeakerVoices(encode, prepare=prepare)

    def synthesize(request):
        text = " ".join(request["text"].split())
        if not any(char.isalnum() for char in text):
            raise ValueError("No speakable text.")
        # A live cue often ends at a wrap or comma. Give the model a closed phrase.
        text = text.rstrip(" ,;:")
        if text[-1].isalnum():
            text += "."
        name = request.get("voice") or "Xuân Vĩnh"
        voice = voices.get(name) or speakers.get(name)
        if voice is None:
            raise ValueError("Unknown voice.")
        audio = tts.infer(text, voice=voice, temperature=0.65)
        buffer = io.BytesIO()
        soundfile.write(buffer, audio, tts.sample_rate, format="WAV", subtype="PCM_16")
        return {"wav": base64.b64encode(buffer.getvalue()).decode("ascii")}

    def handle(request):
        if request["op"] == "warm_speaker":
            # On Windows the first import of scipy (librosa trims the sample with it) waits for the stdin read
            # this loop blocks in, which stalls a loader thread until the next request: import it here first.
            try:
                import librosa.effects  # noqa: F401
            except Exception:
                pass
            speakers.warm()
            return {"ok": True}
        if request["op"] == "enroll":
            return {"voice": speakers.enroll(request.get("pcm") or "", int(request.get("sr") or 0))}
        return synthesize(request)

    return handle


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
            allowed = (operation, operation + "_batch") + (("enroll", "warm_speaker") if operation == "synthesize" else ())
            if request["op"] not in allowed:
                raise ValueError("Wrong worker operation.")
            reply(run(request))
        except Exception:
            traceback.print_exc()
            reply({"error": "Local inference failed."})
