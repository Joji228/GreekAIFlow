"""Scores Epsilon 1 Spellcheck (gaf/spellnet.py) on the spelling test sets, the way the app would use it:
each Greek word is judged when the word after it ends, with the text before it as already fixed.

    python3 -m gaf.spelleval MODEL.pt [--sure 0.5] [--lookahead 1] [--limit N] SET.jsonl ... > OUT.jsonl

Writes {"id", "got"} lines like the C# test runner, so gaf.score and the charts read them the same way.
"""
import argparse, json, sys, time
import numpy as np
import torch
from .spellnet import load, label_probs, fix_span, is_greek, WORD

def fix_many(model, vocab, typed, sure=0.5, lookahead=1, context=160, batch=512):
    """fix_sentence for many sentences at once: word k of every sentence in one batch."""
    spans = [[(m.start(), m.end()) for m in WORD.finditer(t)] for t in typed]
    out = [[] for _ in typed]
    done = [0] * len(typed)
    for k in range(max((len(s) for s in spans), default=0)):
        jobs = []
        for i, t in enumerate(typed):
            if k >= len(spans[i]):
                continue
            s, e = spans[i][k]
            word = t[s:e]
            left = "".join(out[i]) + t[done[i]:s]
            if not (all(is_greek(c) for c in word) and not word.isupper()):
                out[i] += [t[done[i]:s], word]; done[i] = e
                continue
            right_end = spans[i][min(k + lookahead, len(spans[i]) - 1)][1] if lookahead else e
            window = left[-context:] + t[s:right_end]
            jobs.append((i, s, e, window, len(left[-context:])))
        for b in range(0, len(jobs), batch):
            part = jobs[b:b + batch]
            probs = label_probs(model, vocab, [j[3] for j in part])
            for (i, s, e, window, off), p in zip(part, probs):
                t = typed[i]
                out[i] += [t[done[i]:s], fix_span(window, p, off, off + (e - s), sure)]
                done[i] = e
    return ["".join(o) + t[d:] for o, t, d in zip(out, typed, done)]

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("model")
    ap.add_argument("sets", nargs="+")
    ap.add_argument("--sure", type=float, default=0.5)
    ap.add_argument("--lookahead", type=int, default=1)
    ap.add_argument("--limit", type=int, default=0)
    ap.add_argument("--threads", type=int, default=1)
    ap.add_argument("--context", type=int, default=160, help="letters of already-typed text the model sees")
    a = ap.parse_args()
    torch.set_num_threads(a.threads)
    model, vocab = load(a.model)
    rows = [json.loads(l) for f in a.sets for l in open(f)]
    if a.limit:
        by_set = {}
        for r in rows:
            by_set.setdefault(r["set"], []).append(r)
        rows = [r for v in by_set.values() for r in v[:a.limit]]
    t0 = time.time()
    got = fix_many(model, vocab, [r.get("typed", r["text"]) for r in rows], a.sure, a.lookahead, a.context)
    for r, g in zip(rows, got):
        print(json.dumps({"id": r["id"], "got": g}, ensure_ascii=False))
    words = sum(len(WORD.findall(r.get("typed", r["text"]))) for r in rows)
    print(f"{len(rows)} sentences, {words} words in {time.time() - t0:.0f} s", file=sys.stderr)

if __name__ == "__main__":
    main()
