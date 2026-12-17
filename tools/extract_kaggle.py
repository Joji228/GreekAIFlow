#!/usr/bin/env python3
"""Turns the Greek text datasets downloaded from Kaggle into training text, one passage per line.

Usage: python3 tools/extract_kaggle.py [RAW_DIR]   (default data/raw/kaggle)

Writes into data/text/:
  tweets_el.txt   Greek tweets (minatzana/279k-greek-tweets): casual Greek, often without accents, with English
                  words written in Latin letters the way people really type them.
  news_el.txt     Greek news articles (kpittos/news-articles, CC0), cut into passages of whole sentences.
  reviews_el.txt  Greek movie reviews (nikosfragkis/greek-movies-dataset) and shop reviews
                  (nikosfragkis/skroutz-shop-reviews-sentiment-analysis).

The tweets and reviews have no stated licence ("other"): like the subtitles they are used for training only and
never committed. Links, @names, #tags, emoji and characters outside the model's alphabet are removed; lines in
polytonic Greek, mostly English lines, very short lines and repeats are dropped, and so is any line that holds a
sentence of the dev or test sets.
"""
import csv, glob, hashlib, html, json, re, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT))
from gaf.data import sentences

RAW = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "data/raw/kaggle"
OUT = ROOT / "data/text"
VOCAB = set(json.load(open(ROOT / "gaf/vocab.json", encoding="utf-8"))) - {"<unk>", "\n"}
MAX_LINE = 600
GREEK = re.compile("[α-ωάέήίόύώϊϋΐΰς]", re.I)
POLYTONIC = re.compile("[\u1f00-\u1fff]")
SWAP = {"’": "'", "‘": "'", "“": '"', "”": '"', "\u00a0": " ", "\u200b": "", "\u2009": " ", "–": "-", "—": "-", "…": "…"}

held = set()
for path in glob.glob(str(ROOT / "data/sets/*.jsonl")):
    for row in open(path, encoding="utf-8"):
        text = json.loads(row)["text"]
        held.add(text.lower())
        held.update(s.lower() for s in sentences(text))

def tidy(text):
    text = html.unescape(text)
    text = re.sub(r"https?://\S+|www\.\S+|@\w+|#\w+|\bRT\b:?", " ", text)
    text = "".join(c if c in VOCAB else SWAP.get(c, c) for c in text)
    text = "".join(c if c in VOCAB or c == " " else " " for c in text)   # emoji and rare symbols out
    text = re.sub(r"([!?.])\1{3,}", r"\1\1\1", text)
    return re.sub(r"\s+", " ", text).strip(" -|:")

def passages(text):
    """Whole sentences joined up to MAX_LINE characters."""
    buf = ""
    for s in re.split(r"(?<=[.!;?…»])\s+(?=[«\"'(]?[A-ZΑ-ΩΆ-Ώ0-9])", text):
        if buf and len(buf) + 1 + len(s) > MAX_LINE:
            yield buf; buf = ""
        buf = (buf + " " + s).strip() if len(s) <= MAX_LINE else buf
    if buf:
        yield buf

class Writer:
    def __init__(self, name):
        self.f = open(OUT / name, "w", encoding="utf-8"); self.name = name
        self.seen, self.chars, self.lines, self.dropped = set(), 0, 0, 0
    def add(self, raw, cut=True):
        if POLYTONIC.search(raw):
            return
        for line in (passages(tidy(raw)) if cut else [tidy(raw)[:MAX_LINE]]):
            letters = sum(c.isalpha() for c in line)
            if len(line) < 20 or letters < 0.6 * len(line) or len(GREEK.findall(line)) < 0.4 * letters:
                continue
            key = hashlib.md5(re.sub(r"\W+", "", line.lower())[:60].encode()).digest()[:8]
            if key in self.seen:
                continue
            self.seen.add(key)
            if line.lower() in held or any(s.lower() in held for s in sentences(line)):
                self.dropped += 1
                continue
            self.f.write(line + "\n"); self.chars += len(line) + 1; self.lines += 1
    def close(self):
        self.f.close()
        print(f"{self.name}: {self.chars/1e6:.1f}M chars, {self.lines} lines, {self.dropped} dropped as held out")

csv.field_size_limit(10**8)

w = Writer("tweets_el.txt")
with open(RAW / "279k-greek-tweets/greek_tweets_new.csv", encoding="cp1253", errors="replace", newline="") as f:
    for row in csv.DictReader(f, delimiter=";"):
        text = row.get("text") or ""
        if text.startswith("RT "):
            continue
        text = re.sub(r"\s*(via|μέσω του χρήστη)\s*$", "", re.sub(r"https?://\S+", "", text).strip())
        w.add(text, cut=False)
w.close()

w = Writer("news_el.txt")
with open(RAW / "news-articles/news_articles.csv", encoding="utf-8", newline="") as f:
    for row in csv.DictReader(f):
        w.add(row.get("title") or "")
        w.add(row.get("text") or "")
w.close()

w = Writer("reviews_el.txt")
with open(RAW / "greek-movies-dataset/Athinorama_movies_dataset.csv", encoding="utf-8", newline="") as f:
    for row in csv.DictReader(f):
        w.add((row.get("review") or "").replace("''", "'"))
import pandas as pd
for review in pd.read_excel(RAW / "skroutz-shop-reviews-sentiment-analysis/Skroutz_dataset.xlsx")["review"].dropna():
    w.add(str(review))
w.close()
