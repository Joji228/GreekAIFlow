"""Cleans Typo Hunt (real spelling fixes from Greek Wikipedia's history) and draws the Typo Test from it.

Input: typo_hunt.jsonl.gz from the typo-hunt Kaggle notebook (tools/kaggle/typo_hunt.py) and caps.json, the share of
times each lower-case word is written with a capital letter in mid-sentence in the training text.
Keeps a fix of a name (a word usually capitalised) only when it is a finger slip (missing, extra or swapped letter, or the key next to it), and drops all-capital words, accepted spelling variants (κτ/χτ, φθ/φτ, σθ/στ, σχ/σκ,
χθ/χτ, ευ/εύ only in old forms), and keeps at most 3 copies of the same fix. Labels each fix with what went wrong
(accent, missing letter, extra letter, swapped letters, neighbouring key, sound-alike vowel, other).
Articles are split by a hash of their title: 10% Typo Test, 10% dev, the rest training; names only go to training. Dev and test keep one row per
fix and only rows with a plain sentence whose other Greek words are all common, correctly written words; their sentences are also written as held-out fingerprints, so later training
text can drop them.

Usage: python tools/clean_typo_hunt.py typo_hunt.jsonl.gz caps.json words_el.tsv
(words_el.tsv: Greek word counts from the clean training text, lower case; the dataset greek-ai-flow-words.)
Writes data/typo/typo_train.jsonl, data/sets/dev_typo.jsonl, data/sets/test_typo.jsonl,
data/typo/heldout_typo_md5.txt and data/typo/stats.json.
"""
import collections, gzip, hashlib, json, re, sys, unicodedata
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
rows = [json.loads(l) for l in gzip.open(sys.argv[1], "rt", encoding="utf-8")]
caps = json.load(open(sys.argv[2], encoding="utf-8"))
COMMON = {w for w, n in (l.rstrip("\n").split("\t") for l in open(sys.argv[3], encoding="utf-8")) if int(n) >= 20}
GREEK_WORD = re.compile(r"[α-ωάέήίόύώϊϋΐΰςΑ-ΩΆΈΉΊΌΎΏΪΫ]+")

# Greek keyboard: the Greek letter on each key of the standard layout, by row (QWERTY positions)
ROWS = [";ςερτυθιοπ", "ασδφγηξκλ", "ζχψωβνμ"]
POS = {c: (r, i) for r, row in enumerate(ROWS) for i, c in enumerate(row)}
OFFSET = [0, 0.25, 0.75]   # how far each row is shifted right on a real keyboard
SOUND = [("αι", "ε"), ("ει", "ι"), ("οι", "ι"), ("υι", "ι"), ("η", "ι"), ("υ", "ι"), ("ω", "ο")]   # vowels that sound the same


def sound(w):
    for a, b in SOUND: w = w.replace(a, b)
    return w
SLIPS = {"missing letter", "extra letter", "swapped letters", "neighbouring key"}
VARIANTS = [("κτ", "χτ"), ("φθ", "φτ"), ("σθ", "στ"), ("σχ", "σκ"), ("χθ", "χτ")]


def strip(s):
    return unicodedata.normalize("NFC", "".join(c for c in unicodedata.normalize("NFD", s) if c not in "\u0301\u0308"))


def base(c):
    return strip(c).replace("ς", "σ")


def neighbours(a, b):
    a, b = base(a), base(b)
    if a not in POS or b not in POS: return False
    (r1, c1), (r2, c2) = POS[a], POS[b]
    return a != b and abs(r1 - r2) <= 1 and abs((c1 + OFFSET[r1]) - (c2 + OFFSET[r2])) <= 1.0


def what(wrong, right):
    """What went wrong, from the typist's side."""
    w, r = wrong.lower(), right.lower()
    if strip(w) == strip(r): return "accent"
    w, r = strip(w), strip(r)   # an accent slip on top of a letter slip counts as the letter slip
    if sound(w) == sound(r): return "sound-alike vowel"
    if len(w) == len(r) - 1:
        for i in range(len(r)):
            if r[:i] + r[i + 1:] == w: return "missing letter"
    if len(w) == len(r) + 1:
        for i in range(len(w)):
            if w[:i] + w[i + 1:] == r: return "doubled letter" if (i > 0 and w[i] == w[i - 1]) or (i + 1 < len(w) and w[i] == w[i + 1]) else "extra letter"
    if len(w) == len(r):
        d = [i for i in range(len(w)) if w[i] != r[i]]
        if len(d) == 2 and d[1] == d[0] + 1 and w[d[0]] == r[d[1]] and w[d[1]] == r[d[0]]: return "swapped letters"
        if len(d) == 1:
            a, b = w[d[0]], r[d[0]]
            if neighbours(a, b): return "neighbouring key"
            return "other letter"
    return "other"


def variant(wrong, right):
    w, r = strip(wrong.lower()), strip(right.lower())
    for a, b in VARIANTS:
        if w.replace(a, b) == r.replace(a, b) and w != r: return True
    return False


sys.path.insert(0, str(ROOT))
from gaf.keyboard import ENGLISH, GREEK, keys_for


def typable(s):
    """Every word can be typed on the Greek or the English keyboard (as the other test sets require)."""
    return all(keys_for(t, GREEK) is not None or keys_for(t, ENGLISH) is not None for t in s.split(" "))


def plain(s):
    return s and typable(s) and not s.lstrip().startswith(("*", "#", ":", ";", "!")) and ":" not in s[:40] and len(s.split()) >= 4


SYLLABLE = re.compile(r"αι|ει|οι|ου|υι|αυ|ευ|ηυ|[αεηιουω]")


def accented(w):
    """Greek words of more than one syllable carry an accent (written in capitals they need not)."""
    l = strip(w.lower())
    return w.isupper() or len(SYLLABLE.findall(l)) < 2 or l != w.lower()


def clean_rest(s, wrong, right):
    """Every other Greek word in the sentence is a common, correctly written word, and there are no code-like tokens,
    so a test case has exactly one mistake: the one that was fixed. No Latin letters: the Typo Test is about spelling."""
    if re.search(r"[_\d{}<>=/\\@#A-Za-z]", s): return False   # spelling only: English belongs to the keyboard tests
    words = GREEK_WORD.findall(s)
    return all((w.lower() in COMMON or w[0].isupper()) and accented(w) or w == right for w in words)


def key(s):
    return hashlib.md5(re.sub(r"\s+", " ", s.strip().lower()).encode()).hexdigest()[:16]


drop = collections.Counter(); kept = []; seen = collections.Counter()
for r in rows:
    w, t = r["wrong"], r["right"]
    lr = t.lower()
    if w.isupper() or t.isupper(): drop["all capitals"] += 1; continue
    name = caps.get(lr, 1.0 if t[0].isupper() else 0.0) > 0.5
    kind = what(w, t)
    # names: only clear finger slips, and only for training (a foreign name has more than one accepted spelling)
    if name and kind not in SLIPS: drop["name, not a finger slip"] += 1; continue
    if variant(w, t): drop["accepted variant"] += 1; continue
    pair = (w, t)
    seen[pair] += 1
    if seen[pair] > 3: drop["same fix more than 3 times"] += 1; continue
    r["what"] = kind; r["name"] = name
    if not (plain(r.get("sentence")) and r.get("typed") and w in r["typed"]):
        r.pop("sentence", None); r.pop("typed", None)
    b = int(hashlib.md5(r["title"].encode()).hexdigest()[:8], 16) % 100
    r["split"] = "train" if name else "test" if b < 10 else "dev" if b < 20 else "train"
    kept.append(r)

out = ROOT / "data" / "typo"; out.mkdir(parents=True, exist_ok=True)
sets = ROOT / "data" / "sets"
with open(out / "typo_train.jsonl", "w", encoding="utf-8") as f:
    for r in kept:
        if r["split"] == "train": f.write(json.dumps(r, ensure_ascii=False) + "\n")
held = []
for split in ("dev", "test"):
    done = set(); n = 0
    with open(sets / f"{split}_typo.jsonl", "w", encoding="utf-8") as f:
        for r in kept:
            if r["split"] != split or "typed" not in r or (r["wrong"], r["right"]) in done: continue
            if not clean_rest(r["sentence"], r["wrong"], r["right"]): continue
            done.add((r["wrong"], r["right"]))
            f.write(json.dumps({"id": f"{split}-typo-{n}", "text": r["sentence"], "typed": r["typed"], "start": "el",
                                "wrong": r["wrong"], "right": r["right"], "what": r["what"]}, ensure_ascii=False) + "\n")
            held.append(key(r["sentence"])); n += 1
    print(split, n, "sentences")
(out / "heldout_typo_md5.txt").write_text("\n".join(held) + "\n")
st = {"rows": len(rows), "kept": len(kept), "dropped": dict(drop),
      "what": dict(collections.Counter(r["what"] for r in kept).most_common()),
      "split": dict(collections.Counter(r["split"] for r in kept)),
      "with_sentence": sum("typed" in r for r in kept)}
json.dump(st, open(out / "stats.json", "w"), ensure_ascii=False, indent=1)
print(json.dumps(st, ensure_ascii=False, indent=1))
