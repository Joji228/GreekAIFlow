"""Typo lessons for the Epsilon 2 models: a sentence as typed, and for each typed character how to fix it.

Every typed character gets two labels:
  action  KEEP, DELETE, or REPLACE by a character  (wrong letter, sound-alike vowel, accent, neighbouring key...)
  insert  NONE, or a character to add right after it (a missing letter)
A missing letter at the start of a word goes on the character before the word (the space, or the newline that
starts every lesson). Swapped letters are two replacements. Two letters missing side by side cannot be written this
way; such a word is left correct instead (about 1 typo in 100).

Lessons come from clean text (the Library's tidy lines) spoiled in the ways people actually type:
  - Typo Machine typos (gaf/typos.py), in the mix learned from real Greek Wikipedia fixes
  - whole sentences without accents, or some words without accents
  - real fixes from Typo Hunt (data/typo/typo_train.jsonl): in the sentence they were made in, where it is known,
    and otherwise put back into a clean line that holds the same word (so every real typo is used)
  - clean sentences, where every label is KEEP (so the model learns to leave correct text alone)
  - optional: spelling slips the way Epsilon 1.1 Spellcheck learned them (gaf/spellnet.py): sound-alike vowels
    (ο/ω, ι/η/υ/ει/οι, ε/αι), accents moved or left out
English words are never spoiled: their labels are always KEEP.
"""
import json, random, re, unicodedata
from .typos import TypoMachine

KEEP, DELETE = 0, 1           # action labels; REPLACE by character id c is 2 + c
NONE = 0                      # insert labels; INSERT character id c is 1 + c
GREEK = re.compile(r"[α-ωάέήίόύώϊϋΐΰςΑ-ΩΆΈΉΊΌΎΏΪΫ]")


def strip_accents(s):
    return unicodedata.normalize("NFC", "".join(c for c in unicodedata.normalize("NFD", s) if c not in "\u0301\u0308"))


_BASE = {}


def _base(c):
    b = _BASE.get(c)
    if b is None:
        b = _BASE[c] = strip_accents(c)
    return b


def align(typed, right):
    """Per typed character: (action, insert) as characters: action '=' keep, '' delete, or the replacement;
    insert '' or the character to add after it; plus the insert before the first character. None if two
    characters would have to be added in the same place."""
    n, m = len(typed), len(right)
    tb, rb = [_base(c) for c in typed], [_base(c) for c in right]
    d = [[0] * (m + 1) for _ in range(n + 1)]
    for i in range(n + 1): d[i][0] = i
    for j in range(m + 1): d[0][j] = j
    for i in range(1, n + 1):
        for j in range(1, m + 1):
            sub = 0 if typed[i - 1] == right[j - 1] else (0.6 if tb[i - 1] == rb[j - 1] else 1)
            d[i][j] = min(d[i - 1][j - 1] + sub, d[i - 1][j] + 1, d[i][j - 1] + 1)
    acts = [None] * n; ins = [""] * (n + 1)     # ins[k]: added after typed character k-1 (ins[0]: before the word)
    i, j = n, m
    while i > 0 or j > 0:
        if i > 0 and j > 0:
            sub = 0 if typed[i - 1] == right[j - 1] else (0.6 if tb[i - 1] == rb[j - 1] else 1)
            if abs(d[i][j] - (d[i - 1][j - 1] + sub)) < 1e-9:
                acts[i - 1] = "=" if sub == 0 else right[j - 1]; i -= 1; j -= 1; continue
        if i > 0 and abs(d[i][j] - (d[i - 1][j] + 1)) < 1e-9:
            acts[i - 1] = ""; i -= 1; continue
        if ins[i]:
            return None                          # a second letter missing in the same place
        ins[i] = right[j - 1]; j -= 1
    return acts, ins


def apply(typed, acts, ins):
    """The fixed text, from the typed text and its labels (characters, as align gives them; ins has len+1)."""
    out = [ins[0]]
    for c, a, x in zip(typed, acts, ins[1:]):
        out.append(c if a == "=" else a)
        out.append(x)
    return "".join(out)


class Lessons:
    """Makes lessons from clean lines. vocab: the Library's alphabet (list of characters, ids by position)."""

    def __init__(self, vocab, real_rows=(), seed=0, typo_rate=(0.03, 0.15), shares=(0.20, 0.45, 0.20, 0.15), real_share=0.10,
                 more_slips=False):
        """shares: clean, typos, no accents, some accents missing, and optionally spelling slips (they add up to 1).
        real_share: lessons with a real Typo Hunt typo instead: half its own sentence, half a clean line.
        more_slips: spelling slips also on word endings that sound the same (λύση/λύσει, της/τις, γράφω/γράφο,
        έρχεται/έρχετε) and double letters written single (αλλά/αλά), the commonest slips of Greek writers (CC2)."""
        self.more_slips = more_slips
        if abs(sum(shares) - 1) > 1e-6: raise ValueError(f"lesson shares must add up to 1: {shares}")
        self.shares, self.real_share = tuple(shares) + (0.0,) * (5 - len(shares)), real_share
        self.vocab = vocab
        self.id = {c: i for i, c in enumerate(vocab)}
        self.rng = random.Random(seed)
        self.machine = TypoMachine(seed=seed)
        self.real = [r for r in real_rows if r.get("typed") and r.get("sentence")]
        misspelt = {}                               # right word -> the ways people really mistyped it
        for r in real_rows:
            w, x = r.get("wrong", ""), r.get("right", "")
            if w and x and w != x and " " not in w and " " not in x and not r.get("name"):
                misspelt.setdefault(x, set()).add(w)
        self.misspelt = {x: sorted(w) for x, w in misspelt.items()}
        self.typo_rate = typo_rate

    def encode(self, text, acts, ins):
        """ids, action labels, insert labels, all of the same length (text starts with the newline)."""
        unk = 0
        x = [self.id.get(c, unk) for c in text]
        a = [KEEP if t == "=" else DELETE if t == "" else 2 + self.id.get(t, unk) for t in acts]
        b = [NONE if t == "" else 1 + self.id.get(t, unk) for t in ins]
        return x, a, b

    def label(self, typed_words, right_words):
        """Labels for a whole line, word by word. Returns (typed text, acts, ins) with the leading newline."""
        text, acts, ins = ["\n"], ["="], [""]
        for k, (t, r) in enumerate(zip(typed_words, right_words)):
            if k:
                text.append(" "); acts.append("="); ins.append("")
            if t == r:
                text.append(t); acts += ["="] * len(t); ins += [""] * len(t); continue
            al = align(t, r)
            if al is None:                       # cannot be written as labels: use the correct word
                text.append(r); acts += ["="] * len(r); ins += [""] * len(r); continue
            a, i = al
            if i[0]:                             # added before the word: after the space or newline before it
                if ins[-1]: text.append(r); acts += ["="] * len(r); ins += [""] * len(r); continue
                ins[-1] = i[0]
            text.append(t); acts += a; ins += i[1:]
        return "".join(text), acts, ins

    def spoil(self, line):
        """A spoiled version of a clean line: a list of typed words (same count as the line's words) and the kind."""
        words = line.split(" ")
        r = self.rng.random(); c0, c1, c2 = self.shares[0], self.shares[0] + self.shares[1], self.shares[0] + self.shares[1] + self.shares[2]
        if r < c0:
            return words, "clean"
        if r < c1:
            typed, _ = self.machine.sentence(line, rate=self.rng.uniform(*self.typo_rate))
            t = typed.split(" ")
            if len(t) != len(words): return words, "clean"
            if self.rng.random() < 0.25:         # typos while typing without accents
                t = [strip_accents(w) if GREEK.search(w) else w for w in t]
                return t, "typos, no accents"
            return t, "typos"
        if r < c2:
            return [strip_accents(w) if GREEK.search(w) else w for w in words], "no accents"
        if r >= c2 + self.shares[3]:
            t = self.spelling(line).split(" ")
            return (t, "spelling") if len(t) == len(words) else (words, "clean")
        # Mostly a word or two among accented ones, as when typing: the app found models unsure there (21 Dec).
        p = self.rng.choice((0.08, 0.15, 0.3, 0.5))
        return [strip_accents(w) if GREEK.search(w) and self.rng.random() < p else w for w in words], "some accents missing"

    def spelling(self, line):
        """The line with spelling slips, made by Epsilon 1.1 Spellcheck's lesson maker."""
        from . import spellnet as SN
        strip_p = self.rng.choice((0.0, 0.0, self.rng.uniform(0.2, 0.8), 1.0))
        swap_p = self.rng.uniform(0.06, 0.25)
        out, at = [], 0
        end_p, dbl_p = (self.rng.uniform(0.04, 0.15), self.rng.uniform(0.1, 0.4)) if self.more_slips else (0, 0)
        for m in SN.WORD.finditer(line):
            w = m.group(); out.append(line[at:m.start()])
            if all(SN.is_greek(c) for c in w) and not w.isupper():
                if end_p and self.rng.random() < end_p: w = ending_slip(w, self.rng)
                if dbl_p and self.rng.random() < dbl_p: w = DOUBLE.sub(lambda d: d.group()[0], w, count=1)
                w = SN.spoil_word(w, self.rng, strip_p, swap_p, 0.04)[0]
            out.append(w); at = m.end()
        out.append(line[at:])
        return "".join(out)

    def real_in(self, line):
        """The line's words with a real typo put into one of them (now and then two), or None if no word of the line
        has one. Longer words are picked more often, or the lessons would be mostly about the little common ones."""
        words = line.split(" ")
        at = [(i, core) for i, core in enumerate(w.strip(PUNCTUATION) for w in words) if core in self.misspelt]
        if not at: return None
        typed = list(words)
        for _ in range(2 if self.rng.random() < 0.2 else 1):
            i, core = self.rng.choices(at, weights=[len(c) for _, c in at])[0]
            typed[i] = words[i].replace(core, self.rng.choice(self.misspelt[core]), 1)
        return typed

    def real_lesson(self, line):
        """(typed words, right words) of a real typo, or None."""
        if not self.real or self.rng.random() < 0.5:
            typed = self.real_in(line)
            if typed: return typed, line.split(" ")
        if self.real:
            r = self.rng.choice(self.real)
            tw, rw = r["typed"].split(" "), r["sentence"].split(" ")
            if len(tw) == len(rw): return tw, rw
        return None

    def make_words(self, line):
        """One lesson as words: (typed words, right words, kind). For a model that writes the whole right word, so
        any typo is a lesson, also those labels cannot express (two letters missing side by side)."""
        if (self.real or self.misspelt) and self.rng.random() < self.real_share:
            pair = self.real_lesson(line)
            if pair: return pair + ("real",)
        words = line.split(" ")
        typed, kind = self.spoil(line)
        return typed, words, kind

    def make(self, line):
        """One lesson from a clean line, or from a real Typo Hunt fix now and then."""
        if (self.real or self.misspelt) and self.rng.random() < self.real_share:
            pair = self.real_lesson(line)
            if pair: return self.label(*pair) + ("real",)
        words = line.split(" ")
        typed, kind = self.spoil(line)
        return self.label(typed, words) + (kind,)


PUNCTUATION = '.,;:!?«»()"\'…-·[]'
DOUBLE = re.compile(r"(λλ|μμ|νν|ρρ|σσ|ττ|κκ|ππ|ΛΛ|ΜΜ|ΝΝ|ΡΡ|ΣΣ|ΤΤ|ΚΚ|ΠΠ)")


def ending_slip(w, rng):
    """The word with its last vowel sound written another way that sounds the same (λύση -> λύσει, της -> τις,
    γράφω -> γράφο, έρχεται -> έρχετε), when the word ends in that vowel, optionally followed by ς or ν."""
    from . import spellnet as SN
    pieces = SN.groups(w)
    k = len(pieces) - 1
    if k >= 1 and pieces[k] in ("ς", "ν"): k -= 1
    if k < 0 or pieces[k][0] not in SN.VOWELS: return w
    s = SN.swap_piece(pieces[k], rng, keep_accent=True)
    if s is None: return w
    return "".join(pieces[:k]) + s + "".join(pieces[k + 1:])


def load_real(path):
    return [json.loads(l) for l in open(path, encoding="utf-8")]
