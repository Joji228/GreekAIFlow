"""The list of Greek words the typo search consults: every word seen at least --min times in the Greek Wikipedia, packed
into a Bloom filter (models/greek-words.gafw, read by src/GreekAIFlow.Core/WordList.cs). No text can be read back from it.

    python3 tools/make_word_list.py data/raw/elwiki-latest-pages-articles.xml.bz2 models/greek-words.gafw
"""
import argparse
import bz2
import collections
import re
import struct

WORD = re.compile(r"[α-ωάέήίόύώϊϋΐΰς]+")
MASK = (1 << 64) - 1


def hashes(word):
    """Two hashes of a word (FNV-1a over its letters, then mixed). WordList.cs does the same."""
    h = 14695981039346656037
    for c in word:
        h = ((h ^ ord(c)) * 1099511628211) & MASK
    h = ((h ^ (h >> 33)) * 0xff51afd7ed558ccd) & MASK
    h = ((h ^ (h >> 33)) * 0xc4ceb9fe1a85ec53) & MASK
    h ^= h >> 33
    return h & 0xffffffff, (h >> 32) | 1


def pack(words, bits_per_word, k):
    size = (len(words) * bits_per_word + 7) // 8 * 8
    bits = bytearray(size // 8)
    for w in words:
        a, b = hashes(w)
        for i in range(k):
            j = (a + i * b) % size
            bits[j >> 3] |= 1 << (j & 7)
    return struct.pack("<4sIIII", b"GAFW", 1, size, k, len(words)) + bytes(bits)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("dump", help="elwiki-latest-pages-articles.xml.bz2")
    ap.add_argument("out")
    ap.add_argument("--min", type=int, default=3, help="times a word must appear")
    ap.add_argument("--bits_per_word", type=int, default=12)
    ap.add_argument("--hashes", type=int, default=8)
    a = ap.parse_args()
    count = collections.Counter()
    with bz2.open(a.dump, "rt", encoding="utf-8", errors="replace") as f:
        while chunk := f.read(1 << 24):
            count.update(WORD.findall((chunk + f.readline()).lower()))
    words = sorted(w for w, n in count.items() if n >= a.min)
    data = pack(words, a.bits_per_word, a.hashes)
    with open(a.out, "wb") as out:
        out.write(data)
    print(f"{len(words):,} words, {len(data):,} bytes")


if __name__ == "__main__":
    main()
