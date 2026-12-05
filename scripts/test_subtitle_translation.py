"""Checks for local/subtitle_translation.py. Run: python scripts/test_subtitle_translation.py"""
import pathlib
import sys
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent.parent / "local"))
from subtitle_translation import tidy_result, translate_subtitle  # noqa: E402


def echo(text):
    return text


class SourceClean(unittest.TestCase):
    # Auto captions keep stutters; the translation model turns them into long loops.
    def test_repeated_words_and_phrases_collapse(self):
        self.assertEqual(translate_subtitle("no no no no no", echo), "No.")
        self.assertEqual(translate_subtitle("okay okay okay so", echo), "Okay so.")
        self.assertEqual(translate_subtitle("it's it's it's really really really important", echo), "It's really important.")
        self.assertEqual(translate_subtitle("you know you know what I mean", echo), "You know what I mean")
        self.assertEqual(translate_subtitle("oh my god oh my god", echo), "Oh my god.")

    def test_fillers_and_sound_tags_are_dropped(self):
        self.assertEqual(translate_subtitle("so um so what we're going to do is", echo), "So what we're going to do is")
        self.assertEqual(translate_subtitle("[Music] hey guys welcome back", echo), "Hey guys welcome back")
        self.assertEqual(translate_subtitle("♪ la la la ♪ and we start", echo), "La and we start")

    def test_short_lines_are_closed(self):
        # OPUS-MT reads a bare "No" as a label ("Tên:"); "No." comes back as "Không.".
        seen = []
        translate_subtitle("go go go", lambda text: seen.append(text) or "Đi nào.")
        translate_subtitle("that's crazy", lambda text: seen.append(text) or "x")
        translate_subtitle("and this is the part where we", lambda text: seen.append(text) or "x")
        self.assertEqual(seen, ["Go.", "That's crazy.", "And this is the part where we"])

    def test_nothing_left_keeps_the_original(self):
        self.assertEqual(translate_subtitle("[Music]", echo), "[Music]")
        self.assertEqual(translate_subtitle("uh", echo), "Uh.")

    def test_ordinary_text_is_unchanged(self):
        self.assertEqual(translate_subtitle("We had had enough of it.", echo), "We had had enough of it.")
        self.assertEqual(translate_subtitle("Bye bye.", echo), "Bye bye.")
        # Doubles that are grammar, not stutters.
        self.assertEqual(translate_subtitle("What it is is a scam.", echo), "What it is is a scam.")
        self.assertEqual(translate_subtitle("I know that that is true.", echo), "I know that that is true.")

    def test_meaningful_symbols_stay(self):
        self.assertEqual(translate_subtitle("Today we use C# and #hashtags.", echo), "Today we use C# and #hashtags.")
        # The model garbles brackets ("[Save và sau đó [Close"); the key name itself is kept.
        self.assertEqual(translate_subtitle("Press [Enter] to continue.", echo), "Press Enter to continue.")
        self.assertEqual(translate_subtitle("Press[Enter]to continue.", echo), "Press Enter to continue.")
        self.assertEqual(translate_subtitle("Click [Save] and then [Close].", echo), "Click Save and then Close.")
        self.assertEqual(translate_subtitle("[Laughter] that was fun.", echo), "That was fun.")
        self.assertEqual(translate_subtitle("[Music] Press [Enter] to continue. [Applause]", echo), "Press Enter to continue.")
        # Any other bracket is a sound cue, listed or not.
        self.assertEqual(translate_subtitle("We should go. [Coughing] It is late.", echo), "We should go. It is late.")

    def test_numbers_are_not_stutters(self):
        self.assertEqual(translate_subtitle("Dial 1 1 1 to continue.", echo, preserve_numbers=True), "Dial 1 1 1 to continue.")
        self.assertEqual(tidy_result("Gọi 1 1 1 để tiếp tục."), "Gọi 1 1 1 để tiếp tục.")


class ResultClean(unittest.TestCase):
    def test_word_loops_shrink(self):
        self.assertEqual(tidy_result("Không không không không không Không Không"), "Không")
        self.assertEqual(tidy_result("And và và và sau đó"), "And và sau đó")
        self.assertEqual(tidy_result("nền nền nền có nền nền có thể"), "nền có nền nền có thể")

    def test_phrase_loops_shrink(self):
        self.assertEqual(tidy_result("chúng ta chúng ta chúng ta đi"), "chúng ta đi")

    def test_vietnamese_doubles_stay(self):
        self.assertEqual(tidy_result("Đi từ từ thôi, dần dần sẽ quen."), "Đi từ từ thôi, dần dần sẽ quen.")

    def test_dialogue_dash_is_removed(self):
        self.assertEqual(tidy_result("- Không."), "Không.")
        self.assertEqual(tidy_result("– Ừ."), "Ừ.")
        self.assertEqual(tidy_result("- 5 Grad"), "- 5 Grad")  # a minus sign, not a dash
        self.assertEqual(tidy_result("— 5 phút nữa."), "5 phút nữa.")  # a spaced dash before a line is dialogue
        self.assertEqual(tidy_result("–5 °C"), "–5 °C")  # a dash attached to a number is a minus sign

    def test_model_symbols_are_removed(self):
        self.assertEqual(tidy_result("# yeah yeah # # # #"), "yeah yeah")
        self.assertEqual(tidy_result("♪ Đó chính là ♪"), "Đó chính là")
        self.assertEqual(tidy_result("& ____"), "& ____")  # nothing speakable left: keep it, the caller reports it

    def test_translation_goes_through_the_result_clean_up(self):
        self.assertEqual(translate_subtitle("Stop.", lambda _: "Dừng lại dừng lại dừng lại."), "Dừng lại.")


if __name__ == "__main__":
    unittest.main()
