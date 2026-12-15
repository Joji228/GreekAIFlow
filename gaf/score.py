"""Scores an engine's results on the test sets, the same way for every engine.

Usage: python3 -m gaf.score SPLIT results.jsonl [name]
results.jsonl has one {"id", "got"} per test case (what ended up in the text box).

Per set: share of sentences exactly right, and share of words right (by position). For the *_ok sets,
typed on the right keyboard, every change is a false fix. For Greeklish, also words right ignoring accents.
"""
import json, sys
from pathlib import Path
from .greeklish import strip_accents
from .data import SETS

ORDER = ["el_on_en", "en_on_el", "mixed", "el_ok", "en_ok", "greeklish", "spell_fix", "spell_ok"]

def score(split, results_path):
    got = {}
    for line in open(results_path, encoding="utf-8"):
        d = json.loads(line)
        got[d["id"]] = d["got"]
    table = {}
    for name in ORDER:
        path = SETS / f"{split}_{name}.jsonl"
        if not path.exists():
            continue
        n = exact = words = right = right_plain = 0
        misses = []
        for line in open(path, encoding="utf-8"):
            case = json.loads(line)
            if case["id"] not in got:
                continue
            want, have = case["text"], got[case["id"]]
            n += 1
            exact += want == have
            w, h = want.split(" "), have.split(" ")
            words += len(w)
            right += sum(a == b for a, b in zip(w, h))
            right_plain += sum(strip_accents(a).lower() == strip_accents(b).lower() for a, b in zip(w, h))
            if want != have and len(misses) < 400:
                misses.append({"want": want, "got": have, **({"input": case["input"]} if "input" in case else {})})
        if n:
            table[name] = {"sentences": n, "exact": exact / n, "words": right / words,
                           "words_ignoring_accents": right_plain / words, "misses": misses}
    return table

def show(table, title):
    print(f"\n{title}")
    print(f"  {'set':<11} {'n':>6} {'sentences right':>16} {'words right':>12}")
    for name, s in table.items():
        extra = f"   ({s['words_ignoring_accents']:.2%} ignoring accents)" if name == "greeklish" else ""
        label = "unchanged" if name.endswith("_ok") else ""
        print(f"  {name:<11} {s['sentences']:>6} {s['exact']:>15.2%} {s['words']:>11.2%}{extra} {label}")

if __name__ == "__main__":
    split, results = sys.argv[1], sys.argv[2]
    name = sys.argv[3] if len(sys.argv) > 3 else Path(results).stem
    table = score(split, results)
    show(table, f"{name} on {split}")
    out = Path(results).with_suffix(".score.json")
    json.dump(table, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
