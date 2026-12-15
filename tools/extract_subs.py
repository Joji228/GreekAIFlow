#!/usr/bin/env python3
"""Samples conversational text from the OPUS OpenSubtitles el-en archive.

Usage: python3 tools/extract_subs.py el-en.txt.zip MEMBER OUT.txt max_chars [offset]
Takes runs of RUN consecutive subtitle lines every STRIDE lines, joins each run into one
line (a short exchange), drops duplicates and lines that are mostly not letters.

The first extraction (offset 0) is where the dev and test sets come from. A second one with
another offset (12) takes other runs, for more training text: it also drops any line holding a
sentence of the dev or test sets, so no test sentence can reach training through a repeated phrase."""
import re, sys, zipfile, hashlib, json, glob
from pathlib import Path

RUN, STRIDE = 3, 24
CREDITS = re.compile(r"απόδοση|επιμέλεια|υπότιτλ|υποτιτλ|συγχρονισμ|subtitle|sync|www\.|http|\.com|\.gr\b|opensubtitles|translat|μετάφραση", re.I)

def tidy(line):
    line = re.sub(r"<[^>]+>|\{[^}]*\}", "", line)       # subtitle markup
    line = re.sub(r"^\s*[-–]\s*", "", line)              # dialogue dash
    line = line.replace("...", "…")
    return re.sub(r"\s+", " ", line).strip()

def main():
    src, member, dst, limit = sys.argv[1], sys.argv[2], sys.argv[3], int(sys.argv[4])
    offset = int(sys.argv[5]) if len(sys.argv) > 5 else 0
    held_out = set()
    if offset:
        sys.path.insert(0, str(Path(__file__).resolve().parent.parent))
        from gaf.data import sentences
        for path in glob.glob(str(Path(__file__).resolve().parent.parent / "data/sets/*.jsonl")):
            for row in open(path, encoding="utf-8"):
                text = json.loads(row)["text"]
                held_out.add(text.lower())
                held_out.update(s.lower() for s in sentences(text))
    dropped = 0
    seen, written, buf = set(), 0, []
    with zipfile.ZipFile(src) as z, z.open(member) as f, open(dst, "w", encoding="utf-8") as out:
        for i, raw in enumerate(f):
            if (i - offset) % STRIDE >= RUN:
                continue
            line = tidy(raw.decode("utf-8", "replace"))
            if CREDITS.search(line):
                line = ""
            if line:
                buf.append(line)
            if (i - offset) % STRIDE == RUN - 1 and buf:
                text = " ".join(buf); buf = []
                letters = sum(c.isalpha() for c in text)
                if len(text) < 8 or letters < 0.6 * len(text):
                    continue
                key = hashlib.md5(text.lower().encode()).digest()[:8]
                if key in seen:
                    continue
                seen.add(key)
                if held_out and (text.lower() in held_out or any(s.lower() in held_out for s in sentences(text))):
                    dropped += 1
                    continue
                out.write(text + "\n")
                written += len(text) + 1
                if written >= limit:
                    break
    print(f"{dst}: {written/1e6:.1f}M chars, {len(seen)} lines" + (f", {dropped} dropped as held out" if offset else ""))

if __name__ == "__main__":
    main()
