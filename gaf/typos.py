"""The Typo Machine: realistic Greek typing mistakes for training, learned from real ones.

Typo Hunt (tools/kaggle/typo_hunt.py, cleaned by tools/clean_typo_hunt.py) collected tens of thousands of typos that
people made and fixed on Greek Wikipedia. `learn` counts how they happen (which kind, which letters, where in the
word) into a small profile (gaf/typo_profile.json); `TypoMachine` uses the profile to spoil correct words and
sentences the same way. `what` names the kind of a typo, from the typist's side.
"""
import collections
import json
import random
import re
import unicodedata
from pathlib import Path

PROFILE = Path(__file__).with_name("typo_profile.json")

# The Greek keyboard: the letter on each key of the standard layout, by row (QWERTY positions).
ROWS = [";ςερτυθιοπ", "ασδφγηξκλ", "ζχψωβνμ"]
OFFSET = [0, 0.25, 0.75]   # how far each row is shifted right on a real keyboard
POS = {c: (r, i) for r, row in enumerate(ROWS) for i, c in enumerate(row)}
LETTERS = "αβγδεζηθικλμνξοπρστυφχψω"
VOWELS = "αεηιουω"
SOUND = [("αι", "ε"), ("ει", "ι"), ("οι", "ι"), ("υι", "ι"), ("η", "ι"), ("υ", "ι"), ("ω", "ο")]   # sound the same
# Ways to write one vowel sound as another (both directions), for spoiling.
SPELLINGS = [("ι", "η"), ("ι", "υ"), ("η", "υ"), ("ι", "ει"), ("η", "ει"), ("ι", "οι"), ("η", "οι"), ("ει", "οι"),
             ("ο", "ω"), ("ε", "αι")]
REWRITES = [(a, b) for a, b in SPELLINGS] + [(b, a) for a, b in SPELLINGS]
TONOS = {"α": "ά", "ε": "έ", "η": "ή", "ι": "ί", "ο": "ό", "υ": "ύ", "ω": "ώ"}
DIGRAPHS = ["ει", "οι", "υι", "αι", "ου", "αυ", "ευ", "ηυ"]
KINDS = ["accent", "sound-alike vowel", "missing letter", "extra letter", "doubled letter", "neighbouring key",
         "swapped letters", "other letter", "two slips"]
GREEK_WORD = re.compile(r"[α-ωάέήίόύώϊϋΐΰςΑ-ΩΆΈΉΊΌΎΏΪΫ]+")
SLIPS = ["missing letter", "extra letter", "doubled letter", "neighbouring key", "swapped letters", "other letter"]


def strip(s):
    """Without accents or diaeresis."""
    return unicodedata.normalize("NFC", "".join(c for c in unicodedata.normalize("NFD", s) if c not in "\u0301\u0308"))


def base(c):
    return strip(c).replace("ς", "σ")


def neighbours(a, b):
    """Two different keys next to each other on the Greek keyboard."""
    a, b = base(a), base(b)
    if a not in POS or b not in POS or a == b: return False
    (r1, c1), (r2, c2) = POS[a], POS[b]
    return abs(r1 - r2) <= 1 and abs((c1 + OFFSET[r1]) - (c2 + OFFSET[r2])) <= 1.0


NEAR = {c: [d for d in LETTERS + "ς" if neighbours(c, d)] for c in LETTERS + "ς"}


def sound(w):
    for a, b in SOUND: w = w.replace(a, b)
    return w


def what(wrong, right):
    """The kind of a typo, from the typist's side (one of KINDS, or "other" for two or more slips)."""
    w, r = wrong.lower(), right.lower()
    if strip(w) == strip(r): return "accent"
    w, r = strip(w), strip(r)   # an accent slip on top of a letter slip counts as the letter slip
    if sound(w) == sound(r): return "sound-alike vowel"
    if len(w) == len(r) - 1:
        for i in range(len(r)):
            if r[:i] + r[i + 1:] == w: return "missing letter"
    if len(w) == len(r) + 1:
        for i in range(len(w)):
            if w[:i] + w[i + 1:] == r:
                return "doubled letter" if (i > 0 and w[i] == w[i - 1]) or (i + 1 < len(w) and w[i] == w[i + 1]) else "extra letter"
    if len(w) == len(r):
        d = [i for i in range(len(w)) if w[i] != r[i]]
        if len(d) == 2 and d[1] == d[0] + 1 and w[d[0]] == r[d[1]] and w[d[1]] == r[d[0]]: return "swapped letters"
        if len(d) == 1: return "neighbouring key" if neighbours(w[d[0]], r[d[0]]) else "other letter"
    return "other"


def accents(w):
    return [i for i, c in enumerate(w) if strip(c) != c]


def where(i, n):
    """Where in a word of n letters position i is: 0 first, 1 middle, 2 last."""
    return 0 if i == 0 else 2 if i == n - 1 else 1


# ---------------------------------------------------------------- learning the profile from real typos

def learn(rows):
    """Counts how real typos happen. rows: dicts with "wrong" and "right" (typo_train.jsonl)."""
    C = collections.defaultdict(collections.Counter)
    for r in rows:
        w, t = r["wrong"].lower(), r["right"].lower()
        k = what(w, t)
        if k == "other": k = "two slips"
        C["kind"][k] += 1
        sw, st = strip(w), strip(t)
        if k != "accent":
            C["accent lost"][f"{k}|{bool(accents(t)) and not accents(w)}"] += 1
        if k == "accent":
            a, b = accents(w), accents(t)
            C["accent how"]["dropped" if b and not a else "added" if a and not b else "moved" if a and b else "other"] += 1
        elif k == "sound-alike vowel":
            for x, y in REWRITES:
                hit = any(st[:i] + y + st[i + len(x):] == sw for i in range(len(st)) if st.startswith(x, i))
                if hit: C["rewrite"][f"{x}>{y}"] += 1; break
        elif k == "missing letter":
            for i in range(len(st)):
                if st[:i] + st[i + 1:] == sw:
                    C["missing letter"][st[i]] += 1; C["missing letter where"][where(i, len(st))] += 1
                    C["missing from double"][str(i + 1 < len(st) and st[i + 1] == st[i] or i > 0 and st[i - 1] == st[i])] += 1
                    break
        elif k in ("extra letter", "doubled letter"):
            for i in range(len(sw)):
                if sw[:i] + sw[i + 1:] == st:
                    c = sw[i]; nb = [sw[j] for j in (i - 1, i + 1) if 0 <= j < len(sw)]
                    if k == "extra letter":
                        C["extra how"]["key next to a neighbour letter" if any(neighbours(c, x) for x in nb) else "other letter"] += 1
                        C["extra letter"][c] += 1
                    else:
                        C["doubled letter"][c] += 1
                    C[f"{k} where"][where(i, len(sw))] += 1
                    break
        elif k in ("neighbouring key", "other letter"):
            i = next(i for i in range(len(sw)) if sw[i] != st[i])
            C[k][f"{st[i]}>{sw[i]}"] += 1; C[f"{k} where"][where(i, len(st))] += 1
        elif k == "swapped letters":
            i = next(i for i in range(len(sw)) if sw[i] != st[i])
            C["swapped letters where"][where(i, len(st) - 1)] += 1
    return {k: dict(v.most_common()) for k, v in C.items()}


# ---------------------------------------------------------------- the machine

def pick(rng, counts, keys=None):
    """A key of counts, at random in proportion to its count (only among keys, if given)."""
    items = [(k, v) for k, v in counts.items() if keys is None or k in keys]
    if not items: return None
    x = rng.random() * sum(v for _, v in items)
    for k, v in items:
        x -= v
        if x <= 0: return k
    return items[-1][0]


class TypoMachine:
    """Spoils Greek words and sentences the way people really mistype them."""

    def __init__(self, profile=None, seed=None):
        self.p = profile or json.loads(PROFILE.read_text(encoding="utf-8"))
        self.rng = random.Random(seed)

    def spot(self, n, kind):
        """A position in a word of n letters, first/middle/last as often as in real typos of this kind."""
        w = pick(self.rng, self.p.get(f"{kind} where", {"1": 1}))
        w = int(w)
        if n <= 2 or w == 0: return 0 if w == 0 or n == 1 else n - 1
        return n - 1 if w == 2 else self.rng.randrange(1, n - 1)

    def slip(self, w, kind):
        """One slip of this kind in the lower-case word w, or None if it does not fit."""
        rng, p = self.rng, self.p
        s = strip(w); n = len(w)
        if kind == "accent":
            how = pick(rng, p["accent how"])
            acc = accents(w)
            if how == "dropped" and acc: return s
            groups = [i for i in range(n) if s[i] in VOWELS and not (i + 1 < n and s[i:i + 2] in DIGRAPHS)]
            if how == "moved" and acc and len(groups) > 1:
                i = rng.choice([g for g in groups if g not in acc] or groups)
                return s[:i] + TONOS.get(s[i], s[i]) + s[i + 1:]
            if how == "added" and not acc and groups:
                i = rng.choice(groups)
                return w[:i] + TONOS.get(w[i], w[i]) + w[i + 1:]
            return s if acc else None
        if kind == "sound-alike vowel":
            options = [(x, y, i) for x, y in REWRITES for i in range(n) if s.startswith(x, i)]
            if not options: return None
            weights = p["rewrite"]
            x, y = pick(rng, {f"{a}>{b}": weights.get(f"{a}>{b}", 1) for a, b, _ in options}).split(">")
            i = rng.choice([i for a, b, i in options if a == x and b == y])
            seg = w[i:i + len(x)]
            if strip(seg) != seg and y[-1] in TONOS: y = y[:-1] + TONOS[y[-1]]   # the accent stays on this sound
            return w[:i] + y + w[i + len(x):]
        if kind == "missing letter":
            if n < 3: return None
            i = self.spot(n, kind)
            return w[:i] + w[i + 1:]
        if kind == "doubled letter":
            i = self.spot(n, kind)
            c = w[i]
            return w[:i] + c + w[i:] if strip(c) in LETTERS else None
        if kind == "extra letter":
            i = self.spot(n + 1, kind)
            nb = [w[j] for j in (i - 1, i) if 0 <= j < n]
            if pick(rng, p["extra how"]) == "key next to a neighbour letter" and nb:
                near = NEAR.get(base(rng.choice(nb)), [])
                c = rng.choice(near) if near else None
            else:
                c = pick(rng, p["extra letter"])
            return w[:i] + c + w[i:] if c else None
        if kind in ("neighbouring key", "other letter"):
            i = self.spot(n, kind)
            here = base(w[i])
            if kind == "neighbouring key":
                near = [d for d in NEAR.get(here, []) if d != "ς" or i == n - 1]
                if not near: return None
                weights = {d: p[kind].get(f"{here}>{d}", 1) for d in near}
                c = pick(rng, weights)
            else:
                pairs = {k: v for k, v in p[kind].items() if k.startswith(here + ">")}
                c = pick(rng, pairs).split(">")[1] if pairs else rng.choice([d for d in LETTERS if d != here])
            return w[:i] + c + w[i + 1:]
        if kind == "swapped letters":
            if n < 3: return None
            i = min(self.spot(n - 1, "swapped letters"), n - 2)
            if w[i] == w[i + 1]: return None
            return w[:i] + w[i + 1] + w[i] + w[i + 2:]
        return None

    def word(self, word, kind=None):
        """(spoiled word, kind), or (None, None) when nothing fits. Keeps a capital first letter."""
        if not GREEK_WORD.fullmatch(word or "") or word.isupper() and len(word) > 1:
            return None, None
        cap = word[0].isupper(); w = word.lower()
        for _ in range(8):
            k = kind or pick(self.rng, self.p["kind"])
            if k == "two slips":
                a, b = self.rng.sample(SLIPS, 2)
                out = self.slip(w, a)
                out = self.slip(out, b) if out else None
            else:
                out = self.slip(w, k)
                # a letter slip often loses the accent too, as in real typing
                lost = self.p["accent lost"]
                if out and k != "accent" and accents(out) and self.rng.random() < lost.get(f"{k}|True", 0) / max(1, lost.get(f"{k}|True", 0) + lost.get(f"{k}|False", 0)):
                    out = strip(out)
            if out and out != w:
                if cap: out = out[0].upper() + out[1:]
                return out, k
        return None, None

    def sentence(self, text, rate=0.08):
        """The text with about `rate` of its Greek words spoiled: (typed text, [(index, kind)])."""
        tokens = text.split(" "); done = []
        for i, t in enumerate(tokens):
            core = t.strip(".,!;:?\"'()«»…-")
            if len(core) < 2 or self.rng.random() >= rate: continue
            new, k = self.word(core)
            if new:
                tokens[i] = t.replace(core, new, 1); done.append((i, k))
        return " ".join(tokens), done
