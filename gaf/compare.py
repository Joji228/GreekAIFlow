"""Head-to-head of Greek AI Flow and GreekReFlow on the same test sentences: a table and a chart.

Usage: python3 -m gaf.compare SPLIT --ai RESULTS.jsonl [...] [--ai_spell RESULTS.jsonl] --ref GREEKREFLOW.jsonl
                              [--out chart.png] [--md table.md]
--ai       Greek AI Flow results with spelling fixes off (any split of the sets over several files)
--ai_spell Greek AI Flow results with spelling fixes on (spell_fix, spell_ok, and el_ok as "correct Greek")
--ref      GreekReFlow results on the same split

Only sentences both engines ran are compared. Two panels, one measure each: sentences exactly right and words right.
"""
import argparse, json, math
from pathlib import Path
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
from .score import score, ORDER

plt.rcParams["font.family"] = ["Inter", "DejaVu Sans"]
INK, INK2, GRID, SURFACE = "#1F1A17", "#6B6460", "#ECE5DC", "#ffffff"   # Greek AI Flow palette: black glaze, stone, warm grid
AI, REF = "#D9652F", "#A8A09A"   # clay for Greek AI Flow, stone grey for the baseline

NAMES = {
    "el_on_en": "Greek typed on the English keyboard",
    "en_on_el": "English typed on the Greek keyboard",
    "mixed": "Greek and English in one sentence",
    "el_ok": "Greek typed correctly (must stay)",
    "en_ok": "English typed correctly (must stay)",
    "greeklish": "Greeklish to Greek",
    "spell_fix": "Greek spelling mistakes (spelling on)",
    "spell_ok": "Correct Greek (spelling on, must stay)",
    "el_ok_spell": "Greek typed correctly (spelling on)",
}

def pct(x):
    """One decimal, but never a perfect 100.0% unless it is one."""
    v = math.floor(x * 1000 + 0.5 + 1e-9) / 10   # half up, as people round
    return f"{99.9 if v >= 100 and x < 1 else v:.1f}%"

def merged(split, paths, rename=None):
    """Scores of several result files; with rename, set names are mapped (el_ok -> el_ok_spell)."""
    out = {}
    for p in paths:
        for name, s in score(split, p).items():
            out.setdefault((rename or {}).get(name, name), s)
    return out

def same_cases(split, ai_paths, ref_path):
    """Restricts the reference results to the ids the AI engine ran (it may have run fewer)."""
    ids = set()
    for p in ai_paths:
        ids |= {json.loads(l)["id"] for l in open(p, encoding="utf-8")}
    rows = [l for l in open(ref_path, encoding="utf-8") if json.loads(l)["id"] in ids]
    tmp = Path(ref_path).with_suffix(".same.jsonl")
    tmp.write_text("".join(rows), encoding="utf-8")
    return tmp

def table(ai, ref):
    order = [k for k in ORDER + ["el_ok_spell"] if k in ai]
    lines = ["| Test set | Sentences | Greek AI Flow: sentences right | GreekReFlow: sentences right | Greek AI Flow: words right | GreekReFlow: words right |",
             "|---|---|---|---|---|---|"]
    for k in order:
        a, r = ai[k], ref.get("el_ok" if k == "el_ok_spell" else k)
        if r is None:
            continue
        best = lambda x, y: (f"**{x:.2%}**", f"{y:.2%}") if x > y else (f"{x:.2%}", f"**{y:.2%}**") if y > x else (f"{x:.2%}", f"{y:.2%}")
        se, sr = best(a["exact"], r["exact"])
        we, wr = best(a["words"], r["words"])
        lines.append(f"| {NAMES[k]} | {a['sentences']:,} | {se} | {sr} | {we} | {wr} |")
    return "\n".join(lines), order

def chart(ai, ref, order, out, split):
    order = [k for k in order if ref.get("el_ok" if k == "el_ok_spell" else k)]
    n = len(order)
    fig, axes = plt.subplots(1, 2, figsize=(13, 1.0 + 0.62 * n + 1.3), facecolor=SURFACE, sharey=True)
    h = 0.36
    for ax, key, title in ((axes[0], "exact", "Sentences exactly right"), (axes[1], "words", "Words right")):
        for i, k in enumerate(order):
            a, r = ai[k][key], ref["el_ok" if k == "el_ok_spell" else k][key]
            y = n - 1 - i
            for val, dy, color in ((a, h / 2, AI), (r, -h / 2, REF)):
                ax.barh(y + dy, val, height=h * 0.92, color=color)
                ax.text(val + 0.012, y + dy, pct(val), va="center", ha="left", fontsize=10, color=INK)
        ax.set_xlim(0, 1.13)
        ax.set_xticks([0, 0.25, 0.5, 0.75, 1.0])
        ax.xaxis.set_major_formatter(matplotlib.ticker.PercentFormatter(1.0, decimals=0))
        ax.grid(axis="x", color=GRID, linewidth=0.8)
        ax.set_axisbelow(True)
        for side in ("top", "right", "left"):
            ax.spines[side].set_visible(False)
        ax.spines["bottom"].set_color(GRID)
        ax.tick_params(colors=INK2, labelsize=10, length=0)
        ax.set_title(title, loc="left", fontsize=12, color=INK, pad=10)
    axes[0].set_yticks(range(n))
    axes[0].set_yticklabels([NAMES[k] for k in reversed(order)], fontsize=10.5, color=INK)
    top = 1 - 0.95 / fig.get_figheight()
    fig.text(0.015, 1 - 0.25 / fig.get_figheight(), f"Greek AI Flow vs GreekReFlow · the same held-out sentences ({split} split)",
             fontsize=13, color=INK, va="top")
    fig.text(0.015, 1 - 0.62 / fig.get_figheight(), "■ Greek AI Flow", fontsize=11, color=AI, va="top")
    fig.text(0.125, 1 - 0.62 / fig.get_figheight(), "■ GreekReFlow", fontsize=11, color=REF, va="top")
    fig.subplots_adjust(left=0.25, right=0.985, top=top - 0.02, bottom=0.55 / fig.get_figheight(), wspace=0.08)
    fig.savefig(out, dpi=200, facecolor=SURFACE)

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("split")
    ap.add_argument("--ai", nargs="+", required=True)
    ap.add_argument("--ai_spell", nargs="*", default=[])
    ap.add_argument("--ref", required=True)
    ap.add_argument("--out", default="")
    ap.add_argument("--md", default="")
    args = ap.parse_args()
    ai = merged(args.split, args.ai)
    if args.ai_spell:
        ai.update({k: v for k, v in merged(args.split, args.ai_spell, {"el_ok": "el_ok_spell"}).items()})
    ref = merged(args.split, [same_cases(args.split, args.ai + args.ai_spell, args.ref)])
    md, order = table(ai, ref)
    print(md)
    if args.md:
        Path(args.md).write_text(md + "\n", encoding="utf-8")
    if args.out:
        chart(ai, ref, order, args.out, args.split)
        print(args.out)

if __name__ == "__main__":
    main()
