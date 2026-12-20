"""Cleans Typo Hunt (real spelling fixes from Greek Wikipedia's history) and draws the Typo Test from it.

Input: typo_hunt.jsonl.gz from the typo-hunt Kaggle notebook (tools/kaggle/typo_hunt.py) and caps.json, the share of
times each lower-case word is written with a capital letter in mid-sentence in the training text.
Keeps a fix of a name (a word usually capitalised) only when it is a finger slip (missing, extra or swapped letter, or the key next to it), and drops all-capital words, accepted spelling variants (κτ/χτ, φθ/φτ, σθ/στ, σχ/σκ,
χθ/χτ, ευ/εύ only in old forms), and keeps at most 3 copies of the same fix. Labels each fix with what went wrong
(accent, missing letter, extra letter, swapped letters, neighbouring key, sound-alike vowel, other).
Articles are split by a hash of their title: 10% Typo Test, 10% dev, the rest training; names only go to training. Dev and test keep one row per
fix and only rows with a plain sentence whose other Greek words are all common words, written the usual way (see accented); their sentences are also written as held-out fingerprints, so later training
text can drop them.

Usage: python tools/clean_typo_hunt.py typo_hunt.jsonl.gz caps.json words_el.tsv
(words_el.tsv: Greek word counts from the clean training text, lower case; the dataset greek-ai-flow-words.)
Writes data/typo/typo_train.jsonl, data/sets/dev_typo.jsonl, data/sets/test_typo.jsonl,
data/typo/heldout_typo_md5.txt and data/typo/stats.json.
"""
import collections, gzip, hashlib, json, re, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT))
from gaf.keyboard import ENGLISH, GREEK, keys_for
from gaf.typos import strip, what   # the same kinds as the Typo Machine
rows = [json.loads(l) for l in gzip.open(sys.argv[1], "rt", encoding="utf-8")]
caps = json.load(open(sys.argv[2], encoding="utf-8"))
COUNT = {w: int(n) for w, n in (l.rstrip("\n").split("\t") for l in open(sys.argv[3], encoding="utf-8"))}
COMMON = {w for w, n in COUNT.items() if n >= 20}
BEST = collections.Counter()                     # spelling without accents -> count of its most common written form
for w, n in COUNT.items():
    BEST[strip(w)] = max(BEST[strip(w)], n)
GREEK_WORD = re.compile(r"[α-ωάέήίόύώϊϋΐΰςΑ-ΩΆΈΉΊΌΎΏΪΫ]+")

SLIPS = {"missing letter", "extra letter", "swapped letters", "neighbouring key"}   # finger slips
VARIANTS = [("κτ", "χτ"), ("φθ", "φτ"), ("σθ", "στ"), ("σχ", "σκ"), ("χθ", "χτ")]   # accepted variants


def variant(wrong, right):
    w, r = strip(wrong.lower()), strip(right.lower())
    for a, b in VARIANTS:
        if w.replace(a, b) == r.replace(a, b) and w != r: return True
    return False




def typable(s):
    """Every word can be typed on the Greek or the English keyboard (as the other test sets require)."""
    return all(keys_for(t, GREEK) is not None or keys_for(t, ENGLISH) is not None for t in s.split(" "))


def plain(s):
    return s and typable(s) and not s.lstrip().startswith(("*", "#", ":", ";", "!")) and ":" not in s[:40] and len(s.split()) >= 4


SYLLABLE = re.compile(r"αι|ει|οι|ου|υι|αυ|ευ|ηυ|[αεηιουω]")


def accented(w):
    """The word carries its accent the usual way: among the ways of writing it (with the accent on any letter, or
    none), it is at least 5% as common as the most common one. So «από» and «για» pass, while «απο» and «γιά» do not.
    Words of one syllable (πού / που) and words in capitals need no check."""
    l = w.lower()
    if w.isupper() or len(SYLLABLE.findall(strip(l))) < 2:
        return True
    return COUNT.get(l, 0) >= 0.05 * BEST[strip(l)]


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
