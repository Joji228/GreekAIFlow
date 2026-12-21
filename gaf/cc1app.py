"""CC1 for the app: export to .gafm, and the reference for the C# fixer (src/GreekAIFlow.Core/FixHead.cs).

CC1 (tools/kaggle/cc1.py) is one model: a GRU trunk that reads every typed character (the app's keyboard model) and
a small fix head that, when a word ends, reads the trunk's states of that word and the one before it backwards and
labels every character: keep / delete / replace by X, and add X after it (gaf/lessons.py).

  python3 -m gaf.cc1app export CC1/model.pt OUT.gafm [--parity OUT.json]
  python3 -m gaf.cc1app tiny CC1/model.pt OUT.gafm OUT.json     (a small random CC1 for the C# parity test)

The file is format 2: like format 1 (gaf/export.py) but the numbers are 16-bit floats (half the size), and the
config says "kind": "cc1" and lists the fix head's tensors too. The C# keyboard model reads the trunk from it as it
reads any .gafm.
"""
import json, struct, sys
import numpy as np
import torch
import torch.nn as nn

KEEP, DELETE, NONE = 0, 1, 0
TRUNK = ["embed.weight"] + [f"rnn.{w}_l{l}" for l in range(8) for w in ("weight_ih", "weight_hh", "bias_ih", "bias_hh")] + ["out.weight", "out.bias"]
HEAD = ["back.weight_ih_l0", "back.weight_hh_l0", "back.bias_ih_l0", "back.bias_hh_l0", "act.weight", "act.bias", "ins.weight", "ins.bias"]


class CC1(nn.Module):
    def __init__(self, vocab_size, hidden, layers, head):
        super().__init__()
        self.embed = nn.Embedding(vocab_size, hidden)
        self.rnn = nn.GRU(hidden, hidden, layers, batch_first=True)
        self.out = nn.Linear(hidden, vocab_size)
        self.back = nn.GRU(hidden, head, 1, batch_first=True)
        self.act = nn.Linear(hidden + head, 2 + vocab_size)
        self.ins = nn.Linear(hidden + head, 1 + vocab_size)


def load(path):
    ck = torch.load(path, map_location="cpu", weights_only=False)
    m = CC1(**ck["config"])
    m.load_state_dict({k: v.float() for k, v in ck["model"].items()})
    return m.eval(), ck["vocab"], ck["config"]


def window(x, p0, end):
    """Positions (in x, which starts with the newline) of the fix window of the word whose letters start at x index
    p0 and end before x index end: the word before it, the space, the word up to the next space, and that space
    (tools/kaggle/cc1.py word_windows). x must have a space somewhere at or after end."""
    space = " "
    ws = max((j for j in range(1, p0) if x[j] == space), default=0) + 1
    e = next(j for j in range(end, len(x)) if x[j] == space)
    if ws == 1:
        a = 0                                           # the first word: its window starts at the newline
    else:
        a = max((j for j in range(1, ws - 1) if x[j] == space), default=0) + 1
    return a, e


@torch.no_grad()
def probs(m, vocab, text, start, end):
    """Action and insert probabilities for the places start..end of the trunk text "\n" + text (+ " "): the place
    just before the word, then each of its characters. Returns (act, ins, a) with rows in reading order."""
    idx = {c: i for i, c in enumerate(vocab)}
    x = "\n" + text
    if " " not in x[end + 1:]: x += " "
    ids = torch.tensor([[idx.get(c, 0) for c in x]])
    h, _ = m.rnn(m.embed(ids))
    h = h[0]
    a, e = window(x, start + 1, end + 1)
    g = h[a:e + 1].flip(0)                             # the window, last character first
    o, _ = m.back(g[None])
    f = torch.cat([g, o[0]], -1)
    pa, pi = m.act(f).softmax(-1).flip(0), m.ins(f).softmax(-1).flip(0)   # back in reading order
    return pa[start - a:end + 1 - a], pi[start - a:end + 1 - a], x


@torch.no_grad()
def judge(m, vocab, text, start, end, sure):
    """The word text[start:end) as CC1 writes it: (fix, guess). fix makes only the changes the model is at least
    `sure` of; guess makes every change it prefers. The trunk reads a newline, the text, and a space if no space
    follows the word."""
    pa, pi, x = probs(m, vocab, text, start, end)
    fix, guess = [], []
    for j in range(start, end + 1):                     # x index j: text[j-1]; j == start is the place before the word
        k = j - start
        if j > start:
            c = x[j]
            p = pa[k]
            best = int(p[1:].argmax()) + 1
            rep = "" if best == DELETE else vocab[best - 2]
            guess.append(rep if p[KEEP] < p[best] else c)
            fix.append(rep if 1 - p[KEEP] >= sure else c)
        q = pi[k]
        best = int(q[1:].argmax())
        if q[NONE] < q[best + 1]: guess.append(vocab[best])
        if 1 - q[NONE] >= sure: fix.append(vocab[best])
    return "".join(fix), "".join(guess)


def export(src, dst):
    m, vocab, config = load(src)
    sd = m.state_dict()
    names = [n for n in TRUNK + HEAD if n in sd]
    header = {"config": dict(config, kind="cc1", dtype="f16"), "vocab": vocab,
              "tensors": [{"name": n, "shape": list(sd[n].shape)} for n in names]}
    blob = json.dumps(header, ensure_ascii=False).encode("utf-8")
    with open(dst, "wb") as f:
        f.write(b"GAFM")
        f.write(struct.pack("<ii", 2, len(blob)))
        f.write(blob)
        for n in names:
            f.write(sd[n].detach().float().numpy().astype("<f2").tobytes())
    print(f"{dst}: {sum(sd[n].numel() for n in names)/1e6:.2f}M weights")
    # the numbers the app sees are the 16-bit ones: round the model the same way for the parity cases
    for n in names: sd[n].copy_(sd[n].half().float())
    return m, vocab


CASES = [("Καλημέρα σε όλους ", 0, 8), ("Θα σε παρω τηλέφωνο αύριο", 6, 10), ("Το σπιτι μου είναι μακριά", 3, 8),
         ("Ήταν πολύ καλη ταινία.", 10, 14), ("Στειλε μου το report", 0, 6), ("Η ομάδα τυο πανεπιστημίου", 8, 11),
         ("Πήγαμε στην θαλασα", 12, 18), ("Good morning, how are you?", 14, 17)]


def tiny(src, dst, out):
    """A small CC1 with random weights and the real alphabet, and its probabilities on CASES: the C# parity test."""
    vocab = torch.load(src, map_location="cpu", weights_only=False)["vocab"]
    torch.manual_seed(1)
    m = CC1(len(vocab), 48, 2, 24)
    torch.save({"config": dict(vocab_size=len(vocab), hidden=48, layers=2, head=24), "vocab": vocab,
                "model": m.state_dict()}, dst + ".pt")
    m, vocab = export(dst + ".pt", dst)
    rows = []
    for text, s, e in CASES:
        pa, pi, _ = probs(m, vocab, text, s, e)
        rows.append({"text": text, "start": s, "end": e, "act": pa.tolist(), "ins": pi.tolist()})
    json.dump(rows, open(out, "w", encoding="utf-8"), ensure_ascii=False)


def main():
    if len(sys.argv) == 5 and sys.argv[1] == "tiny":
        return tiny(*sys.argv[2:])
    if len(sys.argv) < 4 or sys.argv[1] != "export":
        raise SystemExit(__doc__)
    m, vocab = export(sys.argv[2], sys.argv[3])
    if "--parity" in sys.argv:
        out = sys.argv[sys.argv.index("--parity") + 1]
        rows = []
        for text, s, e in CASES:
            fix, guess = judge(m, vocab, text, s, e, 0.5)
            rows.append({"text": text, "start": s, "end": e, "sure": 0.5, "fix": fix, "guess": guess})
            print(f"{text[s:e]!r:16} -> fix {fix!r:16} guess {guess!r}")
        json.dump(rows, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main()
