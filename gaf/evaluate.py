"""Runs Greek AI Flow's engine on the test sets, typing each case into a simulated text box as the
GreekReFlow benchmark runner does, then scores the results with score.py.

Usage: python3 -m gaf.evaluate MODEL.pt SPLIT [--limit N] [--sets a,b] [--out NAME] [--margin 3.0] ...
"""
import argparse, json, re, time
from pathlib import Path
import torch
from .model import load
from .keyboard import keys_for, english_char, is_word_key, render, ENGLISH, GREEK
from .data import SETS, token_language
from .engine import Scorer, LayoutEngine, LayoutSettings, GreeklishEngine, GreeklishSettings, other
from . import score as scoring

ROOT = Path(__file__).resolve().parent.parent

def type_layout(engine, text, start):
    """Types the text word by word, each word on its own language's keys; returns what the box shows."""
    engine.reset()
    active = start
    screen = ""
    word = []
    meant = GREEK if any(token_language(t) == GREEK for t in text.split(" ")) else ENGLISH

    def end_word(boundary):
        nonlocal screen, word, active
        sep = boundary
        if word:
            shown, eats_space = render(word, active)
            if shown is None:
                shown = "?"
            if eats_space and boundary == " ":
                sep = ""
            screen += shown
            action = engine.end_word(word, active, sep)
            word = []
            if action:
                screen = screen[:len(screen) - action.backspaces] + action.text
                if action.switch_to:
                    active = action.switch_to
            screen += sep
        else:
            engine.boundary(sep)
            screen += sep

    for token in (text + " ").split(" "):
        lang = token_language(token)
        if lang in (GREEK, ENGLISH):
            meant = lang
        for ch in token:
            keys = keys_for(ch, meant) or keys_for(ch, other(meant))
            for key in keys:
                if is_word_key(key):
                    word.append(key)
                else:
                    end_word(english_char(key))
        end_word(" ")
    action = engine.flush()
    if action:
        screen = screen[:len(screen) - action.backspaces] + action.text
    return screen.rstrip(" ")

WORD = re.compile(r"[A-Za-z0-9]+")

def type_greeklish(engine, typed):
    screen = ""
    pos = 0
    last_greek = False
    for m in WORD.finditer(typed):
        between = typed[pos:m.start()]
        if last_greek and between.startswith("?"):
            between = ";" + between[1:]
        screen += between
        nxt = typed[m.end():m.end() + 1] or " "
        out = engine.convert(screen, m.group(), after=" " if nxt == " " else nxt)
        last_greek = out != m.group()
        screen += out
        pos = m.end()
    rest = typed[pos:]
    if last_greek and rest.startswith("?"):
        rest = ";" + rest[1:]
    return screen + rest

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("model")
    ap.add_argument("split")
    ap.add_argument("--limit", type=int, default=0)
    ap.add_argument("--sets", default="el_on_en,en_on_el,mixed,el_ok,en_ok,greeklish")
    ap.add_argument("--out", default="")
    ap.add_argument("--margin", type=float, default=LayoutSettings.margin)
    ap.add_argument("--span_margin", type=float, default=LayoutSettings.span_margin)
    ap.add_argument("--keep_margin", type=float, default=GreeklishSettings.keep_margin)
    ap.add_argument("--beam", type=int, default=GreeklishSettings.beam)
    ap.add_argument("--threads", type=int, default=1)
    ap.add_argument("--resume", action="store_true", help="keep the cases already in the output file and do the rest")
    ap.add_argument("--spelling", action="store_true", help="spelling and accent fixes on")
    for k in ("spell_accent_add", "spell_accent_move", "spell_letters", "spell_name_extra"):
        ap.add_argument("--" + k, type=float, default=getattr(LayoutSettings, k))
    ap.add_argument("--spell_now", action="store_true", help="judge spelling as soon as a word ends (default: when the next word ends)")
    args = ap.parse_args()
    torch.set_num_threads(args.threads)

    model, vocab = load(args.model)
    scorer = Scorer(model, vocab)
    layout = LayoutEngine(scorer, LayoutSettings(margin=args.margin, span_margin=args.span_margin, spelling=args.spelling,
                                                 spell_later=not args.spell_now,
                                                 **{k: getattr(args, k) for k in ("spell_accent_add", "spell_accent_move", "spell_letters", "spell_name_extra")}))
    greeklish = GreeklishEngine(scorer, GreeklishSettings(beam=args.beam, keep_margin=args.keep_margin))
    name = args.out or f"gaf_{args.split}"
    out_path = ROOT / "data" / "results" / f"{name}.jsonl"
    out_path.parent.mkdir(parents=True, exist_ok=True)
    words, t0 = 0, time.time()
    done = set()
    if args.resume and out_path.exists():
        # Keep the complete lines (an interrupted run can leave half a line at the end).
        kept = []
        for line in open(out_path, encoding="utf-8"):
            try:
                done.add(json.loads(line)["id"])
                kept.append(line if line.endswith("\n") else line + "\n")
            except (json.JSONDecodeError, KeyError):
                pass
        out_path.write_text("".join(kept), encoding="utf-8")
        print(f"resuming: {len(done)} cases already done", flush=True)
    with open(out_path, "a" if args.resume else "w", encoding="utf-8") as out:
        for set_name in args.sets.split(","):
            path = SETS / f"{args.split}_{set_name}.jsonl"
            for i, line in enumerate(open(path, encoding="utf-8")):
                if args.limit and i >= args.limit:
                    break
                case = json.loads(line)
                if case["id"] in done:
                    continue
                if "input" in case:
                    got = type_greeklish(greeklish, case["input"])
                else:
                    got = type_layout(layout, case.get("typed", case["text"]), case["start"])
                words += len(case["text"].split(" "))
                out.write(json.dumps({"id": case["id"], "got": got}, ensure_ascii=False) + "\n")
                out.flush()
    print(f"{words} words, {1000 * (time.time() - t0) / max(1, words):.1f} ms per word")
    table = scoring.score(args.split, out_path)
    scoring.show(table, f"Greek AI Flow ({Path(args.model).parent.name}) on {args.split}")
    json.dump(table, open(out_path.with_suffix(".score.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)

if __name__ == "__main__":
    main()
