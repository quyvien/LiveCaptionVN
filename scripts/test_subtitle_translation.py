"""Checks for local/subtitle_translation.py. Run: python scripts/test_subtitle_translation.py"""
import pathlib
import sys
import unittest

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent.parent / "local"))
import re  # noqa: E402
from subtitle_translation import rewrite_outside_terms, tidy_result, translate_subtitle  # noqa: E402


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

class Glossary(unittest.TestCase):
    # The user's term list: each English term comes out as the Vietnamese they chose.
    @staticmethod
    def model(table):
        seen = []
        def translate(text):
            seen.append(text)
            return table.get(text, text)
        return translate, seen

    def test_term_rides_through_as_a_name_like_token(self):
        # Around "(X1)" the model lost the sense of "train" ("đi xe lửa"); around "Xa" it keeps it.
        translate, seen = self.model({"We train a Xa on the Xb every day.": "Chúng tôi huấn luyện một Xa trên Xb mỗi ngày."})
        result = translate_subtitle("We train a machine learning model on the GPU every day.", translate,
                                    glossary=[("machine learning model", "mô hình học máy"), ("gpu", "card đồ họa")])
        self.assertEqual(seen, ["We train a Xa on the Xb every day."])
        self.assertEqual(result, "Chúng tôi huấn luyện một mô hình học máy trên card đồ họa mỗi ngày.")

    def test_marker_when_a_token_is_lost(self):
        translate, seen = self.model({
            "We use Xa every day.": "Chúng ta dùng X mỗi ngày.",
            "We use (X1) every day.": "Chúng ta dùng (X1) mỗi ngày."})
        result = translate_subtitle("We use Kubernetes every day.", translate, glossary=[("Kubernetes", "K8s")])
        self.assertEqual(result, "Chúng ta dùng K8s mỗi ngày.")
        self.assertEqual(seen, ["We use Xa every day.", "We use (X1) every day."])

    def test_text_that_already_says_xa_uses_markers(self):
        translate, seen = self.model({})
        translate_subtitle("Xa met the GPU team.", translate, glossary=[("GPU", "card đồ họa")])
        self.assertFalse(any(" Xa" in text or text.endswith("Xb") for text in seen[1:]))
        self.assertTrue(all("(X" in text for text in seen))

    def test_lost_marker_still_gets_the_term(self):
        # Neither way worked: the text around the term is translated in pieces.
        translate, _ = self.model({"We use": "Chúng ta dùng", "every day.": "mỗi ngày."})
        result = translate_subtitle("We use Kubernetes every day.", lambda t: "Câu bị hỏng." if "Xa" in t or "(X1)" in t else translate(t),
                                    glossary=[("Kubernetes", "K8s")])
        self.assertEqual(result, "Chúng ta dùng K8s mỗi ngày.")

    def test_any_case_longest_first_and_every_occurrence(self):
        result = translate_subtitle("Machine Learning and machine learning models.", echo,
                                    glossary=[("machine learning", "học máy"), ("machine learning models", "các mô hình học máy")])
        self.assertEqual(result, "Học máy and các mô hình học máy.")

    def test_whole_words_only(self):
        translate, seen = self.model({"The Xa is rapid.": "Xa rất nhanh."})
        result = translate_subtitle("The API is rapid.", translate, glossary=[("API", "giao diện lập trình"), ("pi", "số pi")])
        self.assertEqual(result, "Giao diện lập trình rất nhanh.")
        self.assertEqual(seen, ["The Xa is rapid."])

    def test_keep_a_name_as_written(self):
        self.assertEqual(translate_subtitle("Ask Claude Code.", echo, glossary=[("claude code", "Claude Code")]), "Ask Claude Code.")

    def test_bad_entries_are_ignored(self):
        self.assertEqual(translate_subtitle("Hello there.", echo, glossary=[("", "x"), ("hello",), None, ("there", " ")]), "Hello there.")

    def test_user_term_wins_over_built_in_rewrites(self):
        seen = []
        translate_subtitle("Let's give it a shot today.", lambda t: seen.append(t) or t, glossary=[("give it a shot", "thử một phen")])
        self.assertFalse(any("We should try it" in text for text in seen))
        rule = [(re.compile(r"\bAPI latency\b", re.I), "API response delay")]
        self.assertEqual(rewrite_outside_terms("API latency matters.", rule, [("API latency", "độ trễ API")]), "API latency matters.")
        self.assertEqual(rewrite_outside_terms("API latency matters.", rule),
                         "API response delay matters.")

    def test_a_number_in_the_glossary_is_a_term(self):
        result = translate_subtitle("The answer is 42.", echo, preserve_numbers=True, glossary=[("42", "bốn mươi hai")])
        self.assertEqual(result, "The answer is bốn mươi hai.")

    def test_numbers_beside_a_term(self):
        result = translate_subtitle("Run 3 GPU jobs.", echo, preserve_numbers=True, glossary=[("GPU", "card đồ họa")])
        self.assertEqual(result, "Run 3 card đồ họa jobs.")


class SpeakerMarkers(unittest.TestCase):
    def test_turn_markers_are_not_read(self):
        self.assertEqual(translate_subtitle(">> Hello there.", echo), "Hello there.")
        self.assertEqual(translate_subtitle(">>Yes, it is.", echo), "Yes, it is.")


if __name__ == "__main__":
    unittest.main()
