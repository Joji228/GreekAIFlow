"""Teaches the typo search's picker for a keyboard model, in one command:

    python3 tools/train_picker.py MODEL.gafm [--big]     # --big for a model 768 wide or more

It makes sentences to type (real Wikipedia typos, and clean news and subtitle lines with made-up typos, none of them
in a test set), has the app's engine search them with the model (about 25 minutes on 4 cores), and runs gaf/picker.py,
which writes src/GreekAIFlow.Core/PickerWeights.cs (PickerWeightsBig.cs with --big). Build the bench first.
"""
import argparse, json, os, random, re, string, subprocess, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT))
from gaf.data import sentences, split_of
from gaf.typos import TypoMachine

BENCH = ROOT / "tests/GreekAIFlowBench/bin/Release/net10.0/GreekAIFlowBench"
CAN_TYPE = set(string.ascii_letters + string.digits + ' !"$%\'()*+,-./:;=@[]_`~ΆΈΉΊΌΎΏΐΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩΪάέήίΰαβγδεζηθικλμνξοπρςστυφχψωϊϋόύώ')
PLAIN = str.maketrans({"«": '"', "»": '"', "…": "...", "’": "'", "–": "-"})


def usable(s):
    return 30 <= len(s) <= 180 and set(s) <= CAN_TYPE and "  " not in s and re.search("[α-ω]", s)


def real_typos(n, rng):
    """Sentences with the typo a Wikipedia writer really made (training split), none of them a test sentence."""
    tests = {json.loads(l)["text"] for f in (ROOT / "data/sets").glob("*.jsonl") for l in open(f, encoding="utf-8")}
    rows = [r for r in map(json.loads, open(ROOT / "data/typo/typo_train.jsonl", encoding="utf-8"))
            if r.get("typed") and r.get("sentence")]
    rows = [(r["typed"].translate(PLAIN), r["sentence"].translate(PLAIN)) for r in rows]
    rows = [(t, s) for t, s in rows if usable(t) and usable(s) and s not in tests]
    return [{"id": f"real{i}", "text": s, "typed": t, "start": "el"} for i, (t, s) in enumerate(rng.sample(rows, min(n, len(rows))))]


def made_typos(n, rng):
    """Clean everyday sentences (training split) with one typo or so from the Typo Machine."""
    files = [ROOT / "data/text" / f for f in ("news_el.txt", "subs_el.txt", "subs_el_b.txt")]
    files = [f for f in files if f.exists()]
    if not files:
        print("data/text is missing: only the real typos are used")
        return []
    machine, seen, out = TypoMachine(seed=rng.randrange(1 << 30)), set(), []
    while len(out) < n:
        f = files[len(out) % len(files)]
        with open(f, "rb") as h:
            h.seek(rng.randrange(os.path.getsize(f))); h.readline()
            line = h.readline().decode("utf-8", "ignore").strip()
        if not line or split_of(line) != "train": continue
        for s in sentences(line):
            s = s.translate(PLAIN)
            if usable(s) and s not in seen:
                seen.add(s)
                typed, _ = machine.sentence(s, rate=min(0.5, 1.2 / len(s.split(" "))))
                if set(typed) <= CAN_TYPE:
                    out.append({"id": f"made{len(out)}", "text": s, "typed": typed, "start": "el"})
                break
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("model")
    ap.add_argument("--big", action="store_true")
    ap.add_argument("--jobs", type=int, default=4)
    ap.add_argument("--out", default="runs/picker")
    a = ap.parse_args()
    rng = random.Random(11)
    out = ROOT / a.out / Path(a.model).stem
    out.mkdir(parents=True, exist_ok=True)
    rows = real_typos(6000, rng) + made_typos(4000, rng)
    rng.shuffle(rows)
    text = lambda part: "".join(json.dumps(r, ensure_ascii=False) + "\n" for r in part)
    (out / "all.jsonl").write_text(text(rows), encoding="utf-8")
    procs = []
    for k in range(a.jobs):
        (out / f"part{k}.jsonl").write_text(text(rows[k::a.jobs]), encoding="utf-8")
        with open(out / f"search{k}.out", "w") as o, open(out / f"search{k}.err", "w") as e:
            procs.append(subprocess.Popen(
                [BENCH, a.model, "--spelling", "--int8", "--one_core", "--speller", ROOT / "models/epsilon-1.1-spellcheck.gafm",
                 "--search_dump", out / f"dump{k}.tsv", "--search_gate", "8", "--search_width", "24", "--search_letters", "12",
                 "--search_keep", "10", out / f"part{k}.jsonl"], stdout=o, stderr=e))
    if any(p.wait() for p in procs): sys.exit(f"a search failed: see {out}/search*.err")
    subprocess.run([sys.executable, "-m", "gaf.picker", *(["--big"] if a.big else []), out / "all.jsonl",
                    *[out / f"dump{k}.tsv" for k in range(a.jobs)]], cwd=ROOT, check=True)


if __name__ == "__main__":
    main()
