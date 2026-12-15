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

ROOT = Path(__file__).resolve().parent.parent
INK, INK2, GRID, SURFACE = "#191919", "#666666", "#e6e6e6", "#ffffff"
SLOT1, SLOT2 = "#257de0", "#f47230"   # categorical slots 1 and 2, validated defaults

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
    ax.tick_params(colors=INK2, labelsize=9, length=0)
    ax.grid(axis="y", color=GRID, linewidth=0.8)
    ax.set_axisbelow(True)
    ax.set_xlabel("characters of text read (millions)", color=INK2, fontsize=9)
    ax.set_ylabel(ylabel, color=INK2, fontsize=9)

def end_label(ax, x, y, text, color):
    ax.plot([x], [y], "o", color=color, markersize=6, markeredgecolor=SURFACE, markeredgewidth=2, zorder=5)
    ax.annotate(text, (x, y), xytext=(8, 0), textcoords="offset points", va="center", fontsize=9, color=INK)

def main():
    name = sys.argv[1]
    run = ROOT / "runs" / name
    out = Path(sys.argv[2]) if len(sys.argv) > 2 else run / "progress.png"
    cfg = json.load(open(run / "config.json"))
    log, ev = rows(run / "log.csv"), rows(run / "eval.csv")
    total = cfg["steps"] * cfg["batch"] * cfg["seq"] / 1e6

    fig, (a1, a2) = plt.subplots(1, 2, figsize=(11, 4.2), facecolor=SURFACE)
    done = log[-1]["chars"] / 1e6 if log else 0
    head = f"Greek AI Flow · run “{name}” · {cfg['params']/1e6:.1f}M parameters · {done:.{0 if total >= 20 else 1}f}M of {total:.{0 if total >= 20 else 1}f}M characters ({done/total:.0%})"
    if ev:
        e = ev[-1]
        head += f"\nlatest: {e['dev_bpc']:.2f} bits/char · right keyboard reading {e['layout_acc']:.1%} · right accents {e['accent_acc']:.1%}"
    fig.suptitle(head, x=0.01, ha="left", fontsize=11, color=INK)

    style(a1, "bits per character (lower is better)")
    a1.set_title("How well it predicts text", loc="left", fontsize=10, color=INK)
    if log:
        # Smooth the training curve a little: it is noisy step to step.
        xs = [r["chars"] / 1e6 for r in log]
        ys = [r["train_bpc"] for r in log]
        k = 8
        sm = [sum(ys[max(0, i - k):i + 1]) / len(ys[max(0, i - k):i + 1]) for i in range(len(ys))]
        a1.plot(xs, sm, color=SLOT1, linewidth=2, label="training text")
        end_label(a1, xs[-1], sm[-1], f"training {sm[-1]:.2f}", SLOT1)
    if ev:
        xs = [r["chars"] / 1e6 for r in ev]
        ys = [r["dev_bpc"] for r in ev]
        a1.plot(xs, ys, color=SLOT2, linewidth=2, label="held-out text")
        end_label(a1, xs[-1], ys[-1], f"held-out {ys[-1]:.2f}", SLOT2)
    a1.set_xlim(0, total * 1.12)
    if log:
        lo = min(min(r["train_bpc"] for r in log[len(log)//10:] or log), min((r["dev_bpc"] for r in ev), default=9))
        a1.set_ylim(max(0, lo - 0.3), min(6, max(r["train_bpc"] for r in log[:3]) + 0.2))
    a1.legend(frameon=False, fontsize=9, labelcolor=INK2, loc="upper right")

    style(a2, "share of held-out words decided right")
    a2.set_title("Task checks on held-out sentences", loc="left", fontsize=10, color=INK)
    if ev:
        xs = [r["chars"] / 1e6 for r in ev]
        for key, color, label in (("layout_acc", SLOT1, "keyboard: real word beats wrong-layout reading"),
                                  ("accent_acc", SLOT2, "accents: accented word beats bare one")):
            ys = [r[key] for r in ev]
            a2.plot(xs, ys, color=color, linewidth=2, label=label)
            end_label(a2, xs[-1], ys[-1], f"{ys[-1]:.1%}", color)
        lo = min(min(r["layout_acc"], r["accent_acc"]) for r in ev)
        a2.set_ylim(max(0, min(lo, 0.9) - 0.02), 1.005)
    a2.set_xlim(0, total * 1.12)
    a2.yaxis.set_major_formatter(matplotlib.ticker.PercentFormatter(1.0, decimals=0))
    a2.legend(frameon=False, fontsize=9, labelcolor=INK2, loc="lower right")

    fig.subplots_adjust(left=0.07, right=0.93, bottom=0.13, top=0.78, wspace=0.28)
    fig.savefig(out, dpi=200, facecolor=SURFACE)
    print(out)

if __name__ == "__main__":
    main()
