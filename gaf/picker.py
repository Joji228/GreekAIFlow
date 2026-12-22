"""The picker: chooses among the typo search's candidates (or keeps the typed word). A tiny network over a few
numbers per candidate, learned from real typos; its weights are written into the C# engine.

    GreekAIFlowBench MODEL ... --search_dump dump.tsv TYPOS.jsonl       # collect
    python -m gaf.picker TYPOS.jsonl dump.tsv [...]                     # learn, writes PickerWeights.cs
    python -m gaf.picker --big TYPOS.jsonl dump.tsv [...]               # for a big keyboard model (768 wide or more)

tools/train_picker.py does all of it in one command. The scores a model gives differ with its size, so a picker
learned with one model judges badly with a much bigger one: there are two sets of weights.

TYPOS.jsonl holds the sentences that were typed ({"id", "text", "typed"}).
"""
import json, sys, unicodedata
from pathlib import Path
import torch
import torch.nn as nn

P = '.,;:!?«»()"\'…-·[]'
COSTS = [2.0, 3.5, 4.5, 6.5, 4.5, 3.5, 4.5, 3.5, 4.0]   # TypoSearch.Costs
HIDDEN = 24
CORE = Path(__file__).resolve().parent.parent / "src" / "GreekAIFlow.Core"

def bare(s):
    return "".join(c for c in unicodedata.normalize("NFD", s) if c not in "\u0301\u0308").lower()

def features(core, tail, cands):
    """One row of numbers per candidate: the same, in the same order, as TypoSearch.Features in C#."""
    typed = next(c for c in cands if c[0] == core)
    scores = [c[1] + c[2] - sum(k * x for k, x in zip(c[3], COSTS)) for c in cands]
    best = max(range(len(cands)), key=scores.__getitem__)
    surprise = -typed[1] / len(core) / 3
    next_word = float(any(ch.isalpha() for ch in tail))
    rows = []
    for i, (word, lm, after, slips) in enumerate(cands):
        other = float(word != core)
        clip = lambda v: max(-40.0, min(40.0, v)) / 5
        rows.append([clip(lm + after - typed[1] - typed[2]), clip(lm - typed[1]), clip(after - typed[2]), *[float(k) for k in slips],
                     1 - other, other * surprise, other * min(len(core), 12) / 10, other * float(core[0].isupper()),
                     other * next_word, float(i == best), sum(k * x for k, x in zip(slips, COSTS)) / 5])
    return rows

def read(sentences, dumps):
    rows = {r["id"]: r for r in (json.loads(l) for l in open(sentences, encoding="utf-8"))}
    data = []   # (features, index of the right candidate, index of the typed word, was a typo)
    missed = 0
    for path in dumps:
        for line in open(path, encoding="utf-8", errors="ignore"):
            if not line.endswith("\n"): continue          # a file still being written
            case, core, tail, *cs = line.rstrip("\n").split("\t")
            r = rows.get(case)
            if r is None: continue
            cands = []
            for c in cs:
                word, lm, after, slips = c.split("|")
                packed = int(slips, 16)
                cands.append((word, float(lm), float(after), [(packed >> (4 * k)) & 15 for k in range(len(COSTS))]))
            typed, right = r["typed"].split(" "), r["text"].split(" ")
            want = None
            for t, g in zip(typed, right):
                t, g = t.strip(P), g.strip(P)
                if t != g and bare(core) == bare(t): want = g
            typo = want is not None and want != core
            if want is None:
                if not any(bare(core) == bare(g.strip(P)) for g in right): continue   # not a word of the sentence
                want = core
            words = [c[0] for c in cands]
            if want not in words: missed += 1; continue
            data.append((features(core, tail, cands), words.index(want), words.index(core), typo))
    return data, missed

class Picker(nn.Module):
    def __init__(self, n):
        super().__init__()
        self.a, self.b, self.line = nn.Linear(n, HIDDEN), nn.Linear(HIDDEN, 1), nn.Linear(n, 1, bias=False)

    def forward(self, x):
        return (self.b(torch.tanh(self.a(x))) + self.line(x)).squeeze(-1)

def pack(data):
    m, n = max(len(d[0]) for d in data), len(data[0][0][0])
    x, mask = torch.zeros(len(data), m, n), torch.zeros(len(data), m, dtype=torch.bool)
    for i, d in enumerate(data):
        x[i, :len(d[0])] = torch.tensor(d[0]); mask[i, :len(d[0])] = True
    y = torch.tensor([d[1] for d in data]); typed = torch.tensor([d[2] for d in data]); typo = torch.tensor([d[3] for d in data])
    return x, mask, y, typed, typo

@torch.no_grad()
def report(net, packed, margins=(0.0, 0.5, 1.0, 2.0, 3.0, 4.0)):
    x, mask, y, typed, typo = packed
    s = net(x).masked_fill(~mask, -1e9)
    best, choice = s.max(1)
    gain = best - s.gather(1, typed[:, None]).squeeze(1)
    for m in margins:
        got = torch.where((choice != typed) & (gain > m), choice, typed)
        fixed = (got[typo] == y[typo]).float().mean(); hurt = (got[~typo] != typed[~typo]).float().mean()
        print(f"  margin {m}: typos fixed {fixed:.1%} of those searched, correct words changed {hurt:.2%} of those searched")

def write(net, name):
    num = lambda t: ", ".join(f"{v:.6g}f" for v in t.flatten().tolist())
    (CORE / f"{name}.cs").write_text(f"""// Written by gaf/picker.py: the weights of the typo search's picker. Do not edit by hand.
namespace GreekAIFlow;

internal static class {name}
{{
    public const int Inputs = {net.a.in_features}, Hidden = {HIDDEN};
    public static readonly float[] A = {{ {num(net.a.weight)} }};
    public static readonly float[] ABias = {{ {num(net.a.bias)} }};
    public static readonly float[] B = {{ {num(net.b.weight)} }};
    public static readonly float[] Line = {{ {num(net.line.weight)} }};
}}
""", encoding="utf-8")

def main():
    torch.manual_seed(0)
    name = "PickerWeightsBig" if "--big" in sys.argv else "PickerWeights"
    files = [a for a in sys.argv[1:] if a != "--big"]
    data, missed = read(files[0], files[1:])
    g = torch.Generator().manual_seed(1)
    order = torch.randperm(len(data), generator=g).tolist()
    held = [data[i] for i in order[:len(data) // 10]]
    train = [data[i] for i in order[len(data) // 10:]]
    print(f"{len(data)} searched words ({sum(d[3] for d in data)} typos); right word not among the candidates for {missed}")
    x, mask, y, typed, typo = pack(train)
    net = Picker(x.shape[2])
    opt = torch.optim.AdamW(net.parameters(), lr=0.01, weight_decay=0.01)
    sch = torch.optim.lr_scheduler.CosineAnnealingLR(opt, 30 * (len(train) // 512 + 1))
    for epoch in range(30):
        for part in torch.randperm(len(train), generator=g).split(512):
            s = net(x[part]).masked_fill(~mask[part], -1e9)
            loss = nn.functional.cross_entropy(s, y[part])
            opt.zero_grad(); loss.backward(); opt.step(); sch.step()
    print("words held out from the learning:")
    report(net, pack(held))
    write(net, name)
    print("wrote", CORE / f"{name}.cs")

if __name__ == "__main__":
    main()
