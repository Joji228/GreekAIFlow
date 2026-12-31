"""Train/dev/test split of the corpora, and the test sets.

Every source line (a Wikipedia paragraph, or a short run of subtitle lines) goes to one split by a
hash of its text:
  bucket 0-1 -> test, 2-3 -> dev, 4-99 -> train.
This does not keep every test sentence out of training: prepare.py cuts long lines before they are hashed,
and short phrases repeat across lines. 4-21% of each test set was found in the keyboard model's training text.

Test sets are JSON lines: {"id", "set", "source", "text", "start", "input"?}.
  text   what the person means to write (and what should end up on screen)
  start  the keyboard layout that is on when they start typing ("en" or "el")
  input  for Greeklish sets: what they type
Each word is typed on the keys of its own language (Greek words on Greek keys, the rest on English keys),
as someone who knows what they want to write but not which keyboard is on.

Usage: python3 -m gaf.data [n_per_set]
"""
import hashlib, json, random, re, sys
from pathlib import Path
from .keyboard import keys_for, ENGLISH, GREEK
from .greeklish import Person

ROOT = Path(__file__).resolve().parent.parent
TEXT = ROOT / "data" / "text"
SETS = ROOT / "data" / "sets"
SOURCES = {"el": ["subs_el", "wiki_el"], "en": ["subs_en", "wiki_en"]}

def bucket(line):
    return int.from_bytes(hashlib.md5(line.encode("utf-8")).digest()[:4], "little") % 100

def split_of(line):
    b = bucket(line)
    return "test" if b < 2 else "dev" if b < 4 else "train"

SENT_END = re.compile(r"(?<=[.!?;…])\s+(?=[\"'(«]?[A-ZΑ-ΩΆ-Ώ])")
GREEK_LETTER = re.compile(r"[Ͱ-Ͽἀ-῿]")
LATIN_LETTER = re.compile(r"[A-Za-z]")

def sentences(line):
    for s in SENT_END.split(line.strip()):
        s = s.strip()
        words = s.split(" ")
        if 3 <= len(words) <= 20 and len(s) <= 160 and s[0].isupper() and s[-1] in ".!?;…":
            yield s

def token_language(token):
    g, l = bool(GREEK_LETTER.search(token)), bool(LATIN_LETTER.search(token))
    if g and l:
        return None
    return GREEK if g else ENGLISH if l else "any"

def typeable(sentence):
    """Each word typeable on the keyboard of its language; returns the words' languages or None."""
    langs = []
    for token in sentence.split(" "):
        lang = token_language(token)
        if lang is None:
            return None
        layout = GREEK if lang == "any" else lang
        if keys_for(token, layout) is None and keys_for(token, ENGLISH) is None:
            return None
        if lang != "any" and keys_for(token, lang) is None:
            return None
        langs.append(lang)
    return langs

def kind(sentence, language):
    """'pure' (only that language's letters), 'mixed' (Greek with some Latin words), or None."""
    langs = typeable(sentence)
    if langs is None:
        return None
    n_el, n_en = langs.count(GREEK), langs.count(ENGLISH)
    if language == "el":
        if n_en == 0 and n_el >= 3:
            return "pure"
        if 1 <= n_en <= n_el // 2 and n_el >= 3:
            return "mixed"
        return None
    if n_el == 0 and n_en >= 3 and sentence.isascii():
        return "pure"
    return None

def collect(split, language, want_per_source, rng):
    """Sentences of one split: {(source, kind): [sentence, ...]}."""
    found = {}
    for source in SOURCES[language]:
        path = TEXT / f"{source}.txt"
        if not path.exists():
            print(f"  (missing {path.name})")
            continue
        with open(path, encoding="utf-8") as f:
            for line in f:
                if split_of(line.rstrip("\n")) != split:
                    continue
                for s in sentences(line):
                    k = kind(s, language)
                    if k is None:
                        continue
                    bucket_list = found.setdefault((source, k), [])
                    if len(bucket_list) < want_per_source * 4:
                        bucket_list.append(s)
                if all(len(found.get((source, k), [])) >= want_per_source * 4 for k in ("pure",)) and \
                        (language == "en" or len(found.get((source, "mixed"), [])) >= want_per_source * 4):
                    break
    for v in found.values():
        rng.shuffle(v)
    return found

def take(found, k, n, rng, subs_share=0.7):
    """n sentences of kind k, 70% from subtitles (everyday speech), 30% from Wikipedia."""
    subs = [("subs", s) for (src, kk), v in found.items() if kk == k and src.startswith("subs") for s in v]
    wiki = [("wiki", s) for (src, kk), v in found.items() if kk == k and src.startswith("wiki") for s in v]
    n_subs = min(len(subs), round(n * subs_share)) if wiki else min(len(subs), n)
    out = subs[:n_subs] + wiki[:n - n_subs]
    rng.shuffle(out)
    return out

def build(split, n):
    rng = random.Random(f"greek-ai-flow-{split}")
    el = collect(split, "el", n, rng)
    en = collect(split, "en", n, rng)
    SETS.mkdir(parents=True, exist_ok=True)
    sets = {
        "el_on_en": [(src, s, ENGLISH) for src, s in take(el, "pure", n, rng)],
        "en_on_el": [(src, s, GREEK) for src, s in take(en, "pure", n, rng)],
        "el_ok": [(src, s, GREEK) for src, s in take(el, "pure", n, rng)[::-1]],
        "en_ok": [(src, s, ENGLISH) for src, s in take(en, "pure", n, rng)[::-1]],
        "mixed": [(src, s, rng.choice([ENGLISH, GREEK])) for src, s in take(el, "mixed", n, rng)],
    }
    for name, items in sets.items():
        with open(SETS / f"{split}_{name}.jsonl", "w", encoding="utf-8") as out:
            for i, (src, s, start) in enumerate(items):
                out.write(json.dumps({"id": f"{split}-{name}-{i}", "set": name, "source": src, "text": s, "start": start}, ensure_ascii=False) + "\n")
        print(f"{split}_{name}: {len(items)}")
    # Greeklish: pure Greek and mixed sentences, each written by a different person.
    items = take(el, "pure", n, random.Random(f"gl-{split}")) + take(el, "mixed", n // 4, random.Random(f"glm-{split}"))
    with open(SETS / f"{split}_greeklish.jsonl", "w", encoding="utf-8") as out:
        for i, (src, s) in enumerate(items):
            typed = Person(rng).write(s)
            out.write(json.dumps({"id": f"{split}-greeklish-{i}", "set": "greeklish", "source": src, "text": s, "start": ENGLISH, "input": typed}, ensure_ascii=False) + "\n")
    print(f"{split}_greeklish: {len(items)}")

if __name__ == "__main__":
    n = int(sys.argv[1]) if len(sys.argv) > 1 else 2000
    for split in ("dev", "test"):
        build(split, n)

def build_spelling(split, n):
    """spell_fix: clean Wikipedia sentences with 1-2 misspelled words, typed on the Greek keyboard;
    the fix should restore them. spell_ok: clean sentences that must be left alone."""
    from .spelling import corrupt_sentence
    rng = random.Random(f"spelling-{split}")
    el = collect(split, "el", n * 2, rng)
    wiki = [s for (src, k), v in el.items() if src == "wiki_el" and k == "pure" for s in v]
    rng.shuffle(wiki)
    fix, ok = [], []
    for s in wiki:
        if len(fix) < n:
            bad = corrupt_sentence(s, rng)
            if bad and keys_for(bad.replace(" ", ""), GREEK) is not None:
                fix.append((s, bad))
                continue
        if len(ok) < n:
            ok.append(s)
        if len(fix) >= n and len(ok) >= n:
            break
    with open(SETS / f"{split}_spell_fix.jsonl", "w", encoding="utf-8") as out:
        for i, (s, bad) in enumerate(fix):
            out.write(json.dumps({"id": f"{split}-spell_fix-{i}", "set": "spell_fix", "source": "wiki", "text": s, "typed": bad, "start": GREEK}, ensure_ascii=False) + "\n")
    with open(SETS / f"{split}_spell_ok.jsonl", "w", encoding="utf-8") as out:
        for i, s in enumerate(ok):
            out.write(json.dumps({"id": f"{split}-spell_ok-{i}", "set": "spell_ok", "source": "wiki", "text": s, "start": GREEK}, ensure_ascii=False) + "\n")
    print(f"{split}_spell_fix: {len(fix)}, {split}_spell_ok: {len(ok)}")
