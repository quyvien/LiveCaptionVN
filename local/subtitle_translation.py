"""Prepare conversational English subtitles for the local translation model."""
import re


PRODUCTS = (
    "OpenAI Codex", "Claude Code", "GitHub Copilot", "ChatGPT", "OpenAI",
    "Anthropic", "Google DeepMind", "VS Code", "GitHub", "YouTube", "Codex", "Claude",
)
PRODUCT = "|".join(re.escape(name) for name in PRODUCTS)
PRODUCT_NAMES = {name.lower() for name in PRODUCTS}
NAME_WORD = r"[^\W\d_][^\W\d_]*(?:[’'\-][^\W\d_]+)*"
TOKEN = re.compile(rf"(?<!\w)(?:(?i:{PRODUCT})(?!\w)|{NAME_WORD})")
COMMON_WORDS = set("""
    I A An The This That These Those It Its He She We You They Me My Our His Her
    Their Is Are Was Were Do Does Did Can Could Should Would Will Have Has Had
    Be Been Being And Or But So At To From With On In As If Not No Yes Let
    Here There Now When Where How Who What Why Which First Next Then Finally
    Today Tomorrow Yesterday Last Welcome Hello Hey Hi Thanks Thank Please
    English Vietnamese Monday Tuesday Wednesday Thursday Friday Saturday Sunday
    January February March April May June July August September October November December
""".split())
FILLER = re.compile(r"^(?:(?:well|um|uh|you know|basically)[,;]\s+)+", re.I)
SO_FILLER = re.compile(r"^so,\s+(?=(?:well|um|uh|you know|basically)[,;])", re.I)
MARKER = re.compile(r"\(\s*X\s*(\d+)\s*\)", re.I)
NUMBERS = re.compile(r"(?<!\w)\d+(?:[.,:/-]\d+)*%?(?!\w)")
SENTENCE_START = re.compile(r"(?:^|[.!?]\s*|[“\"]\s*)$")
NAME_SUBJECT = re.compile(r"^\s+(?:said|says|told|asked|replied|wrote|thinks|thought|joined|met)\b")
NAME_SUFFIXES = {"An", "Anh", "Em", "Jr", "Sr", "II", "III"}
IDIOMS = (
    (re.compile(r"\blet['’]s (?:give it a shot|give it a try)\b", re.I), "We should try it"),
    (re.compile(r"\b(?:give it a shot|give it a try)\b", re.I), "try it"),
    (re.compile(r"\bget back to work\b", re.I), "resume work"),
)


def name_spans(text):
    words = list(TOKEN.finditer(text))
    i = 0
    while i < len(words):
        word = words[i]
        value = word.group()
        if value.lower() in PRODUCT_NAMES:
            yield word.span()
        elif value[0].isupper() and value not in COMMON_WORDS and not text.isupper():
            j = i + 1
            while j < len(words) and text[words[j - 1].end():words[j].start()] == " ":
                following = words[j].group()
                if (not following[0].isupper() or following.lower() in PRODUCT_NAMES
                        or following in COMMON_WORDS and following not in NAME_SUFFIXES):
                    break
                j += 1
            if (j > i + 1 or not SENTENCE_START.search(text[:word.start()])
                    or NAME_SUBJECT.match(text[word.end():])):
                yield word.start(), words[j - 1].end()
            i = j
            continue
        i += 1


# Auto captions keep stutters ("it's it's it's", "no no no no"); the translation models turn
# them into long loops ("Không" 17 times). Collapse them before translating, and loops after.
# Brackets in captions are sound cues ("[Music]", "[Coughing]"), except a key or button after a verb
# ("Press [Enter]"), which is kept without the brackets the model garbles. A lone "#" is decoration;
# "C#" and "#tag" are text.
KEY_VERB = re.compile(r"\b(?:press|click|hit|tap|select|choose|type|push)\b", re.I)
BRACKETED = re.compile(r"\s*\[([^\[\]]+)\]\s*")


def _unwrap_labels(text):
    """Keeps a bracketed label that follows a key verb in the same sentence; other brackets stay for SOUND_TAG."""
    def label(match):
        sentence = re.split(r"[.!?]", text[:match.start()])[-1]
        return f" {match.group(1)} " if KEY_VERB.search(sentence) else match.group(0)
    return BRACKETED.sub(label, text)
SOUND_TAG = re.compile(r"\[[^\]]*\]|[♪♫]+|(?<!\S)#+(?!\S)")
HESITATION = re.compile(r"(?<!\w)(?:uh+|um+|uhm|erm|hmm+)(?!\w),?", re.I)
# Words people stutter on that almost never double in grammar ("is is", "that that" and "had had" can).
STUTTER = set("""
    i i'm it's the a an and so we we're you you're that's to but or my like just
""".split())
EDGE = "\"'“”‘’.,!?;:…-–—()"


def _core(word):
    return word.strip(EDGE).lower()


def _collapse(words, repeats_needed):
    """Shrinks a run of the same 1–3 word group to one copy, keeping the run's final punctuation."""
    i = 0
    while i < len(words):
        collapsed = False
        for size in (1, 2, 3):
            group = [_core(word) for word in words[i:i + size]]
            # Digits are never a loop: "1 1 1" is a number to keep.
            if len(group) < size or not all(group) or any(any(c.isdigit() for c in word) for word in group):
                continue
            count = 1
            while [_core(word) for word in words[i + count * size:i + (count + 1) * size]] == group:
                count += 1
            if count < repeats_needed(group):
                continue
            last = words[i + count * size - 1]
            kept = words[i:i + size]
            kept[-1] = kept[-1].rstrip(EDGE) + last[len(last.rstrip(EDGE)):]
            words[i:i + count * size] = kept
            collapsed = True
            break
        if not collapsed:
            i += 1
    return words


def _speakable(text):
    return any(character.isalnum() for character in text)


def tidy_source(text):
    cleaned = " ".join(HESITATION.sub("", SOUND_TAG.sub(" ", _unwrap_labels(text))).split())
    cleaned = re.sub(r"\s+([.,!?;:])", r"\1", cleaned)
    # Phrases said twice and words said three times are stutters; a doubled common word is too.
    # Other doubles ("had had", "bye bye") are ordinary English.
    words = _collapse(cleaned.split(), lambda group: 2 if len(group) > 1 or group[0] in STUTTER else 3)
    cleaned = " ".join(words)
    if not _speakable(cleaned):
        cleaned = text
    # The model reads a bare short line as a label ("No" -> "Tên:"); closed, it translates it ("Không.").
    if len(cleaned.split()) <= 3 and cleaned[-1:].isalnum():
        cleaned += "."
    return cleaned


def tidy_result(text):
    """Removes symbols the model invents and loops it falls into. Vietnamese doubles ("từ từ") stay."""
    cleaned = " ".join(re.sub(r"_{2,}", " ", SOUND_TAG.sub(" ", text)).split())
    # The dialogue dash it learned. A dash attached to a number ("–5 °C") or a spaced hyphen before
    # one ("- 5 Grad") may be a minus sign; a spaced en or em dash ("— 5 phút nữa") is dialogue.
    cleaned = re.sub(r"^(?:[–—](?:\s+|(?=[^\d\s]))|-\s+(?!\d))", "", cleaned)
    cleaned = " ".join(_collapse(cleaned.split(), lambda group: 3))
    return cleaned if _speakable(cleaned) else text


def translate_subtitle(source, translate, preserve_numbers=False):
    return tidy_result(_translate_subtitle(tidy_source(" ".join(source.split())), translate, preserve_numbers))


def _translate_subtitle(source, translate, preserve_numbers=False):
    text = " ".join(source.split())
    stripped = FILLER.sub("", SO_FILLER.sub("", text))
    if stripped:
        text = stripped
    text = re.sub(r"(?<!\w)'(\S.*?)'(?!\w)", lambda match: '"' + match.group(1) + '"', text)
    for idiom, replacement in IDIOMS:
        text = idiom.sub(replacement, text)
    spans = list(name_spans(text))
    if preserve_numbers:
        spans = sorted(spans + [match.span() for match in NUMBERS.finditer(text)])
    if not spans or MARKER.search(text):
        return translate(text[:1].upper() + text[1:])
    names = [text[start:end] for start, end in spans]
    def keeps_names(result):
        return all(len(re.findall(rf"(?<!\w){re.escape(name)}(?!\w)", result)) >= names.count(name)
                   for name in set(names))

    if preserve_numbers:
        # Marian often copies names and digits directly. Markers disturb its word order.
        plain = translate(text)
        if keeps_names(plain):
            return plain
    parts = []
    cursor = 0
    for index, (start, end) in enumerate(spans, 1):
        parts.extend((text[cursor:start], f"(X{index})"))
        cursor = end
    parts.append(text[cursor:])
    # Translate the full sentence so the model can move names with their clauses.
    masked = "".join(parts)
    result = translate(masked[:1].upper() + masked[1:])
    if sorted(int(match.group(1)) for match in MARKER.finditer(result)) == list(range(1, len(names) + 1)):
        if re.match(r"^\(X1\) (?:used|uses)\b", masked):
            result = re.sub(r"^(\(X1\)) được sử dụng\b", r"\1 dùng", result, flags=re.I)
        if re.match(r"^\(X1\) told \(X2\)", masked):
            result = re.sub(r"^(\(X1\) nói) (\(X2\))", r"\1 với \2", result, flags=re.I)
        return MARKER.sub(lambda match: names[int(match.group(1)) - 1], result)

    # If the model changes a marker, prefer the unmasked translation when it keeps
    # all names. Otherwise translate the surrounding text and copy names verbatim.
    result = plain if preserve_numbers else translate(text)
    if keeps_names(result):
        return result
    for index in range(0, len(parts), 2):
        fragment = parts[index]
        if any(character.isalpha() for character in fragment):
            prefix = fragment[:len(fragment) - len(fragment.lstrip())]
            suffix = fragment[len(fragment.rstrip()):]
            parts[index] = prefix + translate(fragment.strip()).strip() + suffix
        if index + 1 < len(parts):
            parts[index + 1] = names[index // 2]
    return "".join(parts)
