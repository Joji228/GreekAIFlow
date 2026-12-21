"""CC2 for the app: export to .gafm, and the reference for the C# writer (src/GreekAIFlow.Core/WriterHead.cs).

CC2 (tools/kaggle/cc2.py) is one model: a GRU trunk that reads every typed character (the app's keyboard model), a
word writer (gaf/writer.py) that, when a word ends, writes it as it should be, and CC1's letter tagger, which labels
each letter (keep, delete, replace, add one after). The app changes a word when the writer's best other word is the
word the tagger makes and is at least AGREE (log) as likely as the typed one; a file without the tagger falls back to
the writer alone, with a margin. The tagger alone is enough when it is at least ALONE sure of the whole word.

  python3 -m gaf.cc2app export CC2/model.pt OUT.gafm [--parity OUT.json]
  python3 -m gaf.cc2app tiny CC2_OR_CC1/model.pt OUT.gafm OUT.json   (a small random CC2 for the C# parity test)

The file is format 2 (16-bit numbers, as gaf/cc1app.py writes), config "kind": "cc2".
"""
import json, struct, sys
import torch
import torch.nn as nn

from .writer import WordWriter

TRUNK = ["embed.weight"] + [f"rnn.{w}_l{l}" for l in range(8) for w in ("weight_ih", "weight_hh", "bias_ih", "bias_hh")] + ["out.weight", "out.bias"]
HEAD = ["writer." + n for n in ("back.weight_ih_l0", "back.weight_hh_l0", "back.bias_ih_l0", "back.bias_hh_l0", "mem.weight", "mem.bias",
                                 "init.weight", "init.bias", "emb.weight", "cell.weight_ih", "cell.weight_hh", "cell.bias_ih",
                                 "cell.bias_hh", "q.weight", "out.weight", "out.bias", "gen.weight", "gen.bias")]
TAGGER = [f"back.{w}_l0" for w in ("weight_ih", "weight_hh", "bias_ih", "bias_hh")] + ["act.weight", "act.bias", "ins.weight", "ins.bias"]
BEAM = 4
AGREE = -2.0
ALONE = 0.9       # the tagger alone, when the joint probability of its labels for the word is at least this


class CC2(nn.Module):
    def __init__(self, vocab_size, hidden, layers, enc=256, dec=256, emb=64, head=0, **_):
        super().__init__()
        self.embed = nn.Embedding(vocab_size, hidden)
        self.rnn = nn.GRU(hidden, hidden, layers, batch_first=True)
        self.out = nn.Linear(hidden, vocab_size)
        self.writer = WordWriter(vocab_size, hidden, enc, dec, emb)
        if head:
            self.back = nn.GRU(hidden, head, 1, batch_first=True)
            self.act = nn.Linear(hidden + head, 2 + vocab_size)
            self.ins = nn.Linear(hidden + head, 1 + vocab_size)


def load(path):
    ck = torch.load(path, map_location="cpu", weights_only=False)
    m = CC2(**ck["config"])
    m.load_state_dict({k: v.float() for k, v in ck["model"].items()})
    return m.eval(), ck["vocab"], ck["config"]


@torch.no_grad()
def scores(m, vocab, text, start, end, k=BEAM):
    """For the word text[start:end): (log-probability of the word as typed, [(candidate, log-probability)] best
    first). The trunk reads a newline and the text, plus a space if none follows the word; the writer reads the
    character before the word, the word and the character after it."""
    idx = {c: i for i, c in enumerate(vocab)}; V = len(vocab)
    x = "\n" + text
    if len(x) <= end + 1: x += " "
    ids = torch.tensor([[idx.get(c, 0) for c in x]])
    h, _ = m.rnn(m.embed(ids))
    a, e = start, end + 1                         # x places: the character before the word .. the one after it
    pos = torch.arange(e, a - 1, -1)[None]
    enc = m.writer.encode(h, pos, torch.tensor([e - a + 1]), ids[0][pos])
    word = text[start:end]
    y = torch.tensor([[idx.get(c, 0) for c in word] + [V]])
    lp = float(m.writer.word_logp(enc, y)[0])
    toks, sc, done = m.writer.beam(enc, torch.tensor([len(word) + 3]), k)
    cands = [("".join(vocab[int(j)] for j in toks[0, b] if int(j) < V), float(sc[0, b])) for b in range(k) if done[0, b]]
    return lp, cands


def tagger_window(text, start, end):
    """As LetterTagger.Window (C#): the text the trunk reads and the window [a, e] of tools/kaggle/cc1.py in it."""
    x = "\n" + text
    if x.find(" ", end + 1) < 0: x += " "
    ws = x.rfind(" ", 0, start + 1) + 1
    if ws <= 0: ws = 1
    e = x.find(" ", end + 1)
    a = 0 if ws == 1 else max(1, x.rfind(" ", 0, ws - 1) + 1)
    return x, a, e


@torch.no_grad()
def tagger(m, vocab, text, start, end):
    """The tagger's preferred word for text[start:end) and the joint probability of its labels."""
    idx = {c: i for i, c in enumerate(vocab)}
    x, a, e = tagger_window(text, start, end)
    ids = torch.tensor([[idx.get(c, 0) for c in x]])
    h, _ = m.rnn(m.embed(ids))
    g = h[0, torch.arange(e, a - 1, -1)][None]
    o, _ = m.back(g)
    f = torch.cat([g, o], -1)
    pa, pi = m.act(f)[0].softmax(-1).flip(0), m.ins(f)[0].softmax(-1).flip(0)   # back in reading order
    word, out, joint = text[start:end], [], 1.0
    for k in range(start - a, end + 1 - a):
        if k > start - a:
            c = word[k - (start - a) - 1]; p = pa[k]; joint *= float(p.max()); act = int(p.argmax())
            out.append(c if act == 0 else "" if act == 1 else vocab[act - 2])
        q = pi[k]; joint *= float(q.max()); ins = int(q.argmax())
        if ins: out.append(vocab[ins - 1])
    return "".join(out), joint


def agree(m, vocab, text, start, end, margin=AGREE, alone=ALONE):
    """The word as CC2 fixes it with both heads: the tagger's word if it is at least `alone` sure of it, or if the
    writer's best other word is the same and the writer finds it at least `margin` (log) as likely as the typed one."""
    word = text[start:end]
    tag, joint = tagger(m, vocab, text, start, end)
    if tag == word: return word
    if joint >= alone: return tag
    lp, cands = scores(m, vocab, text, start, end)
    other = next(((w, s) for w, s in cands if w != word), None)
    return tag if other is not None and other[0] == tag and other[1] - lp >= margin else word


def judge(m, vocab, text, start, end, margin):
    """(fix, guess, margin of the best other word). The word is changed when the best other word the writer can
    write is at least `margin` more likely (log) than the typed one."""
    word = text[start:end]
    lp, cands = scores(m, vocab, text, start, end)
    if cands and cands[0][0] == word: other = next(((w, s) for w, s in cands[1:] if w != word), None)
    else: other = next(((w, s) for w, s in cands if w != word), None)
    if other is None: return word, word, -99.0
    d = other[1] - lp
    return (other[0] if d >= margin else word), (other[0] if d > 0 else word), d


def export(src, dst):
    m, vocab, config = load(src)
    sd = m.state_dict()
    names = [n for n in TRUNK + HEAD + TAGGER if n in sd]
    cfg = {k: config[k] for k in ("vocab_size", "hidden", "layers", "enc", "dec", "emb", "head") if config.get(k)}
    header = {"config": dict(cfg, kind="cc2", dtype="f16", beam=BEAM, agree=AGREE, alone=ALONE), "vocab": vocab,
              "tensors": [{"name": n, "shape": list(sd[n].shape)} for n in names]}
    blob = json.dumps(header, ensure_ascii=False).encode("utf-8")
    with open(dst, "wb") as f:
        f.write(b"GAFM")
        f.write(struct.pack("<ii", 2, len(blob)))
        f.write(blob)
        for n in names:
            f.write(sd[n].detach().float().numpy().astype("<f2").tobytes())
    print(f"{dst}: {sum(sd[n].numel() for n in names)/1e6:.2f}M weights")
    for n in names: sd[n].copy_(sd[n].half().float())      # the app sees the 16-bit numbers: so do the parity cases
    return m, vocab


CASES = [("Καλημέρα σε όλους ", 0, 8), ("Θα σε παρω τηλέφωνο αύριο", 6, 10), ("Το σπιτι μου είναι μακριά", 3, 8),
         ("Ήταν πολύ καλη ταινία.", 10, 14), ("Στειλε μου το report", 0, 6), ("Η ομάδα τυο πανεπιστημίου", 8, 11),
         ("Πήγαμε στην θαλασα", 12, 18), ("Good morning, how are you?", 14, 17), ("Το 1998 ήρθε.", 3, 7)]


def tiny(src, dst, out):
    """A small CC2 with random weights and the real alphabet, and its scores on CASES: the C# parity test."""
    vocab = torch.load(src, map_location="cpu", weights_only=False)["vocab"]
    torch.manual_seed(1)
    cfg = dict(vocab_size=len(vocab), hidden=48, layers=2, enc=24, dec=32, emb=16, head=20)
    m = CC2(**cfg)
    with torch.no_grad():                                   # sharper than the default start, so the beams differ
        for n, p in m.named_parameters():
            if p.dim() >= 2 and not n.startswith(("embed", "rnn", "out")): p.mul_(3.0)
    torch.save({"config": cfg, "vocab": vocab, "model": m.state_dict()}, dst + ".pt")
    m, vocab = export(dst + ".pt", dst)
    rows = []
    for text, s, e in CASES:
        lp, cands = scores(m, vocab, text, s, e)
        tag, joint = tagger(m, vocab, text, s, e)
        rows.append({"text": text, "start": s, "end": e, "typed": lp, "beam": cands, "tag": tag, "joint": joint,
                     "agree": {str(g): agree(m, vocab, text, s, e, g) for g in (-99.0, -2.0, 0.0)}})
    json.dump(rows, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1)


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
            fix, guess, d = judge(m, vocab, text, s, e, 2.0)
            both = agree(m, vocab, text, s, e) if hasattr(m, "act") else None
            rows.append({"text": text, "start": s, "end": e, "margin": 2.0, "fix": fix, "guess": guess, "d": d, "agree": both})
            print(f"{text[s:e]!r:16} -> fix {fix!r:16} guess {guess!r:16} {d:+.2f}  agree {both!r}")
        json.dump(rows, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main()
