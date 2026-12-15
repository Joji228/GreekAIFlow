"""Tuning spelling mode offline.

  python3 -m gaf.spelltune dump MODEL.pt SPLIT OUT.jsonl [--shard i/n]
      For every Greek word of the spelling test sets (spell_fix, spell_ok, el_ok): its candidate fixes and the
      model's score for each, in the context of the sentence typed so far. Slow (the model); run once, in shards.
  python3 -m gaf.spelltune sweep DUMP.jsonl [DUMP2.jsonl ...]
      Tries decision rules on the dump in seconds, on two halves of the sentences (tune on one, check on the other).

A sentence counts as right when every word decision in it is right, as in the full evaluation.
"""
import argparse, json, sys
from collections import defaultdict
from pathlib import Path
from . import spelling
from .data import SETS

SPELL_SETS = ("spell_fix", "spell_ok", "el_ok")
NEED_ACCENT = False

def split_token(tok):
    a, b = 0, len(tok)
    while a < b and not tok[a].isalpha():
        a += 1
    while b > a and not tok[b - 1].isalpha():
        b -= 1
    return tok[:a], tok[a:b], tok[b:]

def dump(args):
    import torch
    from .model import load
    from .engine import Scorer
    torch.set_num_threads(1)
    model, vocab = load(args.model)
    scorer = Scorer(model, vocab)
    shard, shards = map(int, args.shard.split("/"))
    n = 0
    with open(args.out, "w", encoding="utf-8") as out:
        for name in SPELL_SETS:
            for line in open(SETS / f"{args.split}_{name}.jsonl", encoding="utf-8"):
                case = json.loads(line)
                n += 1
                if n % shards != shard:
                    continue
                typed = case.get("typed", case["text"]).split(" ")
                gold = case["text"].split(" ")
                words = []
                for i, (t, g) in enumerate(zip(typed, gold)):
                    pre, core, post = split_token(t)
                    cands = spelling.candidates(core)
                    if len(cands) < 2:
                        continue
                    context = " ".join(typed[:i]) + (" " if i else "")
                    tail = " " if i < len(typed) - 1 else ""
                    scores = scorer.score(context, [pre + c + post + tail for c in cands])
                    # The same, judged one word later: with the next word as typed after it.
                    nxt = (typed[i + 1] + (" " if i + 2 < len(typed) else "")) if i + 1 < len(typed) else ""
                    later = scorer.score(context, [pre + c + post + tail + nxt for c in cands]) if nxt else scores
                    words.append({"i": i, "typed": core, "gold": split_token(g)[1], "prev": typed[i - 1] if i else "",
                                  "cands": cands, "scores": [round(s, 3) for s in scores],
                                  "later": [round(s, 3) for s in later]})
                out.write(json.dumps({"id": case["id"], "set": name, "n_tokens": len(typed), "words": words},
                                     ensure_ascii=False) + "\n")

# ---------------------------------------------------------------- decision rules

VOWEL_GROUPS = lambda w: len(spelling.groups(spelling.plain(w.lower())))

def kind(typed, cand):
    """accent_add: typed had no accent; accent_move: accent elsewhere; letters: a vowel sound respelled."""
    if spelling.plain(typed.lower()) != spelling.plain(cand.lower()):
        return "letters"
    return "accent_add" if spelling.plain(typed) == typed else "accent_move"

def sentence_start(prev):
    return prev == "" or prev.endswith((".", "!", ";", "?", ":", "…", "»", "\""))

def features(w, field="scores"):
    """Per candidate fix: (kind, gain in nats over the word as typed, candidate). Computed once per word."""
    typed, cands, scores = w["typed"], w["cands"], w.get(field, w["scores"])
    mono = VOWEL_GROUPS(typed) < 2
    name = typed[:1].isupper() and not sentence_start(w["prev"])
    out = []
    for c, s in zip(cands[1:], scores[1:]):
        k = kind(typed, c)
        if k == "accent_add" and mono:
            k = "accent_add_mono"
        if NEED_ACCENT and spelling.plain(c) == c and VOWEL_GROUPS(c) >= 2:
            continue   # a word of two or more syllables is written with an accent: never "fix" to one without
        out.append((k, s - scores[0], c))
    return name, out

def decide(w, p):
    """The word the engine leaves on screen under rule parameters p."""
    field = "later" if p.get("later") else "scores"
    key = "_f" + field
    if key not in w:
        w[key] = features(w, field)
    name, cands = w[key]
    # A capital letter in mid-sentence is probably a name: the model knows names poorly, so ask for more.
    extra = p.get("name_extra", 0.0) if name else 0.0
    best, best_gain = w["typed"], 0.0
    # Accent placement: how far the best accented spelling of the same letters leads the second best.
    adds = sorted((g for k, g, c in cands if k == "accent_add"), reverse=True)
    lead = adds[0] - adds[1] if len(adds) > 1 else 99.0
    for k, gain, c in cands:
        m = p.get(k, p["accent_add"]) + extra
        if k == "accent_add" and "place" in p:
            # Polysyllables are written with an accent: once the accent's place is clear, ask little over no accent.
            ok = gain > m and gain == adds[0] and lead > p["place"]
            over = gain - m + 100 if ok else -1     # a clear placement beats other kinds of fix
        else:
            over = gain - m
        if over > best_gain:
            best, best_gain = c, over
    return best

def evaluate(rows, p):
    right = defaultdict(int)
    total = defaultdict(int)
    for r in rows:
        total[r["set"]] += 1
        right[r["set"]] += all(decide(w, p) == w["gold"] for w in r["words"])
    return {k: right[k] / total[k] for k in total}

def load_rows(paths):
    rows = []
    for p in paths:
        rows += [json.loads(l) for l in open(p, encoding="utf-8")]
    return rows

def show(label, res):
    print(f"{label:<60} fix {res.get('spell_fix', 0):.2%}  ok {res.get('spell_ok', 0):.2%}  el_ok {res.get('el_ok', 0):.2%}")

def sweep(args):
    global NEED_ACCENT
    NEED_ACCENT = args.need_accent
    rows = load_rows(args.dumps)
    half = lambda r, h: (int(r["id"].rsplit("-", 1)[1]) % 2) == h
    tune = [r for r in rows if half(r, 0)]
    check = [r for r in rows if half(r, 1)]
    print(f"{len(rows)} sentences ({len(tune)} to tune on, {len(check)} to check on)")
    current = {"accent_add": 5.0, "accent_move": 5.0, "letters": 5.0}
    show("current (5 nats for everything), tune half", evaluate(tune, current))

    # How often each kind of change is the right one, by gain: where should each margin sit?
    stats = defaultdict(lambda: defaultdict(lambda: [0, 0]))   # kind -> gain bucket -> [right, wrong]
    for r in tune:
        for w in r["words"]:
            cands, scores = w["cands"], w["scores"]
            j = max(range(1, len(cands)), key=lambda k: scores[k])
            gain = scores[j] - scores[0]
            if gain <= 0:
                continue
            k = kind(w["typed"], cands[j])
            if k == "accent_add" and VOWEL_GROUPS(w["typed"]) < 2:
                k = "accent_add_mono"
            if w["typed"][:1].isupper() and not sentence_start(w["prev"]):
                k += "+name?"
            b = min(int(gain), 12)
            stats[k][b][0 if cands[j] == w["gold"] else 1] += 1
    for k in sorted(stats):
        print(f"\n{k}: best alternative's gain in nats -> right fixes / wrong fixes")
        print("  " + "  ".join(f"{b}+:{v[0]}/{v[1]}" for b, v in sorted(stats[k].items())))

    if args.grid:
        best = None
        adds = (-2.0, -1.0, 0.0, 0.5, 1.0, 1.5, 2.0, 3.0) if args.place else (1.0, 1.5, 2.0, 2.5, 3.0, 3.5, 4.0, 5.0)
        places = (0.0, 0.5, 1.0, 2.0, 3.0) if args.place else (None,)
        for add, place in [(a, pl) for a in adds for pl in places]:
            for move in ((9.0, 11.0, 14.0, 99.0) if args.place else (5.0, 7.0, 9.0, 11.0, 14.0, 99.0)):
                for letters in ((8.0, 9.0, 10.0, 12.0) if args.place else (6.0, 7.0, 8.0, 9.0, 10.0, 12.0)):
                    for mono in (99.0,) if args.place else (add, 99.0):
                        for names in (0.0, 3.0, 6.0, 99.0):
                            p = {"accent_add": add, "accent_move": move, "letters": letters,
                                 "accent_add_mono": mono, "name_extra": names, "later": args.later}
                            if place is not None:
                                p["place"] = place
                            res = evaluate(tune, p)
                            # keep correct text safe first: at most as many changed sentences as the floor allows
                            if res["spell_ok"] < args.ok_floor or res["el_ok"] < args.ok_floor:
                                continue
                            if best is None or res["spell_fix"] > best[0]["spell_fix"]:
                                best = (res, p)
        if best:
            show(f"best on tune half with ok >= {args.ok_floor:.1%}", best[0])
            print(best[1])
            show("same rule, check half", evaluate(check, best[1]))
            show("current rule, check half", evaluate(check, current))
            shown = 0
            for r in check:
                for w in r["words"]:
                    got = decide(w, best[1])
                    if got != w["gold"] and shown < args.misses:
                        shown += 1
                        print(f"  {r['set']:<9} typed {w['typed']:<16} wanted {w['gold']:<16} got {got:<16} after «{w['prev']}»")

def main():
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    d = sub.add_parser("dump")
    d.add_argument("model"); d.add_argument("split"); d.add_argument("out")
    d.add_argument("--shard", default="0/1")
    s = sub.add_parser("sweep")
    s.add_argument("dumps", nargs="+")
    s.add_argument("--grid", action="store_true")
    s.add_argument("--ok_floor", type=float, default=0.98)
    s.add_argument("--need_accent", action="store_true", help="fixes of 2+ syllables must have an accent")
    s.add_argument("--place", action="store_true", help="unaccented polysyllables: decide where the accent goes")
    s.add_argument("--later", action="store_true", help="decide one word later, with the next word as context")
    s.add_argument("--misses", type=int, default=0, help="print this many wrong decisions of the best rule (check half)")
    args = ap.parse_args()
    dump(args) if args.cmd == "dump" else sweep(args)

if __name__ == "__main__":
    main()
