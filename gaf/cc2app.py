"""CC2 for the app: export to .gafm, and the reference for the C# writer (src/GreekAIFlow.Core/WriterHead.cs).

CC2 (tools/kaggle/cc2.py) is one model: a GRU trunk that reads every typed character (the app's keyboard model) and a
word writer (gaf/writer.py) that, when a word ends, writes it as it should be. The app keeps the word as typed unless
the best word the writer can write is more likely than the typed one by a margin (in log-probability).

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
BEAM = 4


class CC2(nn.Module):
    def __init__(self, vocab_size, hidden, layers, enc=256, dec=256, emb=64, **_):
        super().__init__()
        self.embed = nn.Embedding(vocab_size, hidden)
        self.rnn = nn.GRU(hidden, hidden, layers, batch_first=True)
        self.out = nn.Linear(hidden, vocab_size)
        self.writer = WordWriter(vocab_size, hidden, enc, dec, emb)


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
    names = [n for n in TRUNK + HEAD if n in sd]
    cfg = {k: config[k] for k in ("vocab_size", "hidden", "layers", "enc", "dec", "emb") if k in config}
    header = {"config": dict(cfg, kind="cc2", dtype="f16", beam=BEAM), "vocab": vocab,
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
    cfg = dict(vocab_size=len(vocab), hidden=48, layers=2, enc=24, dec=32, emb=16)
    m = CC2(**cfg)
    with torch.no_grad():                                   # sharper than the default start, so the beams differ
        for n, p in m.writer.named_parameters():
            if p.dim() >= 2: p.mul_(3.0)
    torch.save({"config": cfg, "vocab": vocab, "model": m.state_dict()}, dst + ".pt")
    m, vocab = export(dst + ".pt", dst)
    rows = []
    for text, s, e in CASES:
        lp, cands = scores(m, vocab, text, s, e)
        rows.append({"text": text, "start": s, "end": e, "typed": lp, "beam": cands})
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
            rows.append({"text": text, "start": s, "end": e, "margin": 2.0, "fix": fix, "guess": guess, "d": d})
            print(f"{text[s:e]!r:16} -> fix {fix!r:16} guess {guess!r:16} {d:+.2f}")
        json.dump(rows, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main()
