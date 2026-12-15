#!/usr/bin/env bash
# Downloads the text corpora and rebuilds everything in data/ that is not in git: text, test sets, training data.
# Skips steps whose output already exists, so it can be run again after an interruption.
# Needs about 7 GB of disk and 30-60 minutes. Hosts: dumps.wikimedia.org, object.pouta.csc.fi.
set -e
cd "$(dirname "$0")/.."
mkdir -p data/raw data/text
get() {   # URL NAME: download unless already there
    if [ ! -s "data/raw/$2" ]; then
        curl -L --fail --retry 4 -C - -o "data/raw/$2.part" "$1" && mv "data/raw/$2.part" "data/raw/$2"
    fi
}
get https://dumps.wikimedia.org/elwiki/latest/elwiki-latest-pages-articles.xml.bz2 elwiki-latest-pages-articles.xml.bz2
get https://dumps.wikimedia.org/enwiki/latest/enwiki-latest-pages-articles1.xml-p1p41242.bz2 enwiki-latest-pages-articles1.xml-p1p41242.bz2
get https://object.pouta.csc.fi/OPUS-OpenSubtitles/v2018/moses/el-en.txt.zip el-en.txt.zip
for f in elwiki-latest-pages-articles.xml.bz2 enwiki-latest-pages-articles1.xml-p1p41242.bz2 el-en.txt.zip; do
    [ -s "data/raw/$f" ] || { echo "download failed: $f"; exit 1; }
done
# The first Greek Wikipedia extraction was stopped by hand at 767.6M characters (1.35 GB); this cap matches it.
[ -s data/text/wiki_el.txt ] || python3 tools/extract_wiki.py data/raw/elwiki-latest-pages-articles.xml.bz2 data/text/wiki_el.txt 767600000
[ -s data/text/wiki_en.txt ] || python3 tools/extract_wiki.py data/raw/enwiki-latest-pages-articles1.xml-p1p41242.bz2 data/text/wiki_en.txt 250000000
[ -s data/text/subs_el.txt ] || python3 tools/extract_subs.py data/raw/el-en.txt.zip OpenSubtitles.el-en.el data/text/subs_el.txt 150000000
[ -s data/text/subs_en.txt ] || python3 tools/extract_subs.py data/raw/el-en.txt.zip OpenSubtitles.el-en.en data/text/subs_en.txt 150000000
[ -s data/sets/dev_el_ok.jsonl ] || python3 -m gaf.data 2000
[ -s data/train.bin ] || python3 -m gaf.prepare 300
[ -s data/gru384.gafm ] || python3 -m gaf.export models/gru384.pt data/gru384.gafm
echo "data ready"
