import base64
import math
import os
import pathlib
import re
import struct
import sys
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent.parent / "local"))
from speaker_voice import SpeakerVoices  # noqa: E402


def tone(seconds, rate=16000):
    samples = [int(8000 * math.sin(2 * math.pi * 220 * i / rate)) for i in range(int(seconds * rate))]
    return base64.b64encode(struct.pack(f"<{len(samples)}h", *samples)).decode("ascii")


class Enrolment(unittest.TestCase):
    def setUp(self):
        self.paths = []

        def encode(path):
            self.paths.append(path)
            self.assertTrue(os.path.exists(path))
            return ("emb", "codes:" + str(len(self.paths)))
        self.voices = SpeakerVoices(encode)

    def test_enroll_returns_name_and_get_returns_voice(self):
        name = self.voices.enroll(tone(5), 16000)
        self.assertRegex(name, r"^speaker:[0-9a-f]{12}$")
        self.assertEqual(self.voices.get(name), {"speaker_emb": "emb", "codes": "codes:1"})
        self.assertIsNone(self.voices.get("speaker:000000000000"))
        self.assertIsNone(self.voices.get("Xuân Vĩnh"))

    def test_temp_file_is_deleted(self):
        self.voices.enroll(tone(4), 16000)
        self.assertFalse(os.path.exists(self.paths[-1]))

        def broken(path):
            self.paths.append(path)
            raise RuntimeError("model failed")
        with self.assertRaises(RuntimeError):
            SpeakerVoices(broken).enroll(tone(4), 16000)
        self.assertFalse(os.path.exists(self.paths[-1]))

    def test_rejects_short_long_and_wrong_rate(self):
        for pcm, rate in ((tone(2.0), 16000), (tone(13.0), 16000), (tone(5, 44100), 44100)):
            with self.assertRaises(ValueError):
                self.voices.enroll(pcm, rate)
        with self.assertRaises(ValueError):
            self.voices.enroll("not base64!", 16000)
        self.assertEqual(self.paths, [])

    def test_keeps_eight_voices(self):
        names = [self.voices.enroll(tone(3), 16000) for _ in range(9)]
        self.assertEqual(len(set(names)), 9)
        self.assertIsNone(self.voices.get(names[0]))
        self.assertIsNotNone(self.voices.get(names[-1]))


class Warmup(unittest.TestCase):
    def test_warm_loads_in_the_background_and_enrol_waits_for_it(self):
        import threading
        import time
        release, order = threading.Event(), []

        def prepare():
            release.wait(5)
            order.append("prepared")

        voices = SpeakerVoices(lambda path: (order.append("encoded"), ("emb", "codes"))[1], prepare=prepare)
        started = time.monotonic()
        voices.warm()
        voices.warm()  # a second request does not load twice
        self.assertLess(time.monotonic() - started, 1, "warm() must not block the worker")
        threading.Timer(0.2, release.set).start()
        voices.enroll(tone(3), 16000)
        self.assertEqual(order, ["prepared", "encoded"])

    def test_warm_failure_is_left_to_enrol(self):
        def prepare():
            raise RuntimeError("model missing")

        voices = SpeakerVoices(lambda path: ("emb", "codes"), prepare=prepare)
        voices.warm()
        self.assertTrue(voices.enroll(tone(3), 16000).startswith("speaker:"))


if __name__ == "__main__":
    unittest.main()
