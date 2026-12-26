"""Epsilon 2 Spellcheck: a small model that reads Greek text in both directions and says, for every character,
what to do with it (keep, delete, or replace with another character) and whether a character is missing after it.
So it fixes accents and spelling, and also typos: a wrong, missing, extra or swapped letter.

Standalone (PyTorch and NumPy only). The rules on top of the model are the ones Greek AI Flow applies.

    from spellnet2 import load, fix_sentence
    model, vocab = load("epsilon-2-spellcheck.pt")
    fix_sentence(model, vocab, "Θελω βοηθια με την εργασια μου")
"""
import re
import numpy as np
import torch
import torch.nn as nn
from torch.nn.utils.rnn import pack_padded_sequence, pad_packed_sequence

KEEP, DEL, NONE = 0, 1, 0          # action: KEEP, DEL, or 2 + character id; insert: NONE, or 1 + character id
SURE, ACCENT_SURE, NAME_SURE = 0.85, 0.5, 0.98      # as sure as the model must be: letters, only an accent, a name
CONTEXT = 24                       # characters before the word that the model reads

TONOS = {"α": "ά", "ε": "έ", "η": "ή", "ι": "ί", "ο": "ό", "υ": "ύ", "ω": "ώ",
         "Α": "Ά", "Ε": "Έ", "Η": "Ή", "Ι": "Ί", "Ο": "Ό", "Υ": "Ύ", "Ω": "Ώ", "ϊ": "ΐ", "ϋ": "ΰ"}
PLAIN = {v: k for k, v in TONOS.items()}
VOWELS = set("αεηιουωΑΕΗΙΟΥΩϊϋ") | set(PLAIN)
MARKED = {c for c in PLAIN if c not in "ϊϋ"}       # letters with a tonos
SENTENCE_END = set(".!?;·\n")
# One-syllable words (the ι joins the next vowel): correct with no accent, so never given one.
NO_ACCENT_NEEDED = {"μια", "μιας", "δυο", "για", "πια", "πιο", "γεια", "τια",
                    "ποιος", "ποια", "ποιο", "ποιου", "ποιον", "ποιοι", "ποιες", "ποιων", "ποιους",
                    "γιος", "γιου", "γιο", "γιοι", "γιων", "γιους", "πιω", "πιεις", "πιει", "πιουν"}
WORD = re.compile(r"[^\W\d_]+")


def is_greek(c):
    return "Ͱ" <= c <= "Ͽ" or "ἀ" <= c <= "῿"


def strip(s):
    return "".join(PLAIN.get(c, c) for c in s)


def touchable(word):
    """A word the model may change: Greek letters only, not all capitals."""
    return bool(word) and all(is_greek(c) and c.isalpha() for c in word) and any(c.islower() for c in word)


class SpellNet2(nn.Module):
    def __init__(self, vocab_size, hidden=384, layers=2, emb=64):
        super().__init__()
        self.config = dict(vocab_size=vocab_size, hidden=hidden, layers=layers, emb=emb)
        self.embed = nn.Embedding(vocab_size, emb)
        self.rnn = nn.GRU(emb, hidden, layers, batch_first=True, bidirectional=True)
        self.act = nn.Linear(2 * hidden, 2 + vocab_size)
        self.ins = nn.Linear(2 * hidden, 1 + vocab_size)

    def forward(self, ids, lengths):
        packed = pack_padded_sequence(self.embed(ids), lengths.cpu(), batch_first=True, enforce_sorted=False)
        y, _ = self.rnn(packed)
        y, _ = pad_packed_sequence(y, batch_first=True, total_length=ids.shape[1])
        return self.act(y), self.ins(y)


class Vocab:
    def __init__(self, chars):
        self.chars = list(chars)
        self.index = {c: i for i, c in enumerate(self.chars)}

    def encode(self, s):
        return [self.index.get(c, 0) for c in s]


def load(path, device="cpu"):
    ck = torch.load(path, map_location=device, weights_only=True)
    cfg = ck["config"]
    model = SpellNet2(cfg["vocab_size"], cfg["hidden"], cfg["layers"], cfg["emb"]).to(device)
    model.load_state_dict(ck["model"])
    model.eval()
    return model, Vocab(ck["chars"])


@torch.no_grad()
def judge(model, vocab, text, start, end, sure=SURE, accent_sure=ACCENT_SURE, name_sure=NAME_SURE):
    """(fix, guess) for text[start:end]: the fix if the model is sure enough and no rule forbids it (else the word as
    typed), and the model's version whatever its certainty.

    The model reads the text between a new line and a space, so row 0 is the character before the word: a missing
    first letter is added after it."""
    word = text[start:end]
    device = next(model.parameters()).device
    line = "\n" + text + " "
    ids = torch.tensor([vocab.encode(line)], device=device)
    act, ins = model(ids, torch.tensor([len(line)]))
    act = torch.softmax(act[0, start:end + 1].float(), -1).cpu().numpy()
    ins = torch.softmax(ins[0, start:end + 1].float(), -1).cpu().numpy()

    out, least, changes = [], 1.0, False
    for i in range(len(word) + 1):
        if i > 0:
            a = int(act[i].argmax())
            if a == KEEP:
                out.append(word[i - 1])
            else:
                changes, least = True, min(least, act[i, a])
                if a != DEL:
                    out.append(vocab.chars[a - 2])
        x = int(ins[i].argmax())
        if x != NONE:
            changes, least = True, min(least, ins[i, x])
            out.append(vocab.chars[x - 1])
    guess = "".join(out)
    if not changes or not touchable(guess):
        return word, word

    adds_accent_only = strip(word) == word and strip(guess) == word and guess != word
    if adds_accent_only:
        sure = accent_sure
    # Abbreviations (cut with a period after a consonant), one-syllable words, a word that lost its first letter
    # ('κουσε for άκουσε) and a second accent are left alone.
    if text[end:end + 1] == "." and word[-1].lower() not in VOWELS and word[-1].lower() not in "ςν":
        return word, word
    if word.lower() in NO_ACCENT_NEEDED and strip(guess) == word:
        return word, word
    if start > 0 and text[start - 1] in "'’" and (start == 1 or not text[start - 2].isalpha()):
        return word, word
    if sum(c in MARKED for c in guess) > 1:
        return word, word
    # A capitalised word in mid-sentence is probably a name: more is needed to change it, except to add an accent.
    before = text[:start].rstrip()
    if word[0].isupper() and before and before[-1] not in SENTENCE_END and not adds_accent_only:
        sure = max(sure, name_sure)
    return (guess if least >= sure else word), guess


def fix_sentence(model, vocab, typed, sure=SURE, lookahead=1):
    """Each Greek word is judged with the text before it as already fixed and the next word as typed."""
    spans = [(m.start(), m.end()) for m in WORD.finditer(typed)]
    out, done = [], 0
    for k, (s, e) in enumerate(spans):
        right_end = spans[min(k + lookahead, len(spans) - 1)][1] if lookahead else e
        left = ("".join(out) + typed[done:s])[-CONTEXT:]
        word = typed[s:e]
        fixed = word
        if touchable(word):
            fixed, _ = judge(model, vocab, left + typed[s:right_end], len(left), len(left) + len(word), sure)
        out.append(typed[done:s])
        out.append(fixed)
        done = e
    out.append(typed[done:])
    return "".join(out)
