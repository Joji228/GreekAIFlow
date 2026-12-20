# The Library: the training files for the Epsilon 2 models of Greek AI Flow (https://github.com/Joji228/GreekAIFlow).
#
# Reads every text source once and writes it as character ids (one byte per character, ids from vocab.json), ready
# for the Epsilon 2 Big teachers and the Epsilon 2 student:
#   train/SOURCE.tidy.u8   Greek lines where every word is correctly written (Hunspell el_GR dictionary + word counts):
#                          the targets the Big Fixer learns to write
#   train/SOURCE.rest.u8   the other Greek lines (casual, unaccented, rare words, typos): read by the Big Reader
#   train/SOURCE.u8        English sources (all of it)
#   dev/SOURCE.u8, test/SOURCE.u8   lines of the dev and test buckets (see gaf/data.py), up to CAP characters each
#   meta.json              the alphabet, id maps for training-time changes (no accents, capitals), counts, drop reasons
#   samples/SOURCE.txt     a few hundred lines of each file, decoded, to look at
# Lines are separated by id 1 (newline). Long lines are cut at sentence ends into pieces of at most MAX_LINE characters.
#
# Kept out of every training file:
#   - lines of the dev and test buckets (by an MD5 of the source line, as in gaf/data.py)
#   - any line holding a sentence of the project's dev or test sets, the Typo Test or the Everyday Test
#     (heldout.txt: phrases of 25+ characters, searched anywhere in the line; shorter everyday phrases are left in)
#   - repeats: a line whose start (first 100 characters, case and spacing ignored) was already kept is dropped;
#     dev and test lines come first, so no training line repeats one of them
# English web text (FineWeb, ODC-By 1.0) is read here as well. CPU only: no GPU is used.
import gzip, hashlib, json, os, random, re, subprocess, sys, time, unicodedata
from collections import Counter, deque
from multiprocessing import get_context
from pathlib import Path
import numpy as np
try:
    import ahocorasick
except ImportError:                        # on Kaggle
    subprocess.run([sys.executable, "-m", "pip", "install", "-q", "pyahocorasick"], check=True)

IN = Path(os.environ.get("LIB_IN", "/kaggle/input"))
OUT = Path(os.environ.get("LIB_OUT", "/kaggle/working"))
TMP = Path(os.environ.get("LIB_TMP", "/tmp/library"))
LIMIT = int(os.environ.get("LIB_LIMIT", "0"))                  # lines per source, for a quick test
WEB_EN = float(os.environ.get("LIB_WEB_EN", "1.5e9"))          # characters of English web text
CAP = float(os.environ.get("LIB_CAP", "3e6"))                  # characters per dev or test file
MAX_LINE, BATCH, WORKERS = 600, 20000, 4

# Sources, in the order repeats are resolved (the first copy is kept). Greek ones get the tidy/rest split.
SOURCES = [
    ("wiki_el", ["wiki_el.txt.gz"], "el"),
    ("news_el", ["news_el.txt.gz"], "el"),
    ("mixtape_el", ["codeswitch_el.txt.gz"], "el"),
    ("tweets_el", ["tweets_el.txt.gz"], "el"),
    ("reviews_el", ["reviews_el.txt.gz"], "el"),
    ("subs_el", ["subs_el.txt.gz", "subs_el_b.txt.gz"], "el"),
    ("forum_el", ["web_forum_el.txt.gz"], "el"),
    ("web_el", ["web_el.txt.gz"], "el"),
    ("wiki_en", ["wiki_en.txt.gz"], "en"),
    ("subs_en", ["subs_en.txt.gz", "subs_en_b.txt.gz"], "en"),
    ("web_en", ["fineweb"], "en"),
]

# ---------------------------------------------------------------- alphabet
def find(name):
    """The input file, packed or not (Kaggle unpacks .gz files of an uploaded dataset)."""
    for n in (name, name[:-3] if name.endswith(".gz") else name + ".gz"):
        hits = sorted(IN.rglob(n))
        if hits:
            return hits[0]
    return None

VOCAB = json.load(open(find("vocab.json"), encoding="utf-8"))
for c in "ΎΪΫΰ":                       # Greek letters the first alphabet missed: added at the end, old ids unchanged
    if c not in VOCAB:
        VOCAB.append(c)
assert len(VOCAB) < 256
ID = {c: i for i, c in enumerate(VOCAB)}
UNK, NL = 0, 1
SWAP = {"’": "’", "‘": "'", "“": '"', "”": '"', "„": '"', "−": "-", "‐": "-", "‑": "-", "´": "'", "ʼ": "'",
        "\t": " ", "\u00a0": " ", "\u2009": " ", "\u202f": " ", "µ": "μ", "ı": "i"}
DELETE = {"\u00ad", "\u200b", "\u200c", "\u200d", "\ufeff", "\r"}
POLY = re.compile("[\u1f00-\u1fff]")
TABLE = {}

def clean_table(text):
    """Each character -> itself if it is in the alphabet, else its standard form (ί written with the polytonic code
    point is the same letter as ί), a plain stand-in (“ -> "), its letter without marks (ç -> c), or <unk>."""
    for c in set(text):
        if c not in TABLE:
            if c in DELETE:
                TABLE[c] = ""
                continue
            d = SWAP.get(c, unicodedata.normalize("NFC", c))
            if d not in ID:
                base = unicodedata.normalize("NFD", c)[0]
                d = base if base in ID else "\x00"
            TABLE[c] = d
    return {ord(c): TABLE[c] for c in set(text)}

def clean(text):
    return text.translate(clean_table(text))

TO_ID = {ord(c): chr(i) for i, c in enumerate(VOCAB) if len(c) == 1}
TO_ID[0] = "\x00"

def encode(cleaned):
    return cleaned.translate(TO_ID).encode("latin-1")

# ---------------------------------------------------------------- held-out sentences
def norm(s):
    return re.sub(r"\s+", " ", s.strip().lower())

def key(s):
    return hashlib.md5(norm(s).encode()).hexdigest()[:16]

SPLIT = re.compile(r"(?<=[.!;?…»])\s+(?=[«\"'(]?[A-ZΑ-ΩΆ-Ώ0-9])")
A = None

def load_heldout():
    """Phrases of 25+ characters, searched anywhere in a line (lower case, spaces collapsed). Shorter ones are left in:
    they are everyday phrases («Τι κάνεις;», "I don't know.") that the text holds in every form anyway."""
    import ahocorasick
    global A
    A = ahocorasick.Automaton()
    n = short = 0
    for line in open(find("heldout.txt"), encoding="utf-8"):
        s = norm(line)
        if len(s) >= 25:
            A.add_word(s, n); n += 1
        elif s:
            short += 1
    A.make_automaton()
    return n, short

def held(low):
    return next(A.iter(low), None) is not None

# ---------------------------------------------------------------- tidy Greek
GREEK_WORD = re.compile(r"[α-ωάέήίόύώϊϋΐΰςΑ-ΩΆΈΉΊΌΎΏΪΫ]+")
SYLLABLE = re.compile(r"αι|ει|οι|ου|υι|αυ|ευ|ηυ|[αεηιουω]")
STRIP = str.maketrans("άέήίόύώϊϋΐΰ", "αεηιουωιυιυ")
COUNT, BEST, DICT = {}, Counter(), set()   # word counts; spelling without accents -> its most common form; dictionary

def load_words():
    for l in open(find("words_el.tsv"), encoding="utf-8"):
        w, n = l.rstrip("\n").split("\t")
        COUNT[w] = int(n)
        BEST[w.translate(STRIP)] = max(BEST[w.translate(STRIP)], int(n))
    DICT.update(l.strip() for l in open(find("el_GR_words.txt"), encoding="utf-8"))

def right(w, elided=False):
    """A correctly written Greek word. In the Greek spelling dictionary (Hunspell el_GR) and not a rare way of writing
    a common word (under 0.2% as often as the usual accent: catches the dictionary's own slips, like «κάτοικους»);
    or, for words the dictionary lacks (new words, loanwords), seen 20+ times and at least 5% as often as the usual
    accent. Capitalised words the counts have never seen are names. «από», «όποιος», «έκτασή (της)» pass;
    «απο», «ειναι», «πρίν», «γιά» do not."""
    l = w.lower()
    if elided:                                   # σ', απ', ν' ...
        return True
    n, best = COUNT.get(l, 0), BEST[l.translate(STRIP)]
    if w in DICT or l in DICT:
        return n >= 0.002 * best
    if w[0].isupper() and best == 0:
        return True
    return n >= 20 and n >= 0.05 * best

GLUED = re.compile(r"[α-ωάέήίόύώϊϋΐΰς][0-9]|[,;!?][^\s\d\"'»)\]…!?.]")
WORD_AT = re.compile(r"([α-ωάέήίόύώϊϋΐΰςΑ-ΩΆΈΉΊΌΎΏΪΫ]+)(['’]?)")

def tidy(line):
    """Every Greek word is correctly written (see right), at most a quarter of them are in capitals (which hide
    accents), and no words are glued to digits or to the punctuation before them."""
    if GLUED.search(line):
        return False
    words = [(m.group(1), m.group(2)) for m in WORD_AT.finditer(line)
             if len(m.group(1)) > 1 and not (m.start() and line[m.start() - 1].isdigit())]   # ό,τι  20ής
    caps = sum(w.isupper() for w, _ in words)
    if caps > 0.25 * max(1, len(words)):
        return False
    return all(right(w, bool(e)) for w, e in words if not w.isupper())

# ---------------------------------------------------------------- lines
def bucket(line):
    return int.from_bytes(hashlib.md5(line.encode("utf-8")).digest()[:4], "little") % 100

def pieces(line):
    if len(line) <= MAX_LINE:
        yield line; return
    buf = ""
    for s in SPLIT.split(line):
        while len(s) > MAX_LINE:
            cut = s.rfind(" ", 0, MAX_LINE)
            cut = cut if cut > MAX_LINE // 2 else MAX_LINE
            if buf: yield buf; buf = ""
            yield s[:cut].strip(); s = s[cut:].strip()
        if buf and len(buf) + 1 + len(s) > MAX_LINE:
            yield buf; buf = ""
        buf = (buf + " " + s).strip()
    if buf: yield buf

def dedupe_key(piece):
    if len(piece) < 50:
        return 0
    return int.from_bytes(hashlib.md5(norm(piece)[:100].encode()).digest()[:8], "little") | 1

BOILER_EN = re.compile(r"cookie|privacy policy|terms of (use|service)|all rights reserved|copyright|subscribe|newsletter|"
                       r"sign up|log in|login|click here|read more|share this|javascript|related posts|posted by|"
                       r"leave a comment|powered by", re.I)
LATIN = re.compile(r"[A-Za-z]")
GREEK = re.compile(r"[α-ωάέήίόύώϊϋΐΰςΑ-ΩΆΈΉΊΌΎΏ]")

def web_passages(doc):
    """English web page -> passages of whole paragraphs (as the Greek web text was made)."""
    buf = ""
    for para in doc.split("\n"):
        para = re.sub(r"\s+", " ", para).strip(" -|:")
        letters = sum(c.isalpha() for c in para)
        if (len(para) < 30 or BOILER_EN.search(para) or letters < 0.65 * len(para)
                or len(LATIN.findall(para)) < 0.9 * letters):
            continue
        if buf and len(buf) + 1 + len(para) > MAX_LINE:
            yield buf; buf = ""
        buf = (buf + " " + para).strip()
    if buf: yield buf

def work(task):
    source, lang, kind, items = task
    out = {}          # category -> [bytes chunks, hashes, lengths]
    stats = Counter()
    if kind == "docs":
        items = [p for doc in items for p in web_passages(doc)]
    for line in items:
        line = line.rstrip("\n")
        if not line.strip():
            continue
        stats["lines"] += 1
        b = bucket(line)
        split = "test" if b < 2 else "dev" if b < 4 else "train"
        if lang == "el" and sum(unicodedata.normalize("NFC", c) not in ID for c in POLY.findall(line)) >= 3:
            stats["dropped: polytonic"] += 1; continue
        if split == "train" and held(norm(line)):
            stats["dropped: holds a test sentence"] += 1; continue
        for p in pieces(line.strip()):
            p = clean(p).strip()
            if len(p) < 2:
                continue
            if split == "train" and held(norm(p)):           # again after the clean-up (“ -> " and so on)
                stats["dropped: holds a test sentence"] += 1; continue
            cat = split
            if split == "train" and lang == "el":
                cat = "train.tidy" if tidy(p) else "train.rest"
            data = encode(p) + b"\x01"
            slot = out.setdefault(cat, [[], [], []])
            slot[0].append(data); slot[1].append(dedupe_key(p)); slot[2].append(len(data))
            stats[f"chars {cat}"] += len(data)
    return source, {c: (b"".join(d), np.array(h, np.uint64), np.array(n, np.uint32)) for c, (d, h, n) in out.items()}, stats

# ---------------------------------------------------------------- reading
def lines_of(path):
    if str(path).endswith(".gz"):
        p = subprocess.Popen(["gzip", "-dc", str(path)], stdout=subprocess.PIPE)
        yield from (l.decode("utf-8", "replace") for l in p.stdout)
        p.wait()
    else:
        yield from open(path, encoding="utf-8", errors="replace")

def fineweb_docs(target):
    from huggingface_hub import HfApi, hf_hub_download
    import pyarrow.parquet as pq
    files = sorted(f.path for f in HfApi().list_repo_tree("HuggingFaceFW/fineweb", repo_type="dataset",
                   path_in_repo="sample/10BT", recursive=True) if f.path.endswith(".parquet"))
    got = 0
    for path in files:
        local = hf_hub_download("HuggingFaceFW/fineweb", path, repo_type="dataset", local_dir=str(TMP / "fw"))
        for batch in pq.ParquetFile(local).iter_batches(columns=["text"], batch_size=2000):
            docs = batch.column(0).to_pylist()
            got += sum(len(d) for d in docs) * 0.8           # about 80% of a page survives the cleaning
            yield docs
            if got >= target:
                return
        os.remove(local)

def tasks():
    for source, files, lang in SOURCES:
        if files == ["fineweb"]:
            if WEB_EN <= 0:
                continue
            n = 0
            for docs in fineweb_docs(WEB_EN):
                yield source, lang, "docs", docs
                n += len(docs)
                if LIMIT and n >= LIMIT: break
            continue
        batch, n = [], 0
        for name in files:
            path = find(name)
            if path is None:
                raise SystemExit(f"missing input: {name}")      # never build with a source silently left out
            for line in lines_of(path):
                batch.append(line); n += 1
                if len(batch) == BATCH:
                    yield source, lang, "lines", batch; batch = []
                if LIMIT and n >= LIMIT: break
        if batch:
            yield source, lang, "lines", batch

# ---------------------------------------------------------------- main
def main():
    t0 = time.time()
    TMP.mkdir(parents=True, exist_ok=True)
    missing = [n for _, files, _ in SOURCES for n in files if n != "fineweb" and find(n) is None]
    if missing:
        raise SystemExit(f"missing inputs: {missing}")
    for _, files, _ in SOURCES:
        for n in files:
            if n != "fineweb": print("input", n, "->", find(n), flush=True)
    n_long, n_short = load_heldout(); load_words()
    print(f"held-out: {n_long} phrases searched anywhere, {n_short} short ones left in; word counts {len(COUNT)}", flush=True)
    files, hashes, lengths, stats = {}, {}, {}, Counter()
    per_source = {s: Counter() for s, _, _ in SOURCES}
    pending = deque()

    def collect(r):
        source, parts, st = r
        per_source[source].update(st); stats.update(st)
        for cat, (data, h, n) in parts.items():
            k = (source, cat)
            if k not in files:
                files[k] = open(TMP / f"{source}.{cat}.u8", "wb"); hashes[k] = []; lengths[k] = []
            files[k].write(data); hashes[k].append(h); lengths[k].append(n)

    with get_context("fork").Pool(WORKERS) as pool:      # workers inherit the loaded tables
        last = None
        for task in tasks():
            pending.append(pool.apply_async(work, (task,)))
            while len(pending) > 2 * WORKERS:
                collect(pending.popleft().get())
            if task[0] != last:
                print(f"{(time.time()-t0)/60:5.1f} min  reading {task[0]}", flush=True); last = task[0]
        while pending:
            collect(pending.popleft().get())
    for f in files.values():
        f.close()
    print(f"{(time.time()-t0)/60:5.1f} min  all sources read", flush=True)

    # Repeats: dev and test lines first, then training lines in source order; the first copy of a line start is kept.
    order = sorted(files, key=lambda k: (k[1].startswith("train"), [s for s, _, _ in SOURCES].index(k[0]), k[1]))
    allh = np.concatenate([np.concatenate(hashes[k]) for k in order])
    first = np.zeros(len(allh), bool)
    nz = np.flatnonzero(allh)
    _, idx = np.unique(allh[nz], return_index=True)
    first[nz[idx]] = True
    first[allh == 0] = True
    del allh

    report = {"sources": {}, "files": {}}
    pos = 0
    for k in order:
        source, cat = k
        n = np.concatenate(lengths[k]); keep = first[pos:pos + len(n)]; pos += len(n)
        folder = "train" if cat.startswith("train") else cat
        name = source + (cat[5:] if cat.startswith("train.") else "") + ".u8"
        (OUT / folder).mkdir(parents=True, exist_ok=True)
        src = np.memmap(TMP / f"{source}.{cat}.u8", dtype=np.uint8, mode="r")
        ends = np.cumsum(n, dtype=np.int64); starts = ends - n
        rng = random.Random(name)
        if folder != "train":
            # a spread sample of at most CAP characters
            take = np.flatnonzero(keep)
            if n[take].sum() > CAP:
                share = CAP / n[take].sum()
                take = np.array([i for i in take if rng.random() < share], dtype=np.int64)
            keep = np.zeros(len(n), bool); keep[take] = True
        written = 0
        with open(OUT / folder / name, "wb") as w:
            step = 1_000_000
            for a in range(0, len(n), step):
                b = min(len(n), a + step)
                chunk = np.asarray(src[starts[a]:ends[b - 1]])
                mask = np.repeat(keep[a:b], n[a:b])
                part = chunk[mask]; w.write(part.tobytes()); written += len(part)
        dropped = int(len(n) - keep.sum())
        report["files"][f"{folder}/{name}"] = {"chars": int(written), "lines": int(keep.sum()),
                                               "repeats_dropped" if folder == "train" else "not_taken": dropped}
        # samples to look at
        (OUT / "samples").mkdir(exist_ok=True)
        picks = sorted(random.Random(1).sample(list(np.flatnonzero(keep)), min(300, int(keep.sum()))))
        with open(OUT / "samples" / f"{folder}_{name[:-3]}.txt", "w", encoding="utf-8") as s:
            for i in picks:
                s.write("".join(VOCAB[j] if j > 1 else ("\n" if j == 1 else "�") for j in src[starts[i]:ends[i]]))
        del src; os.remove(TMP / f"{source}.{cat}.u8")
        print(f"{(time.time()-t0)/60:5.1f} min  {folder}/{name}: {written/1e6:,.1f}M chars", flush=True)

    vocab_ids = {c: i for i, c in enumerate(VOCAB)}
    def id_map(f):
        return [vocab_ids.get(f(c), i) if len(c) == 1 and len(f(c)) == 1 else i for i, c in enumerate(VOCAB)]
    no_accents = lambda c: unicodedata.normalize("NFC", "".join(x for x in unicodedata.normalize("NFD", c)
                                                                 if unicodedata.category(x) != "Mn"))
    report.update({
        "vocab": VOCAB,
        "map_no_accents": id_map(no_accents),
        "map_capitals": id_map(lambda c: no_accents(c).upper() if c != "ς" else "Σ"),
        "sources": {s: dict(c) for s, c in per_source.items()},
        "totals": dict(stats),
        "minutes": round((time.time() - t0) / 60, 1),
    })
    json.dump(report, open(OUT / "meta.json", "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print(json.dumps({k: v for k, v in report.items() if k in ("files", "totals", "minutes")}, ensure_ascii=False, indent=1))

if __name__ == "__main__":
    main()
