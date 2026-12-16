"""Epsilon 1.1: load the model and use it, with nothing but PyTorch.

    from epsilon import load, score, fix_word
    model, vocab = load("epsilon-1.1.pt")
    fix_word(model, vocab, "Πήγα στο ", "meeting")        # -> 'meeting' (English stays English)
    fix_word(model, vocab, "", "kalhm;era")               # -> 'καλημέρα' (typed on the wrong keyboard)

Part of Greek AI Flow (https://github.com/Joji228/GreekAIFlow). Code: GPL-3.0. Model: CC BY-SA 4.0.
"""
import unicodedata
import torch
import torch.nn as nn

class CharLM(nn.Module):
    """A character-level GRU: characters in, log-probabilities of the next character out."""
    def __init__(self, vocab_size, hidden=512, layers=2, dropout=0.0):
        super().__init__()
        self.config = {"vocab_size": vocab_size, "hidden": hidden, "layers": layers}
        self.embed = nn.Embedding(vocab_size, hidden)
        self.rnn = nn.GRU(hidden, hidden, layers, batch_first=True)
        self.out = nn.Linear(hidden, vocab_size)

    def forward(self, ids, state=None):
        h, state = self.rnn(self.embed(ids), state)
        return self.out(h), state

class Vocab:
    def __init__(self, chars):
        self.chars = chars
        self.index = {c: i for i, c in enumerate(chars)}

    def encode(self, text):
        return [self.index.get(c, 0) for c in text]   # unknown characters -> 0

def load(path, device="cpu"):
    ckpt = torch.load(path, map_location=device, weights_only=False)
    model = CharLM(**ckpt["config"]).to(device)
    model.load_state_dict(ckpt["model"])
    model.eval()
    return model, Vocab(ckpt["vocab"])

@torch.no_grad()
def score(model, vocab, context, candidates):
    """log P(candidate | context) for each candidate, in nats (higher = fits better)."""
    device = next(model.parameters()).device
    ctx = [1] + vocab.encode(context)                 # 1 = newline: start of text
    state = None
    if len(ctx) > 1:
        _, state = model(torch.tensor([ctx[:-1]], device=device))
    seqs = [vocab.encode(c) for c in candidates]
    n = max(len(s) for s in seqs)
    inp = torch.tensor([[ctx[-1]] + s + [0] * (n - len(s)) for s in seqs], device=device)[:, :n]
    tgt = torch.tensor([s + [0] * (n - len(s)) for s in seqs], device=device)
    mask = torch.tensor([[1.0] * len(s) + [0.0] * (n - len(s)) for s in seqs], device=device)
    logits, _ = model(inp, None if state is None else state.expand(-1, len(seqs), -1).contiguous())
    logp = torch.log_softmax(logits.float(), -1).gather(-1, tgt.unsqueeze(-1)).squeeze(-1)
    return (logp * mask).sum(-1).tolist()

@torch.no_grad()
def next_chars(model, vocab, context, k=5):
    """The k most likely next characters after the context, with their probabilities."""
    ids = torch.tensor([[1] + vocab.encode(context)], device=next(model.parameters()).device)
    p = torch.softmax(model(ids)[0][0, -1].float(), -1)
    top = torch.topk(p, k)
    return [(vocab.chars[i], round(v, 3)) for v, i in zip(top.values.tolist(), top.indices.tolist())]

# ---- keyboard layouts: US English and the standard Windows Greek one ----

_LATIN = "abcdefghijklmnopqrstuvwxyz"
_GR_LO = "αβψδεφγηιξκλμνοπ;ρστθωςχυζ"
_GR_UP = "ΑΒΨΔΕΦΓΗΙΞΚΛΜΝΟΠ:ΡΣΤΘΩ\0ΧΥΖ"
_US = " `1234567890-=[]" + chr(92) + ";',./"
_US_SH = " ~!@#$%^&*()_+{}|:\"<>?"
_DEAD = {(";", False): "́", (";", True): "̈", ("w", True): "̈́"}   # accent keys

def _en(key):
    c, sh = key
    if c in _LATIN: return c.upper() if sh else c
    i = _US.find(c)
    return None if i < 0 else (_US_SH if sh else _US)[i]

def _el(key):
    c, sh = key
    if key in _DEAD or c == ";": return None
    if c in _LATIN: return (_GR_UP if sh else _GR_LO)[_LATIN.index(c)]
    i = _US.find(c)
    return None if i < 0 else (_US_SH if sh else _US)[i]

_KEYS = [(c, s) for c in _LATIN + _US for s in (False, True)]
_EN_INV = {}
_EL_INV = {}
for _k in _KEYS:
    if _en(_k) is not None: _EN_INV.setdefault(_en(_k), _k)
    if _el(_k) not in (None, "\0"): _EL_INV.setdefault(_el(_k), _k)

def as_greek(typed):
    """What the same keys type on the Greek keyboard: 'kalhm;era' -> 'καλημέρα'."""
    keys = [_EN_INV.get(ch) for ch in typed]
    if None in keys: return None
    out, i = [], 0
    while i < len(keys):
        if keys[i] in _DEAD:
            if i + 1 >= len(keys) or _el(keys[i + 1]) is None: return None
            out.append(unicodedata.normalize("NFC", _el(keys[i + 1]) + _DEAD[keys[i]])); i += 2
        else:
            ch = _el(keys[i])
            if ch is None: return None
            out.append(ch); i += 1
    return "".join(out)

def as_english(typed):
    """What the same keys type on the English keyboard: 'ηελλο' -> 'hello'."""
    out = []
    for ch in typed:
        if ch in _EL_INV:
            out.append(_en(_EL_INV[ch])); continue
        d = unicodedata.normalize("NFD", ch)
        dead = next((k for k, m in _DEAD.items() if m == d[1:]), None)
        if dead is None or d[0] not in _EL_INV: return None
        out += [_en(dead), _en(_EL_INV[d[0]])]
    return "".join(out)

def fix_word(model, vocab, context, typed, margin=3.0):
    """The word as meant: the other keyboard's reading if it fits the context clearly better.
    margin is in nats; Greek AI Flow uses 3.0 by default (2.0 eager, 4.5 careful)."""
    other = as_english(typed) if any("Ͱ" <= c <= "Ͽ" or "ἀ" <= c <= "῿" for c in typed) else as_greek(typed)
    if not other or other == typed: return typed
    s_typed, s_other = score(model, vocab, context, [typed + " ", other + " "])
    return other if s_other - s_typed > margin else typed

if __name__ == "__main__":
    import sys
    model, vocab = load(sys.argv[1] if len(sys.argv) > 1 else "epsilon-1.1.pt")
    for ctx, w in [("", "kalhm;era"), ("Πήγα στο ", "meeting"), ("Πήγα στο ", "μεετινγ"), ("", "ηελλο"), ("θα σε ", "p;arv")]:
        print(f"{ctx}{w!r:>14} -> {fix_word(model, vocab, ctx, w)!r}")
    print(next_chars(model, vocab, "Καλημέρ"))
