"""Voices cloned from a few seconds of the video's own speaker ("Giọng người nói").

The sample arrives as base64 int16 PCM. It is written to a temp WAV only for as long as
VieNeu needs to read it, then deleted; the enrolled voice lives in memory and is gone
when the worker exits.
"""
import base64
import binascii
from collections import OrderedDict
import os
import secrets
import tempfile
import threading

SAMPLE_RATE = 16000
MIN_SECONDS, MAX_SECONDS = 3.0, 12.0
PREFIX = "speaker:"


class SpeakerVoices:
    def __init__(self, encode, keep=8, prepare=None):
        # encode(wav_path) -> (speaker_emb, codes); prepare() loads the cloning models ahead of time.
        self.encode = encode
        self.keep = keep
        self.voices = OrderedDict()
        self.prepare = prepare
        self.loading = None

    def warm(self):
        """Load the cloning models on a background thread, so the worker keeps reading meanwhile."""
        if self.prepare is None or self.loading is not None:
            return

        def load():
            try:
                self.prepare()
            except Exception:  # enroll() loads them itself and reports the error
                pass

        self.loading = threading.Thread(target=load, name="speaker-voice-warmup", daemon=True)
        self.loading.start()

    def enroll(self, pcm_base64, sample_rate):
        if sample_rate != SAMPLE_RATE:
            raise ValueError("Speaker samples must be 16 kHz.")
        try:
            pcm = base64.b64decode(pcm_base64, validate=True)
        except (binascii.Error, ValueError, TypeError) as error:
            raise ValueError("The speaker sample is not base64.") from error
        seconds = len(pcm) / 2 / SAMPLE_RATE
        if len(pcm) % 2 or not MIN_SECONDS <= seconds <= MAX_SECONDS:
            raise ValueError("Speaker samples must be 3 to 12 seconds of 16-bit audio.")
        if self.loading is not None:
            self.loading.join()  # never load the models twice at once
        import numpy
        import soundfile
        handle, path = tempfile.mkstemp(suffix=".wav", prefix="lcvn-speaker-")
        os.close(handle)
        try:
            soundfile.write(path, numpy.frombuffer(pcm, dtype="<i2"), SAMPLE_RATE, subtype="PCM_16")
            speaker_emb, codes = self.encode(path)
        finally:
            try:
                os.remove(path)
            except OSError:
                pass
        name = PREFIX + secrets.token_hex(6)
        self.voices[name] = {"speaker_emb": speaker_emb, "codes": codes}
        while len(self.voices) > self.keep:
            self.voices.popitem(last=False)
        return name

    def get(self, name):
        return self.voices.get(name) if isinstance(name, str) else None
