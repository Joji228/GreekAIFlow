"""Packs the training text into one array of character ids for training, plus a small dev array.

Usage: python3 -m gaf.prepare [total_million_chars] [--unaccented 0.08] [--caps 0.02] [--out NAME --keep_vocab] [--extra]

Takes only lines of the train split (see data.py), in these shares:
  Greek subtitles 30%, Greek Wikipedia 25%, English subtitles 25%, English Wikipedia 20%.
Some Greek lines are added a second time without accents (8%) or in capitals (2%), because people type that way
and the model must still recognize them as Greek. Lines are shuffled and joined with newlines.
Writes data/train.bin and data/dev.bin (uint16 ids) and gaf/vocab.json.
With --out NAME it writes data/train_NAME.bin and data/dev_NAME.bin instead, for fine-tuning; --keep_vocab reuses
gaf/vocab.json so the ids match an existing model. --extra also reads data/text/SOURCE_b.txt where it exists
(more subtitles, from tools/extract_subs.py with offset 12), for the bigger models.
"""
import argparse, json, random
from collections import Counter
from pathlib import Path
import numpy as np
from .data import TEXT, split_of
from .greeklish import strip_accents

ROOT = Path(__file__).resolve().parent.parent
SHARES = {"subs_el": .30, "wiki_el": .25, "subs_en": .25, "wiki_en": .20}
MAX_LINE = 600
VOCAB_MIN = 2000          # characters rarer than this (per ~400M) become <unk>
UNK, NL = 0, 1

EXTRA = False

def read(source, budget, split, rng):
    """Lines of the split from one source, about `budget` characters, spread over the whole file."""
    paths = [TEXT / f"{source}.txt"]
    if EXTRA and (TEXT / f"{source}_b.txt").exists():
        paths.append(TEXT / f"{source}_b.txt")
    chars_total = 0
    for path in paths:
        # Greek is 2 bytes per letter in UTF-8: estimate characters from a sample.
        with open(path, encoding="utf-8") as f:
            sample = f.read(1_000_000)
        chars_total += path.stat().st_size * len(sample) / len(sample.encode("utf-8"))
    keep = min(1.0, budget / (chars_total * (0.96 if split == "train" else 0.02)))
    out, got = [], 0
    for line in (l for path in paths for l in open(path, encoding="utf-8")):
        if True:
            line = line.rstrip("\n")[:MAX_LINE]
            if not line or split_of(line) != split or rng.random() > keep:
                continue
            out.append(line)
            got += len(line) + 1
            if got >= budget:
                break
    print(f"  {source}: {got/1e6:.1f}M chars, {len(out)} lines")
    return out

UNACCENTED, CAPS = 0.08, 0.02

def augment(lines, rng):
    extra = []
    for line in lines:
        r = rng.random()
        if r < UNACCENTED:
            extra.append(strip_accents(line))
        elif r < UNACCENTED + CAPS:
            extra.append(strip_accents(line).upper())
    return extra

def build(split, total, rng):
    lines = []
    for source, share in SHARES.items():
        part = read(source, total * share, split, rng)
        if source.endswith("_el"):
            part += augment(part, rng)
        lines += part
    rng.shuffle(lines)
    return "\n".join(lines) + "\n"

def encode(text, vocab):
    """Character ids through a lookup table over code points (fast, and light on memory)."""
    table = np.full(0x110000, UNK, dtype=np.uint16)
    for i, c in enumerate(vocab):
        if len(c) == 1:
            table[ord(c)] = i
    out = []
    step = 20_000_000
    for start in range(0, len(text), step):
        points = np.frombuffer(text[start:start + step].encode("utf-32-le"), dtype=np.uint32)
        out.append(table[points])
    return np.concatenate(out)

def main():
    global UNACCENTED, CAPS, EXTRA
    ap = argparse.ArgumentParser()
    ap.add_argument("total", type=float, nargs="?", default=400, help="million characters")
    ap.add_argument("--unaccented", type=float, default=UNACCENTED, help="share of Greek lines added again without accents")
    ap.add_argument("--caps", type=float, default=CAPS, help="share of Greek lines added again in capitals")
    ap.add_argument("--out", default="", help="write data/train_OUT.bin and data/dev_OUT.bin")
    ap.add_argument("--keep_vocab", action="store_true", help="reuse gaf/vocab.json")
    ap.add_argument("--seed", type=int, default=7)
    ap.add_argument("--extra", action="store_true", help="also read the SOURCE_b.txt files")
    args = ap.parse_args()
    UNACCENTED, CAPS, EXTRA = args.unaccented, args.caps, args.extra
    total = args.total * 1e6
    rng = random.Random(args.seed)
    print("train:")
    train = build("train", total, rng)
    print("dev:")
    dev = build("dev", min(total / 50, 4e6), rng)
    counts = Counter(train)
    if args.keep_vocab:
        vocab = json.load(open(ROOT / "gaf" / "vocab.json", encoding="utf-8"))
    else:
        scale = len(train) / 400e6
        chars = sorted(c for c, n in counts.items() if n >= VOCAB_MIN * scale and c != "\n")
        vocab = ["<unk>", "\n"] + chars
        json.dump(vocab, open(ROOT / "gaf" / "vocab.json", "w", encoding="utf-8"), ensure_ascii=False)
    unk = sum(n for c, n in counts.items() if c not in set(vocab))
    print(f"vocab {len(vocab)} characters, <unk> {unk/len(train):.4%} of text")
    for name, text in (("train", train), ("dev", dev)):
        arr = encode(text, vocab)
        file = f"{name}_{args.out}.bin" if args.out else f"{name}.bin"
        arr.tofile(ROOT / "data" / file)
        print(f"data/{file}: {len(arr)/1e6:.1f}M chars")

if __name__ == "__main__":
    main()
