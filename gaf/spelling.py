"""Greek spelling and accent mistakes: making them (for test sets) and listing the fixes of a word (for the engine).

Greek spells some sounds several ways: [i] is ι, η, υ, ει, οι or υι; [o] is ο or ω; [e] is ε or αι.
And every word of two or more syllables has one accent, on one vowel. The usual mistakes are a missing
accent, an accent on the wrong vowel, and the wrong spelling of one of those sounds.
"""
import random
import unicodedata

PLAIN = {"ά": "α", "έ": "ε", "ή": "η", "ί": "ι", "ό": "ο", "ύ": "υ", "ώ": "ω", "ΐ": "ϊ", "ΰ": "ϋ"}
TONOS = {v: k for k, v in PLAIN.items() if k not in "ΐΰ"}
DIGRAPHS = ["ει", "οι", "υι", "αι", "ου", "αυ", "ευ"]
SOUNDS = [["ι", "η", "υ", "ει", "οι"], ["ο", "ω"], ["ε", "αι"]]
SIBLINGS = {s: [t for t in group if t != s] for group in SOUNDS for s in group}

def plain(word):
    return "".join(PLAIN.get(c, c) for c in word)

def groups(word):
    """Splits a lower-case unaccented word into (start, end) spans of its vowels (digraphs as one)."""
    spans, i = [], 0
    while i < len(word):
        two = word[i:i + 2]
        if two in DIGRAPHS:
            spans.append((i, i + 2))
            i += 2
        elif word[i] in "αεηιουω":
            spans.append((i, i + 1))
            i += 1
        else:
            i += 1
    return spans

def with_accent(word, span):
    """Accent on the vowel group: on its last letter for a digraph (ού, εί), else on the vowel."""
    a, b = span
    i = b - 1
    if word[i] not in TONOS:
        return None
    return word[:i] + TONOS[word[i]] + word[i + 1:]

def accent_variants(word):
    """The word without an accent, and with it on each vowel group."""
    out = [word]
    for span in groups(word):
        w = with_accent(word, span)
        if w:
            out.append(w)
    return out

def spelling_variants(word):
    """The word, and the word with one vowel sound spelled another way."""
    out = [word]
    for a, b in groups(word):
        for s in SIBLINGS.get(word[a:b], []):
            out.append(word[:a] + s + word[b:])
    # A single vowel inside a digraph's place: "ει" → "ι" handled above; "ι" → "ει" too.
    return list(dict.fromkeys(out))

def match_case(model, word):
    if model[:1].isupper():
        return word[:1].upper() + word[1:]
    return word

def candidates(word):
    """Fixes to consider for a Greek word as typed (the word itself first). Empty if not a word to touch."""
    if len(word) < 2 or not all("Ͱ" <= c <= "Ͽ" for c in word) or (word.isupper() and len(word) > 1):
        return []
    low = word.lower()
    base = plain(low)
    if any(c in "ϊϋ" for c in base):
        return []   # rare letters: leave alone
    final_sigma = base.endswith("ς")
    out = [word]
    for spelled in spelling_variants(base):
        for accented in accent_variants(spelled):
            cand = match_case(word, accented)
            if final_sigma and not cand.endswith("ς"):
                continue
            out.append(cand)
    return list(dict.fromkeys(out))

def fix_kind(typed, cand):
    """accent_add: the word was typed without an accent; accent_move: the accent goes elsewhere;
    letters: a vowel sound is spelled another way. accent_add_mono: an accent on a one-syllable word."""
    if plain(typed.lower()) != plain(cand.lower()):
        return "letters"
    if plain(typed) != typed:
        return "accent_move"
    return "accent_add_mono" if len(groups(plain(typed.lower()))) < 2 else "accent_add"

def sentence_start(prev):
    """Whether the word after `prev` (the token before it, "" if none) starts a sentence."""
    return prev == "" or prev.endswith((".", "!", ";", "?", ":", "…", "»", "\"", "\n"))

def choose(typed, cands, scores, at_start, cfg):
    """The spelling to leave on screen: cands[0] is the word as typed, scores the model's log-probabilities.
    A fix must beat the word as typed by its kind's margin (cfg.spell_*), more for a probable name; of the fixes
    that do, the one that beats its margin by most wins. One-syllable words never get an accent added: on the dev
    split that was never the right fix."""
    extra = cfg.spell_name_extra if typed[:1].isupper() and not at_start else 0.0
    margins = {"accent_add": cfg.spell_accent_add, "accent_move": cfg.spell_accent_move,
               "letters": cfg.spell_letters, "accent_add_mono": float("inf")}
    best, best_over = typed, 0.0
    for c, sc in zip(cands[1:], scores[1:]):
        over = sc - scores[0] - margins[fix_kind(typed, c)] - extra
        if over > best_over:
            best, best_over = c, over
    return best

def corrupt_word(word, rng):
    """One realistic mistake in a Greek word, or None if none fits."""
    low = word.lower()
    base = plain(low)
    accented = base != low
    kinds = (["drop"] * 5 if accented else []) + ["sound"] * 4 + (["move"] * 2 if accented else [])
    rng.shuffle(kinds)
    for kind in kinds:
        if kind == "drop":
            new = base
        elif kind == "sound":
            options = [v for v in spelling_variants(base)[1:]]
            if not options:
                continue
            new = rng.choice(options)
            # Keep the accent where it was if it still fits; else no accent.
            acc_pos = [i for i, c in enumerate(low) if c in PLAIN]
            if acc_pos and len(new) == len(base):
                i = acc_pos[0]
                new = new[:i] + TONOS.get(new[i], new[i]) + new[i + 1:]
        else:
            spans = groups(base)
            here = [s for s in spans if any(low[k] in PLAIN for k in range(*s))]
            others = [s for s in spans if s not in here]
            if not others:
                continue
            new = with_accent(base, rng.choice(others)) or base
        new = match_case(word, new)
        if new != word and word in candidates(new):
            return new
    return None

def corrupt_sentence(sentence, rng, n_words=None):
    """The sentence with 1-2 of its words misspelled (None if no word can be)."""
    tokens = sentence.split(" ")
    spots = []
    for i, t in enumerate(tokens):
        core = t.strip(".,!;:?\"'()…-")
        if len(core) >= 3 and all("Ͱ" <= c <= "Ͽ" for c in core) and not core.isupper():
            spots.append(i)
    if not spots:
        return None
    rng.shuffle(spots)
    k = n_words or (1 if rng.random() < 0.7 else 2)
    done = 0
    for i in spots:
        t = tokens[i]
        core = t.strip(".,!;:?\"'()…-")
        new = corrupt_word(core, rng)
        if new:
            tokens[i] = t.replace(core, new, 1)
            done += 1
            if done == k:
                break
    return " ".join(tokens) if done else None
