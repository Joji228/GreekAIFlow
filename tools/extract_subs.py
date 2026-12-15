#!/usr/bin/env python3
"""Samples conversational text from the OPUS OpenSubtitles el-en archive.

Usage: python3 tools/extract_subs.py el-en.txt.zip MEMBER OUT.txt max_chars
Takes runs of RUN consecutive subtitle lines every STRIDE lines, joins each run into one
line (a short exchange), drops duplicates and lines that are mostly not letters."""
import re, sys, zipfile, hashlib

RUN, STRIDE = 3, 24
CREDITS = re.compile(r"απόδοση|επιμέλεια|υπότιτλ|υποτιτλ|συγχρονισμ|subtitle|sync|www\.|http|\.com|\.gr\b|opensubtitles|translat|μετάφραση", re.I)

def tidy(line):
    line = re.sub(r"<[^>]+>|\{[^}]*\}", "", line)       # subtitle markup
    line = re.sub(r"^\s*[-–]\s*", "", line)              # dialogue dash
    line = line.replace("...", "…")
    return re.sub(r"\s+", " ", line).strip()

def main():
    src, member, dst, limit = sys.argv[1], sys.argv[2], sys.argv[3], int(sys.argv[4])
    seen, written, buf = set(), 0, []
    with zipfile.ZipFile(src) as z, z.open(member) as f, open(dst, "w", encoding="utf-8") as out:
        for i, raw in enumerate(f):
            if i % STRIDE >= RUN:
                continue
            line = tidy(raw.decode("utf-8", "replace"))
            if CREDITS.search(line):
                line = ""
            if line:
                buf.append(line)
            if i % STRIDE == RUN - 1 and buf:
                text = " ".join(buf); buf = []
                letters = sum(c.isalpha() for c in text)
                if len(text) < 8 or letters < 0.6 * len(text):
                    continue
                key = hashlib.md5(text.lower().encode()).digest()[:8]
                if key in seen:
                    continue
                seen.add(key)
                out.write(text + "\n")
                written += len(text) + 1
                if written >= limit:
                    break
    print(f"{dst}: {written/1e6:.1f}M chars, {len(seen)} lines")

if __name__ == "__main__":
    main()
