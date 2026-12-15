#!/usr/bin/env python3
"""Extracts plain-text paragraphs from a Wikipedia pages-articles .xml.bz2 dump.

Usage: python3 tools/extract_wiki.py DUMP.xml.bz2 OUT.txt [max_chars]
Writes one paragraph per line. Skips redirects, non-article namespaces, lists, tables and
short fragments, so what remains is running prose."""
import bz2, re, sys, multiprocessing as mp
import xml.etree.ElementTree as ET
import mwparserfromhell

MIN_LEN = 60
FILE_NS = {"file", "image", "αρχείο", "εικόνα", "category", "κατηγορία"}

def clean(wikitext):
    try:
        code = mwparserfromhell.parse(wikitext)
        for node in code.filter_templates(recursive=False):
            try: code.remove(node)
            except ValueError: pass
        for node in code.filter_tags(recursive=False):
            if str(node.tag).lower() in ("ref", "gallery", "math", "code", "table", "timeline", "score", "syntaxhighlight"):
                try: code.remove(node)
                except ValueError: pass
        for node in code.filter_wikilinks(recursive=False):
            if str(node.title).split(":")[0].strip().lower() in FILE_NS:
                try: code.remove(node)
                except ValueError: pass
        text = code.strip_code(normalize=True, collapse=True)
    except Exception:
        return []
    out = []
    for para in text.split("\n"):
        para = re.sub(r"\s+", " ", para).strip()
        if len(para) < MIN_LEN or para.startswith(("|", "{", "!", "*", "#", ":", ";", "=", "thumb", "μικρογραφία")):
            continue
        if para.count("|") > 2 or "http" in para:
            continue
        letters = sum(ch.isalpha() for ch in para)
        if letters < 0.6 * len(para):
            continue
        out.append(para)
    return out

def pages(path):
    ns = None
    title = text = None
    nsval = None
    for event, elem in ET.iterparse(bz2.open(path), events=("end",)):
        tag = elem.tag.rsplit("}", 1)[-1]
        if tag == "ns": nsval = elem.text
        elif tag == "text": text = elem.text
        elif tag == "page":
            if nsval == "0" and text and not text.lstrip().lower().startswith(("#redirect", "#ανακατεύθυνση")):
                yield text
            text = nsval = None
            elem.clear()

def main():
    src, dst = sys.argv[1], sys.argv[2]
    limit = int(sys.argv[3]) if len(sys.argv) > 3 else 10**12
    written = 0
    with open(dst, "w", encoding="utf-8") as out, mp.Pool(3) as pool:
        for paras in pool.imap(clean, pages(src), chunksize=16):
            for p in paras:
                out.write(p + "\n")
                written += len(p) + 1
            if written >= limit:
                break
    print(f"{dst}: {written/1e6:.1f}M chars")

if __name__ == "__main__":
    main()
