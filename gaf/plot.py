"""Training progress charts from runs/NAME/log.csv and eval.csv.

Usage: python3 -m gaf.plot NAME [OUT.png]
Two panels, one measure each (no shared axis): how well the model predicts text (bits per character,
lower is better), and the two task checks (higher is better).
"""
import csv, json, sys
from pathlib import Path
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
plt.rcParams["font.family"] = ["Inter", "DejaVu Sans"]

ROOT = Path(__file__).resolve().parent.parent
INK, INK2, GRID, SURFACE = "#1F1A17", "#6B6460", "#ECE5DC", "#ffffff"   # Greek AI Flow palette: black glaze, stone, warm grid
SLOT1, SLOT2 = "#D9652F", "#4A3F39"   # clay and dark glaze, from the Greek AI Flow palette

def rows(path):
    if not path.exists():
        return []
    with open(path) as f:
        return [{k: float(v) for k, v in r.items()} for r in csv.DictReader(f)]

def style(ax, ylabel):
    ax.set_facecolor(SURFACE)
    for side in ("top", "right"):
        ax.spines[side].set_visible(False)
    for side in ("left", "bottom"):
        ax.spines[side].set_color(GRID)
    ax.tick_params(colors=INK2, labelsize=10, length=0)
    ax.grid(axis="y", color=GRID, linewidth=0.8)
    ax.set_axisbelow(True)
    ax.set_xlabel("characters of text read (millions)", color=INK2, fontsize=10)
    ax.set_ylabel(ylabel, color=INK2, fontsize=10)

def end_labels(ax, items, gap=0.075):
    """Dot and label at the end of each line. Labels that would touch are pushed apart vertically
    (gap is a share of the y-axis height), with a thin leader back to their dot."""
    lo, hi = ax.get_ylim()
    need = gap * (hi - lo)
    items = sorted(items, key=lambda t: t[1])
    placed = []
    for x, y, text, color in items:
        ly = max(y, placed[-1] + need) if placed else y
        placed.append(ly)
    over = placed[-1] - (hi - need / 2) if placed else 0
    if over > 0:
        placed = [p - over for p in placed]
    for (x, y, text, color), ly in zip(items, placed):
        ax.plot([x], [y], "o", color=color, markersize=6, markeredgecolor=SURFACE, markeredgewidth=2, zorder=5, clip_on=False)
        ax.annotate(text, (x, y), xytext=(x, ly), textcoords="data", va="center", ha="left", fontsize=10, color=color,
                    annotation_clip=False)

def main():
    name = sys.argv[1]
    run = ROOT / "runs" / name
    out = Path(sys.argv[2]) if len(sys.argv) > 2 else run / "progress.png"
    cfg = json.load(open(run / "config.json"))
    log, ev = rows(run / "log.csv"), rows(run / "eval.csv")
    total = cfg["steps"] * cfg["batch"] * cfg["seq"] / 1e6

    fig, (a1, a2) = plt.subplots(1, 2, figsize=(13, 5.4), facecolor=SURFACE)
    done = log[-1]["chars"] / 1e6 if log else 0
    digits = 0 if total >= 20 else 1
    fig.text(0.015, 0.965, f"Greek AI Flow · run “{name}” · {cfg['params']/1e6:.1f}M parameters · "
             f"{done:.{digits}f}M of {total:.{digits}f}M characters read ({done/total:.0%})",
             fontsize=13, color=INK, va="top")
    if ev:
        e = ev[-1]
        fig.text(0.015, 0.905, f"Latest check: {e['dev_bpc']:.2f} bits per character on held-out text · "
                 f"right keyboard reading {e['layout_acc']:.1%} · right accent {e['accent_acc']:.1%}",
                 fontsize=11, color=INK2, va="top")
    pad = total * 0.30   # room on the right for the end labels

    style(a1, "bits per character (lower is better)")
    a1.set_title("How well it predicts text", loc="left", fontsize=12, color=INK, pad=12)
    labels = []
    if log:
        # Smooth the training curve a little: it is noisy step to step.
        xs = [r["chars"] / 1e6 for r in log]
        ys = [r["train_bpc"] for r in log]
        k = 8
        sm = [sum(ys[max(0, i - k):i + 1]) / len(ys[max(0, i - k):i + 1]) for i in range(len(ys))]
        a1.plot(xs, sm, color=SLOT1, linewidth=2)
        labels.append((xs[-1], sm[-1], f"  training text {sm[-1]:.2f}", SLOT1))
    if ev:
        xs = [r["chars"] / 1e6 for r in ev]
        ys = [r["dev_bpc"] for r in ev]
        a1.plot(xs, ys, color=SLOT2, linewidth=2)
        labels.append((xs[-1], ys[-1], f"  held-out text {ys[-1]:.2f}", SLOT2))
    a1.set_xlim(0, total + pad)
    if log:
        # Zoom in on the useful part: the first few million characters fall off the top of the chart.
        tail = [r["train_bpc"] for r in log[len(log) // 10:]] or [r["train_bpc"] for r in log]
        lo = min(tail + [r["dev_bpc"] for r in ev])
        top = max(tail[:5]) if len(log) > 20 else max(r["train_bpc"] for r in log)
        a1.set_ylim(lo - 0.15 * (top - lo) - 0.02, top + 0.1 * (top - lo) + 0.02)
    end_labels(a1, labels)

    style(a2, "share of held-out words decided right")
    a2.set_title("Task checks on held-out sentences", loc="left", fontsize=12, color=INK, pad=12)
    if ev:
        xs = [r["chars"] / 1e6 for r in ev]
        labels = []
        for key, color, label in (("layout_acc", SLOT1, "keyboard"), ("accent_acc", SLOT2, "accents")):
            ys = [r[key] for r in ev]
            a2.plot(xs, ys, color=color, linewidth=2)
            labels.append((xs[-1], ys[-1], f"  {label} {ys[-1]:.1%}", color))
        lo = min(min(r["layout_acc"], r["accent_acc"]) for r in ev)
        a2.set_ylim(max(0, min(lo, 0.9) - 0.02), 1.005)
        end_labels(a2, labels)
    a2.set_xlim(0, total + pad)
    for ax in (a1, a2):   # no ticks past the end of training
        ax.set_xticks([t for t in ax.get_xticks() if 0 <= t <= total])
    a2.yaxis.set_major_formatter(matplotlib.ticker.PercentFormatter(1.0, decimals=0))
    fig.text(0.015, 0.025, "Keyboard: the real word scores higher than the same keys read on the other layout.   "
             "Accents: the accented word scores higher than the same word without accents.   1,500 words each.",
             fontsize=9.5, color=INK2)

    fig.subplots_adjust(left=0.065, right=0.985, bottom=0.17, top=0.78, wspace=0.22)
    fig.savefig(out, dpi=200, facecolor=SURFACE)
    print(out)

if __name__ == "__main__":
    main()
