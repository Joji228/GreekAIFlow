"""Epsilon 1 Spellcheck: a small model that reads a Greek sentence in both directions and says, for every
character, what it should be: kept, given or stripped of an accent, or swapped for a letter that sounds the same
(ι, η, υ, ει, οι · ο, ω · ε, αι).

It learns from clean Greek text that it spoils itself, the way people type: every accent left out, some left
out, an accent on the wrong vowel, a sound-alike letter. Standalone (PyTorch and NumPy only), so the Kaggle
training script can be this file plus a main.
"""
import json, math, random, re
import numpy as np
import torch
import torch.nn as nn

# ------------------------------------------------------------------ Greek letters

TONOS = {"α": "ά", "ε": "έ", "η": "ή", "ι": "ί", "ο": "ό", "υ": "ύ", "ω": "ώ",
         "Α": "Ά", "Ε": "Έ", "Η": "Ή", "Ι": "Ί", "Ο": "Ό", "Υ": "Ύ", "Ω": "Ώ", "ϊ": "ΐ", "ϋ": "ΰ"}
PLAIN = {v: k for k, v in TONOS.items()}
ACCENTED = set(PLAIN)
VOWELS = set("αεηιουωΑΕΗΙΟΥΩϊϋ") | ACCENTED
DIGRAPHS = ("ει", "οι", "υι", "αι", "ου", "αυ", "ευ")
SOUNDS = (("ι", "η", "υ", "ει", "οι"), ("ο", "ω"), ("ε", "αι"))
SOUND_OF = {g: cls for cls in SOUNDS for g in cls}
# One-syllable words (the ι joins the next vowel): correct with no accent, so never add one.
NO_ACCENT_NEEDED = {"μια", "μιας", "δυο", "για", "πια", "πιο", "γεια", "τια",
                    "ποιος", "ποια", "ποιο", "ποιου", "ποιον", "ποιοι", "ποιες", "ποιων", "ποιους",
                    "γιος", "γιου", "γιο", "γιοι", "γιων", "γιους", "πιω", "πιεις", "πιει", "πιουν"}

def is_greek(c):
    return "Ͱ" <= c <= "Ͽ" or "ἀ" <= c <= "῿"

def strip(s):
    return "".join(PLAIN.get(c, c) for c in s)

def accent(s):
    """The accent on the last letter of a vowel group (εί, αί, ί)."""
    return s[:-1] + TONOS.get(s[-1], s[-1])

def groups(w):
    """The word cut into pieces: vowel groups (digraphs kept whole) and single other characters."""
    low, out, i = strip(w.lower()), [], 0
    while i < len(w):
        if low[i:i + 2] in DIGRAPHS:
            out.append(w[i:i + 2]); i += 2
        else:
            out.append(w[i]); i += 1
    return out

def syllables(w):
    return sum(1 for g in groups(w) if g[0] in VOWELS)

def lacks_accent(w):
    """A Greek word of two syllables or more with no accent: text typed without accents."""
    low = w.lower()
    if len(low) < 2 or not all(is_greek(c) for c in low) or "ϊ" in low or "ϋ" in low or any(c in ACCENTED for c in low):
        return False
    return low not in NO_ACCENT_NEEDED and syllables(low) >= 2

WORD = re.compile(r"[^\W\d_]+")

def well_written(line):
    """A line of Greek fit to learn from: mostly Greek letters, and no word that should have an accent lacks one."""
    words = WORD.findall(line)
    greek = [w for w in words if all(is_greek(c) for c in w)]
    if len(greek) < 4 or len(greek) < 0.7 * len(words):
        return False
    return not any(lacks_accent(w) for w in greek if not w.isupper())

# ------------------------------------------------------------------ what each character becomes

KEEP, DEL = 0, 1
_singles = sorted(set("αεηιουωΑΕΗΙΟΥΩϊϋ") | ACCENTED)
_doubles = [a + b for a in "εοαΕΟΑ" for b in ("ι", "ί")]
LABELS = ["<keep>", "<del>"] + _singles + _doubles
LABEL_ID = {s: i for i, s in enumerate(LABELS)}

def labels_for(pieces):
    """pieces: (typed, right) strings. One label per typed character."""
    out = []
    for typed, right in pieces:
        if typed == right:
            out += [KEEP] * len(typed)
        elif len(typed) == 1:
            out.append(LABEL_ID[right])
        elif len(right) == 2 and typed[0] == right[0]:
            out += [KEEP, LABEL_ID[right[1]] if typed[1] != right[1] else KEEP]
        else:
            out += [LABEL_ID[right], DEL]
    return out

def apply(typed, labels):
    """The text the labels make of what was typed."""
    return "".join(c if l == KEEP else "" if l == DEL else LABELS[l] for c, l in zip(typed, labels))

# ------------------------------------------------------------------ spoiling clean text, the way people type

def swap_piece(g, rng, keep_accent):
    cls = SOUND_OF.get(strip(g.lower()))
    if cls is None:
        return None
    other = rng.choice([s for s in cls if s != strip(g.lower())])
    if g[0].isupper():
        other = other[0].upper() + other[1:]
    if keep_accent and any(c in ACCENTED for c in g):
        other = accent(other)
    return other

def spoil_word(w, rng, strip_p, swap_p, move_p):
    """(typed, labels) for one clean word."""
    pieces = [[g, g] for g in groups(w)]
    vowel_at = [i for i, (g, _) in enumerate(pieces) if g[0] in VOWELS]
    stripped = rng.random() < strip_p
    if rng.random() < swap_p:
        cand = [i for i in vowel_at if SOUND_OF.get(strip(pieces[i][1].lower()))]
        if cand:
            i = rng.choice(cand)
            s = swap_piece(pieces[i][1], rng, keep_accent=not stripped)
            if s is not None and s.lower() != pieces[i][1].lower():
                pieces[i][0] = s
    if stripped:
        for p in pieces:
            p[0] = strip(p[0])
    elif rng.random() < move_p and len(vowel_at) >= 2:
        acc = [i for i in vowel_at if any(c in ACCENTED for c in pieces[i][0])]
        if acc:
            a = acc[0]
            b = rng.choice([i for i in vowel_at if i != a])
            if pieces[b][0][-1] in TONOS:
                pieces[a][0] = strip(pieces[a][0])
                pieces[b][0] = accent(pieces[b][0])
    try:
        labs = labels_for([(t, r) for t, r in pieces])
    except KeyError:   # a change the labels cannot express: leave the word as it was
        return w, [KEEP] * len(w)
    return "".join(t for t, _ in pieces), labs

MODES = (  # share, chance a word loses its accents, sound-alike swap, accent moved
    ("none", 0.35),      # typed without accents, as most people do
    ("some", 0.20),      # accents on some words
    ("clean", 0.20),     # right as it is: leave it alone
    ("slips", 0.25),     # accents typed, a few mistakes
)

def spoil_line(line, rng):
    """(typed, labels): the line spoiled in one of the modes."""
    r, mode = rng.random(), MODES[-1][0]
    for name, share in MODES:
        if r < share:
            mode = name; break
        r -= share
    if mode == "none":
        sp, sw, mv = 1.0, 0.04, 0.0
    elif mode == "some":
        sp, sw, mv = rng.uniform(0.2, 0.8), 0.04, 0.02
    elif mode == "clean":
        sp, sw, mv = 0.0, 0.0, 0.0
    else:
        sp, sw, mv = 0.06, 0.10, 0.04
    typed, labs, at = [], [], 0
    for m in WORD.finditer(line):
        typed.append(line[at:m.start()]); labs += [KEEP] * (m.start() - at)
        w = m.group()
        if all(is_greek(c) for c in w) and not w.isupper() and len(w) >= 1:
            t, l = spoil_word(w, rng, sp, sw, mv)
        else:
            t, l = w, [KEEP] * len(w)
        typed.append(t); labs += l
        at = m.end()
    typed.append(line[at:]); labs += [KEEP] * (len(line) - at)
    return "".join(typed), labs

# ------------------------------------------------------------------ the model

class SpellNet(nn.Module):
    def __init__(self, vocab_size, hidden=384, layers=2, emb=64):
        super().__init__()
        self.config = dict(vocab_size=vocab_size, hidden=hidden, layers=layers, emb=emb, labels=len(LABELS))
        self.pad = vocab_size
        self.emb = nn.Embedding(vocab_size + 1, emb, padding_idx=vocab_size)
        self.rnn = nn.GRU(emb, hidden, num_layers=layers, batch_first=True, bidirectional=True)
        self.out = nn.Linear(2 * hidden, len(LABELS))

    def forward(self, ids, lengths):
        x = self.emb(ids)
        packed = nn.utils.rnn.pack_padded_sequence(x, lengths.cpu(), batch_first=True, enforce_sorted=False)
        y, _ = self.rnn(packed)
        y, _ = nn.utils.rnn.pad_packed_sequence(y, batch_first=True, total_length=ids.shape[1])
        return self.out(y)

class Vocab:
    def __init__(self, chars):
        self.chars = list(chars)
        self.index = {c: i for i, c in enumerate(self.chars)}

    def encode(self, s):
        return [self.index.get(c, 0) for c in s]

def load(path, device="cpu"):
    ck = torch.load(path, map_location=device, weights_only=False)
    cfg = ck["config"]
    m = SpellNet(cfg["vocab_size"], cfg["hidden"], cfg["layers"], cfg["emb"])
    m.load_state_dict(ck["model"])
    m.eval()
    return m, Vocab(ck["chars"])

# ------------------------------------------------------------------ using it

@torch.no_grad()
def label_probs(model, vocab, texts):
    """Per text, a (len, labels) array of probabilities."""
    ids = [vocab.encode(t) or [0] for t in texts]
    n = max(len(i) for i in ids)
    batch = torch.full((len(ids), n), model.pad, dtype=torch.long)
    for k, i in enumerate(ids):
        batch[k, :len(i)] = torch.tensor(i)
    lengths = torch.tensor([len(i) for i in ids])
    p = torch.softmax(model(batch, lengths).float(), -1).numpy()
    return [p[k, :len(t)] for k, t in enumerate(texts)]

MARKED = {c for c in ACCENTED if c not in "ϊϋΪΫ"}   # letters with a tonos
SENTENCE_END = set(".!?;·\n")

def elided(text, start):
    """The word lost its first letter ('κουσε for άκουσε): its accent went with it, so add none."""
    return start > 0 and text[start - 1] in "'’" and (start == 1 or not text[start - 2].isalpha())

def fix_span(text, probs, start, end, sure=0.5, name_sure=0.98):
    """text[start:end] fixed where the model is sure enough of every change in it; else as typed.
    Rules on top of the model:
    - a capitalised word in mid-sentence is probably a name: changing its letters or moving its accent
      needs name_sure (adding a missing accent does not);
    - a word cut short with a period (it ends in a consonant other than ς or ν) is an abbreviation: left alone;
    - one-syllable words such as ποιος and γιος never get an accent, and no word gets two."""
    word = text[start:end]
    labs = probs[start:end].argmax(-1)
    if (labs == KEEP).all():
        return word
    if text[end:end + 1] == "." and word[-1].lower() not in VOWELS and word[-1] not in "ςν":
        return word
    fixed = apply(word, labs)
    before = text[:start].rstrip()
    adds_accent_only = strip(word) == word and strip(fixed) == word
    if word[0].isupper() and before and before[-1] not in SENTENCE_END and not adds_accent_only:
        sure = max(sure, name_sure)
    changed = labs != KEEP
    if probs[start:end][changed, labs[changed]].min() < sure:
        return word
    if word.lower() in NO_ACCENT_NEEDED and strip(fixed) == word:
        return word
    if elided(text, start):
        return word
    if sum(c in MARKED for c in fixed) > 1:
        return word
    return fixed

def fix_sentence(model, vocab, typed, sure=0.5, lookahead=1):
    """As the app would: each word is judged when the word after it ends (lookahead words of right context),
    with the text before it as already fixed. Returns the fixed text."""
    spans = [(m.start(), m.end()) for m in WORD.finditer(typed)]
    out, done = [], 0
    for k, (s, e) in enumerate(spans):
        right_end = spans[min(k + lookahead, len(spans) - 1)][1] if lookahead else e
        # left: what is already on screen (fixed), then the word and what follows it as typed
        left = "".join(out) + typed[done:s]
        window = left[-160:] + typed[s:right_end]
        off = len(left[-160:])
        probs = label_probs(model, vocab, [window])[0]
        word = typed[s:e]
        fixed = fix_span(window, probs, off, off + (e - s), sure) if all(is_greek(c) for c in word) and not word.isupper() else word
        out.append(typed[done:s]); out.append(fixed)
        done = e
    out.append(typed[done:])
    return "".join(out)
