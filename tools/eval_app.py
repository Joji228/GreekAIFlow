"""Every test set through the app's own C# engine: a model against the released app, set by set.

    python3 tools/eval_app.py MODEL.gafm [--jobs 4] [--out runs/eval]        # MODEL with the typo search
    python3 tools/eval_app.py MODEL.gafm --no-search [--own-fixer]           # without it

The released app is Epsilon 1.1 with the spellcheck model and no search. The owner's rule: a new model must be at
least as good as it on every set; the last column says where it is not. Uses the dev sets (--split test once, at
the very end). Needs data/sets (python -m gaf.data) and a built tests/GreekAIFlowBench.
"""
import argparse, json, random, re, subprocess, sys, unicodedata
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
BENCH = ROOT / "tests/GreekAIFlowBench/bin/Release/net10.0/GreekAIFlowBench"
MODELS = ROOT / "models"
SETS = {"typo": 650, "spell_fix": 300, "no_accents": 300, "one_accent": 300, "spell_ok": 1000,
        "el_ok": 300, "en_ok": 300, "el_on_en": 300, "en_on_el": 300, "mixed": 300}
SEARCH = ["--search", "--search_gate", "11"]
SMALL = ["--search_width", "24", "--search_letters", "12", "--search_keep", "10", "--picker_margin", "1.0"]   # as in the app
BIG = ["--search_width", "16", "--search_letters", "10", "--search_keep", "8", "--picker_margin", "0.5"]     # 1024x2: fewer guesses


def bare(s):
    return "".join(c for c in unicodedata.normalize("NFD", s) if c not in "\u0301\u0308")


def cases(name, split):
    if name != "one_accent":
        return [json.loads(l) for l in open(ROOT / f"data/sets/{split}_{name}.jsonl", encoding="utf-8")][:SETS[name]]
    # correct sentences with one accented word left unaccented (as tools/kaggle/big_fixer.py makes them)
    rng, out = random.Random(7), []
    for r in (json.loads(l) for l in open(ROOT / f"data/sets/{split}_spell_ok.jsonl", encoding="utf-8")):
        words = r["text"].split(" ")
        k = [i for i, w in enumerate(words) if bare(w) != w]
        if not k: continue
        i = rng.choice(k)
        out.append(dict(r, typed=" ".join(words[:i] + [bare(words[i])] + words[i + 1:])))
    return out[:SETS[name]]


def score(rows, out_file):
    got = {j["id"]: j["got"] for j in map(json.loads, open(out_file, encoding="utf-8"))}
    need = fixed = ok = changed = sentences = 0
    for c in rows:
        right, typed, g = c["text"].split(" "), c.get("typed", c["text"]).split(" "), got[c["id"]].split(" ")
        sentences += g == right
        if len(g) != len(right) or len(typed) != len(right): continue
        for a, b, d in zip(right, typed, g):
            if a != b: need += 1; fixed += d == a
            else: ok += 1; changed += d != a
    return {"fixed": 100 * fixed / need if need else None, "changed": 100 * changed / max(1, ok),
            "sentences": 100 * sentences / len(rows)}


def run(bench, model, flags, name, sets_dir, out_file):
    if not out_file.exists():
        with open(out_file.with_suffix(".part"), "w") as out, open(out_file.with_suffix(".err"), "w") as err:
            subprocess.run([bench, model, "--spelling", "--int8", "--one_core", *flags, sets_dir / f"{name}.jsonl"],
                           stdout=out, stderr=err, check=True)
        out_file.with_suffix(".part").rename(out_file)
    m = re.search(r"([\d.]+) ms per word end on average, 99% under ([\d.]+)", out_file.with_suffix(".err").read_text())
    return (float(m[1]), float(m[2])) if m else (float("nan"), float("nan"))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("model", help="the .gafm to test")
    ap.add_argument("--no-search", action="store_true")
    ap.add_argument("--own-fixer", action="store_true", help="use the model's own fix head, not the spellcheck model")
    ap.add_argument("--flags", default="", help="more bench flags, in one string")
    ap.add_argument("--split", default="dev", choices=["dev", "test"])
    ap.add_argument("--sets", default=",".join(SETS))
    ap.add_argument("--jobs", type=int, default=4)
    ap.add_argument("--bench", default=str(BENCH), help="another build of the bench, to compare code changes")
    ap.add_argument("--name", default="", help="name of the outputs, when the flags are not enough to tell runs apart")
    ap.add_argument("--out", default="runs/eval")
    a = ap.parse_args()
    out = ROOT / a.out / a.split
    names = a.sets.split(",")
    speller = ["--speller", MODELS / "epsilon-1.1-spellcheck.gafm"]
    tag = Path(a.model).stem + ("" if a.no_search else "+search") + ("+own" if a.own_fixer else "") + re.sub(r"\W+", "", a.flags) + a.name
    sides = [("app", MODELS / "epsilon-1.1.gafm", speller),
             (tag, a.model, ([] if a.own_fixer else speller) + ([] if a.no_search else SEARCH + (BIG if Path(a.model).stat().st_size > 20_000_000 else SMALL)) + a.flags.split())]
    (out / "sets").mkdir(parents=True, exist_ok=True)
    rows = {n: cases(n, a.split) for n in names}
    for n in names:
        (out / "sets" / f"{n}.jsonl").write_text("".join(json.dumps(r, ensure_ascii=False) + "\n" for r in rows[n]), encoding="utf-8")
    for side, *_ in sides: (out / side).mkdir(exist_ok=True)
    with ThreadPoolExecutor(a.jobs) as pool:
        jobs = {(side, n): pool.submit(run, BENCH if side == "app" else a.bench, model, flags, n, out / "sets", out / side / f"{n}.out")
                for side, model, flags in sides for n in names}
        times = {k: j.result() for k, j in jobs.items()}
    print(f"released app -> {tag}   ({a.split} sets; time is ms per word end on one core, with {a.jobs} jobs at once)")
    print(f"{'set':11} {'fixed %':>15} {'correct changed %':>19} {'sentences right %':>19} {'ms (99%)':>16}   worse in")
    failed = []
    for n in names:
        b, c = (score(rows[n], out / side / f"{n}.out") for side, *_ in sides)
        worse = [k for k, bad in (("fixed", b["fixed"] is not None and c["fixed"] < b["fixed"] - 0.05),
                                  ("changed", c["changed"] > b["changed"] + 0.005),
                                  ("sentences", c["sentences"] < b["sentences"] - 0.05)) if bad]
        if worse: failed.append(n)
        fx = "-" if b["fixed"] is None else f"{b['fixed']:.1f} -> {c['fixed']:.1f}"
        ch, se = f"{b['changed']:.2f} -> {c['changed']:.2f}", f"{b['sentences']:.1f} -> {c['sentences']:.1f}"
        t = times[(sides[1][0], n)]
        print(f"{n:11} {fx:>15} {ch:>19} {se:>19} {f'{t[0]:.0f} ({t[1]:.0f})':>16}   {', '.join(worse)}")
    print("at least as good as the released app on every set" if not failed else f"NOT yet as good on: {', '.join(failed)}")


if __name__ == "__main__":
    main()
