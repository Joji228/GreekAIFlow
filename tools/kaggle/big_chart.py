"""Charts for the Epsilon 1 Big run from its live notebook log. Usage: big_chart.py LOG OUT.png"""
import json, re, sys, datetime as dt, zoneinfo
import matplotlib; matplotlib.use("Agg")
import matplotlib.pyplot as plt

log, out = sys.argv[1], sys.argv[2]
pat = re.compile(r"\[(eps1\w*-\w+)\] step (\d+)/(\d+)\s+dev ([\d.]+) bpc\s+layout ([\d.]+)%\s+accent ([\d.]+)% \s*(\d+) min")
runs = {}
for line in open(log, encoding="utf-8", errors="replace"):
    m = pat.search(line)
    if m:
        name, step, total, bpc, lay, acc, mins = m.groups()
        r = runs.setdefault(name, {"total": int(total), "rows": {}})
        r["rows"][int(step)] = (int(mins) / 60, float(bpc), float(lay), float(acc))
# Epsilon 1 on the same dev text and probes (tools/kaggle/eps1_reference.py)
ref = {"dev_bpc": 1.9280, "layout": 0.98533, "accent": 0.970}
teacher = {"dev_bpc": 1.593, "layout": 0.9873, "accent": 0.9787}   # Epsilon 1 Big's last check (16 Dec)

TEXT, TEXT2, GRID, SURF = "#191919", "#666666", "#e6e6e6", "#ffffff"
STYLE = {"eps1big-1024x3": ("#257de0", "Big candidate 1 (19M)"), "eps1big-768x3": ("#f47230", "Big candidate 2 (11M)"),
         "eps11-512x3": ("#257de0", "Student 512×3 (4.9M)"), "eps11-512x2": ("#f47230", "Student 512×2 (3.3M)"),
         "eps11-384x2": ("#00b894", "Student 384×2 (1.9M, today's size)")}
STUDENTS = any(n.startswith("eps11-") for n in runs)
STYLE = {n: v for n, v in STYLE.items() if n.startswith("eps11-") == STUDENTS}
plt.rcParams.update({"font.family": "DejaVu Sans", "font.size": 11, "axes.edgecolor": GRID, "axes.labelcolor": TEXT2,
                     "xtick.color": TEXT2, "ytick.color": TEXT2, "text.color": TEXT})
fig, axes = plt.subplots(1, 3, figsize=(16, 6.2), facecolor=SURF)
panels = [("How well it predicts text", 1, "dev_bpc", "lower is better (bits per letter)", 1),
          ("Wrong-keyboard words fixed right", 2, "layout", "higher is better · average of the last 5 checks", 100),
          ("Greek accents picked right", 3, "accent", "higher is better · average of the last 5 checks", 100)]
hours_max = 0
for ax, (title, col, key, note, scale) in zip(axes, panels):
    ax.set_facecolor(SURF)
    for s in ("top", "right"): ax.spines[s].set_visible(False)
    ax.grid(axis="y", color=GRID, lw=0.8); ax.set_axisbelow(True)
    ends = []
    for name, (color, label) in STYLE.items():
        if name not in runs: continue
        rows = [runs[name]["rows"][k] for k in sorted(runs[name]["rows"])]
        xs = [r[0] for r in rows]; ys = [r[col] for r in rows]
        hours_max = max(hours_max, xs[-1])
        if scale == 100:   # the word tests jump around: show the average of the last 5 checks, the raw values faint
            ax.plot(xs, ys, color=color, lw=1, alpha=0.25)
            ys = [sum(ys[max(0, i - 4):i + 1]) / len(ys[max(0, i - 4):i + 1]) for i in range(len(ys))]
        ax.plot(xs, ys, color=color, lw=2, label=label, solid_capstyle="round")
        ax.plot(xs[-1:], ys[-1:], "o", color=color, ms=8, mec=SURF, mew=2)
        ends.append((ys[-1], xs[-1], color, f"{ys[-1]:.3f}" if scale == 1 else f"{ys[-1]:.1f}%"))
    refv = ref[key] * scale
    ax.axhline(refv, color="#6b6b6b", lw=1.8, ls=(0, (5, 4)))
    ax.set_title(title, loc="left", fontsize=12.5, fontweight="bold", pad=52 if STUDENTS else 38)
    reftxt = f"{refv:.3f}" if scale == 1 else f"{refv:.1f}%"
    sub = f"{note}\ndashed line = Epsilon 1, in your app now ({reftxt})"
    if STUDENTS:
        tv = teacher[key] * scale
        ax.axhline(tv, color="#6b6b6b", lw=1.5, ls=(0, (1, 2.5)))
        sub += f"\ndotted line = Epsilon 1 Big, the teacher ({tv:.3f})" if scale == 1 else f"\ndotted line = Epsilon 1 Big, the teacher ({tv:.1f}%)"
    ax.text(0, 1.02, sub, transform=ax.transAxes, fontsize=9.5, color=TEXT2)
    ax.set_xlabel("hours of training")
    # end values, nudged apart so they never overlap
    lo, hi = ax.get_ylim(); gap = (hi - lo) * 0.07
    ends.sort(); placed = []
    for y, x, color, txt in ends:
        if placed and y - placed[-1] < gap: y = placed[-1] + gap
        placed.append(y)
        ax.annotate(txt, (x, y), xytext=(10, 0), textcoords="offset points", va="center", fontsize=10, color=TEXT, fontweight="bold")
for ax in axes: ax.set_xlim(0, max(hours_max * 1.18, 0.5))
handles, labels = axes[0].get_legend_handles_labels()
fig.legend(handles, labels, loc="upper right", ncol=1 if STUDENTS else 2, frameon=False, fontsize=11, bbox_to_anchor=(0.99, 0.995))
tz = zoneinfo.ZoneInfo("Europe/Athens")
nowdt = dt.datetime.now(tz)
now = nowdt.strftime("%H:%M, %d %b")
LIMIT = 400 if STUDENTS else 680   # the notebook stops itself after this many minutes
def eta(r):
    steps = sorted(r["rows"]); last = steps[-1]
    mins = r["rows"][last][0] * 60
    if last >= r["total"]: return "finished"
    start = nowdt - dt.timedelta(minutes=mins + 1)      # the log trails by about a minute
    rate = last / max(mins, 1e-6)                        # steps per minute so far
    end_min = min(mins + (r["total"] - last) / rate, LIMIT)
    end = start + dt.timedelta(minutes=end_min)
    t = end.strftime("%H:%M")
    return f"done about {t}" if end_min < LIMIT else f"stops at the time limit about {t}, then continues"
lines = []
for n in STYLE:
    if n not in runs: continue
    r = runs[n]; last = max(r["rows"])
    lines.append(f"{STYLE[n][1].split(' (')[0]}:  {last/r['total']:.0%} done  (step {last:,} of {r['total']:,})  ·  {eta(r)}")
fig.suptitle((f"Epsilon 1.1: three small students learning from Epsilon 1 Big · {now}, Greek time" if STUDENTS else (f"Epsilon 1 Big: final results of the two big candidates (both finished) · {now}, Greek time" if all(eta(r) == "finished" for r in runs.values()) else f"Choosing Epsilon 1 Big: two big candidates training on Kaggle · {now}, Greek time")), x=0.01, ha="left", fontsize=15, fontweight="bold", y=0.995)
fig.text(0.01, 0.935, "\n".join(lines), fontsize=12, color=TEXT, va="top", linespacing=1.6)
fig.tight_layout(rect=(0, 0, 1, 0.86), w_pad=3)
fig.savefig(out, dpi=150, facecolor=SURF)
print(out, {n: max(r["rows"]) for n, r in runs.items()})
