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
    I'm I'll I've I'd I’m I’ll I’ve I’d Okay OK Yeah Oh Well Also Just Maybe Actually Really
    Japanese Chinese Korean French German Spanish Russian Thai Portuguese Italian Dutch Arabic Hindi
    American British European Asian African Canadian Australian Mexican Indian Christmas
    Americans Europeans Asians Africans Canadians Australians Mexicans Indians Brits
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
# ">>" marks a new speaker in uploaded captions; it is not something to say.
SOUND_TAG = re.compile(r"\[[^\]]*\]|[♪♫]+|(?<!\S)#+(?!\S)|(?<!\S)>>+")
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


# Auto captions write the pronoun in lower case ("what i love", "i'm"); the models read a lone "i" as a
# letter and garble the sentence ("Anh yêu những gì em yêu").
LOWER_I = re.compile(r"(?<![\w'’.])i(?=(?:['’](?:m|ll|ve|d))?(?![\w'’]))(?!\.\w)")  # not "i.e."


def tidy_source(text):
    cleaned = " ".join(HESITATION.sub("", SOUND_TAG.sub(" ", _unwrap_labels(text))).split())
    cleaned = LOWER_I.sub("I", cleaned)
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


def translate_subtitle(source, translate, preserve_numbers=False, glossary=()):
    """glossary: (english, vietnamese) pairs from the user's term list. Each English term found as a
    whole word, in any case, comes out as its Vietnamese; it rides through the model as a marker."""
    return tidy_result(_translate_subtitle(tidy_source(" ".join(source.split())), translate, preserve_numbers,
                                           _glossary_terms(glossary)))


def _glossary_terms(glossary):
    terms = []
    for pair in glossary or ():
        try:
            english, vietnamese = (" ".join(str(part).split()) for part in pair)
        except (TypeError, ValueError):
            continue
        if english and vietnamese:
            terms.append((english, vietnamese))
    # Longest first, so "machine learning model" wins over "machine learning".
    return sorted(terms, key=lambda term: -len(term[0]))


def _glossary_spans(text, terms):
    """(start, end, vietnamese, english) for each glossary term in text, without overlaps."""
    taken = []
    for english, vietnamese in terms:
        for match in re.finditer(rf"(?<!\w){re.escape(english)}(?!\w)", text, re.I):
            start, end = match.span()
            if all(end <= s or start >= e for s, e, *_ in taken):
                taken.append((start, end, vietnamese, english))
    return sorted(taken)


# Glossary terms ride through the model as short name-like tokens ("Xa", "Xb"): Marian copies them and,
# unlike "(X1)", keeps the sentence's sense around them ("We train a Xa" stays "huấn luyện").
TERM_TOKEN = re.compile(r"(?<!\w)X[a-z](?!\w)")


def _with_term_tokens(text, items, others, translate):
    """Translates text with each item (start, end, what it becomes) as a token: glossary terms become
    their chosen Vietnamese, names come back as written. None when the model lost or invented a
    token, or dropped a number it should have copied."""
    if len(items) > 26 or TERM_TOKEN.search(text):
        return None
    pieces, cursor, tokens = [], 0, {}
    for index, (start, end, value) in enumerate(items):
        token = "X" + "abcdefghijklmnopqrstuvwxyz"[index]
        pieces += [text[cursor:start], token]
        tokens[token] = value
        cursor = end
    pieces.append(text[cursor:])
    masked = "".join(pieces)
    result = translate(masked[:1].upper() + masked[1:])
    if sorted(TERM_TOKEN.findall(result)) != sorted(tokens) or not _keeps_numbers(result, others):
        return None
    return TERM_TOKEN.sub(lambda match: tokens[match.group()], result)


def _digit_groups(text):
    return [group.lstrip("0") or "0" for group in re.findall(r"\d+", text)]


def _keeps_numbers(result, numbers):
    """Every number's digits are in the result, however written: "09:30" as "9 giờ 30", "$1,200" as
    "1.200 đô", "12.5%" as "12,5%"."""
    found = _digit_groups(result)
    for group in (group for number in numbers for group in _digit_groups(number)):
        if group not in found:
            return False
        found.remove(group)
    return True


def _keeps_names(result, names):
    return all(len(re.findall(rf"(?<!\w){re.escape(name)}(?!\w)", result)) >= names.count(name) for name in set(names))


def rewrite_outside_terms(text, rewrites, glossary=()):
    """Applies built-in (pattern, replacement) rewrites except where they touch a user's glossary term:
    the user's choice wins over the app's."""
    terms = _glossary_terms(glossary)
    for pattern, replacement in rewrites:
        def keep_terms(match, text=text):
            spans = _glossary_spans(text, terms)
            start, end = match.span()
            return match.group(0) if any(not (end <= s or start >= e) for s, e, *_ in spans) else match.expand(replacement)
        text = pattern.sub(keep_terms, text)
    return text


def _translate_subtitle(source, translate, preserve_numbers=False, glossary=()):
    text = " ".join(source.split())
    stripped = FILLER.sub("", SO_FILLER.sub("", text))
    if stripped:
        text = stripped
    text = re.sub(r"(?<!\w)'(\S.*?)'(?!\w)", lambda match: '"' + match.group(1) + '"', text)
    text = rewrite_outside_terms(text, IDIOMS, glossary)
    terms = [] if MARKER.search(text) else _glossary_spans(text, glossary)
    spans = list(name_spans(text))
    # A number the user put in the glossary ("42 = bốn mươi hai") is a term, not a number to copy.
    numbers = {(start, end) for start, end in (match.span() for match in NUMBERS.finditer(text))
               if all(end <= s or start >= e for s, e, *_ in terms)} if preserve_numbers else set()
    spans += numbers
    # A glossary term takes the place of any name or number span it overlaps.
    spans = sorted([(start, end) for start, end in spans if all(end <= s or start >= e for s, e, *_ in terms)]
                   + [(start, end) for start, end, *_ in terms])
    capitalized = text[:1].upper() + text[1:]
    if not spans or MARKER.search(text):
        return translate(capitalized)
    names = [text[start:end] for start, end in spans]
    glossed = {(start, end): vietnamese for start, end, vietnamese, _ in terms}
    # What each marker becomes: a glossary term's Vietnamese, otherwise the name as written.
    values = [glossed.get(span, name) for span, name in zip(spans, names)]
    kept_names = [name for span, name in zip(spans, names) if span not in numbers and span not in glossed]
    kept_numbers = [name for span, name in zip(spans, names) if span in numbers]
    def keeps_names(result):
        # A plain translation cannot honour a glossary term, so it only counts when there is none.
        return not terms and _keeps_names(result, kept_names) and _keeps_numbers(result, kept_numbers)

    plain = None
    if preserve_numbers and not terms:
        # The models often copy names and digits directly. Masks disturb their word order.
        plain = translate(capitalized)
        if keeps_names(plain):
            return plain
    if terms or kept_names:
        # Names (and glossary terms) ride as name-like tokens, which keep the sentence's sense better than
        # "(X1)" markers; numbers the model copies as they are.
        items = [(start, end, glossed.get((start, end), name)) for (start, end), name in zip(spans, names) if (start, end) not in numbers]
        tokened = _with_term_tokens(text, items, kept_numbers, translate)
        if tokened is not None:
            return _opening_capital(tokened, terms)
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
        return _opening_capital(MARKER.sub(lambda match: values[int(match.group(1)) - 1], result), terms)

    # The model changed a marker. Without a glossary term, the plain translation is the answer even if it
    # lost a name: translated in pieces ("she moved to", "in") a sentence comes out as noise.
    if not terms:
        return plain if plain is not None else translate(capitalized)
    # A glossary term must come out as chosen: translate the text around it and put the terms in.
    for index in range(0, len(parts), 2):
        fragment = parts[index]
        if any(character.isalpha() for character in fragment):
            prefix = fragment[:len(fragment) - len(fragment.lstrip())]
            suffix = fragment[len(fragment.rstrip()):]
            parts[index] = prefix + translate(fragment.strip()).strip() + suffix
        if index + 1 < len(parts):
            parts[index + 1] = values[index // 2]
    return _opening_capital("".join(parts), terms)


class _Pending(Exception):
    def __init__(self, text):
        super().__init__(text)
        self.text = text


def translate_many(sources, translate_batch, **options):
    """translate_subtitle for several sentences, with the model run on many texts at once: one call to
    translate_batch(list of texts) -> list of results per round. Each round takes every sentence one model
    call further (most need one; a name or term may need a second or third), so a batch of eight costs
    about the time of two single sentences instead of eight."""
    known = {}
    results = [None] * len(sources)
    waiting = list(range(len(sources)))
    while waiting:
        wanted, still = [], []
        for index in waiting:
            def translate(text):
                if text in known:
                    return known[text]
                raise _Pending(text)
            try:
                results[index] = translate_subtitle(sources[index], translate, **options)
            except _Pending as pending:
                wanted.append(pending.text)
                still.append(index)
        if wanted:
            unique = list(dict.fromkeys(wanted))
            outputs = translate_batch(unique)
            if len(outputs) != len(unique):
                raise ValueError("The model returned a different number of translations.")
            known.update(zip(unique, outputs))
        waiting = still
    return results


def _opening_capital(text, terms):
    # A lower-case glossary term that opens the sentence still starts with a capital.
    return text[:1].upper() + text[1:] if terms and text[:1].islower() else text
