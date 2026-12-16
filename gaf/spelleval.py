"""Scores Epsilon 1 Spellcheck (gaf/spellnet.py) on the spelling test sets, the way the app would use it:
each Greek word is judged when the word after it ends, with the text before it as already fixed.

    python3 -m gaf.spelleval MODEL.pt [--sure 0.5] [--lookahead 1] [--limit N] SET.jsonl ... > OUT.jsonl

Writes {"id", "got"} lines like the C# test runner, so gaf.score and the charts read them the same way.
"""
import argparse, json, sys, time
import numpy as np
import torch
from .spellnet import load, label_probs, fix_span, is_greek, strip, syllables, WORD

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

def fix_many_now(model, vocab, typed, sure=0.5, context=160, batch=512):
    """As the app does it: when a word ends, an accent missing from a word of two syllables or more is added at
    once (if the model is sure); when the next word ends, the word is judged again with it, for everything else.
    The last word is judged with nothing after it (the app does this when typing stops)."""
    spans = [[(m.start(), m.end()) for m in WORD.finditer(t)] for t in typed]
    shown = [[t[s:e] for s, e in sp] for t, sp in zip(typed, spans)]
    gaps = [[t[(sp[j - 1][1] if j else 0):sp[j][0]] for j in range(len(sp))] for t, sp in zip(typed, spans)]

    def left(i, j):
        return "".join(gaps[i][m] + shown[i][m] for m in range(j)) + gaps[i][j]

    def touchable(w):
        return all(is_greek(c) for c in w) and not w.isupper()

    def run(jobs, accept):
        for b in range(0, len(jobs), batch):
            part = jobs[b:b + batch]
            probs = label_probs(model, vocab, [x[2] for x in part])
            for (i, j, window, off), p in zip(part, probs):
                word = shown[i][j]
                fixed = fix_span(window, p, off, off + len(word), sure)
                if fixed != word and accept(word, fixed):
                    shown[i][j] = fixed

    for k in range(max((len(sp) for sp in spans), default=0) + 1):
        later = []   # word k-1, now that word k has ended (or with nothing after it, at the end)
        for i, t in enumerate(typed):
            j = k - 1
            if j < 0 or j >= len(spans[i]) or not touchable(shown[i][j]):
                continue
            l = left(i, j)[-context:]
            nxt = gaps[i][k] + shown[i][k] if k < len(spans[i]) else ""
            later.append((i, j, l + shown[i][j] + nxt, len(l)))
        run(later, lambda w, f: True)
        now = []     # word k, as soon as it ends
        for i, t in enumerate(typed):
            if k >= len(spans[i]) or not touchable(shown[i][k]):
                continue
            l = left(i, k)[-context:]
            now.append((i, k, l + shown[i][k], len(l)))
        run(now, lambda w, f: strip(w) == w and strip(f) == w and syllables(w.lower()) >= 2)
    out = []
    for i, t in enumerate(typed):
        tail = t[spans[i][-1][1]:] if spans[i] else t
        out.append("".join(g + w for g, w in zip(gaps[i], shown[i])) + tail)
    return out

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("model")
    ap.add_argument("sets", nargs="+")
    ap.add_argument("--sure", type=float, default=0.5)
    ap.add_argument("--lookahead", type=int, default=1, help="words seen after the word; -1: accents at once, the rest one word later")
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
    texts = [r.get("typed", r["text"]) for r in rows]
    got = (fix_many_now(model, vocab, texts, a.sure, a.context) if a.lookahead < 0
           else fix_many(model, vocab, texts, a.sure, a.lookahead, a.context))
    for r, g in zip(rows, got):
        print(json.dumps({"id": r["id"], "got": g}, ensure_ascii=False))
    words = sum(len(WORD.findall(r.get("typed", r["text"]))) for r in rows)
    print(f"{len(rows)} sentences, {words} words in {time.time() - t0:.0f} s", file=sys.stderr)

if __name__ == "__main__":
    main()
