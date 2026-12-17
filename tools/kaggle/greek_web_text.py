# Greek web text for the Epsilon 2 models of Greek AI Flow (https://github.com/Joji228/GreekAIFlow).
#
# Reads the Greek part of FineWeb-2 (HuggingFaceFW/fineweb-2, data/ell_Grek, ODC-By 1.0) and writes clean training
# text, one passage of whole paragraphs (at most 600 characters) per line:
#   web_el.txt.gz        a spread sample of all the files, about TARGET characters
#   web_forum_el.txt.gz  every page from a forum or discussion site: casual Greek, closest to everyday typing
# Cleaning: characters outside the model's alphabet become spaces; paragraphs in polytonic Greek, mostly non-Greek,
# mostly digits or symbols, very short, or site boilerplate (cookies, terms, "read also") are dropped; repeated
# paragraphs are kept once; any passage holding a sentence of the project's dev or test sets (given only as MD5
# fingerprints, dataset greek-ai-flow-heldout) is dropped. CPU only: no GPU is used.
import gzip, hashlib, json, os, random, re, shutil, sys, time
from multiprocessing import Pool
from pathlib import Path

TARGET = 5.0e9          # characters in web_el
TOTAL_EST = 1.3e11      # characters in all of ell_Grek (measured: 191M characters per 112 MB of parquet)
P_GENERAL = TARGET / TOTAL_EST * 1.15
MAX_LINE = 600
VOCAB = ' !"#$%&\'()*+,-./0123456789:;=?ABCDEFGHIJKLMNOPQRSTUVWXYZ[]`abcdefghijklmnopqrstuvwxyz~«°·»áäèéíóöüāō΄ΆΈΉΊΌΏΐΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩάέήίαβγδεζηθικλμνξοπρςστυφχψωϊϋόύώавеиклнорст–—’…♪'
WORK = Path("/kaggle/working"); TMP = Path("/tmp/fw"); TMP.mkdir(parents=True, exist_ok=True)
FORUM = re.compile(r"forum|insomnia\.gr|e-steki|thread|topic|viewtopic|showthread|community|discussion|/t/|board|kouvent|syzitis|reddit", re.I)
BOILER = re.compile(r"cookie|απορρήτου|όροι χρήσης|όρους χρήσης|copyright|all rights reserved|διαβάστε επίσης|δείτε επίσης|"
                    r"ακολουθήστε μας|newsletter|κοινοποίηση|σύνδεση/εγγραφή|login|log in|sign up|javascript|κάντε κλικ εδώ|"
                    r"διαβάστε περισσότερα|read more|share this|σχετικά άρθρα|tags:|ετικέτες:|πηγή:", re.I)
POLY = re.compile("[\u1f00-\u1fff]")
GREEK = re.compile("[α-ωάέήίόύώϊϋΐΰς]", re.I)
SWAP = {"’": "'", "‘": "'", "“": '"', "”": '"', "–": "-", "—": "-"}
KEEP = set(VOCAB)
TABLE = {}
def table_for(text):
    for c in set(text):
        if c not in TABLE:
            TABLE[c] = c if c in KEEP else SWAP.get(c, " ")
    return {ord(c): TABLE[c] for c in set(text)}

heldout = set()
for p in Path("/kaggle/input").rglob("heldout_md5.txt"):
    heldout.update(l.strip() for l in open(p) if l.strip())
SPLIT = re.compile(r"(?<=[.!;?…»])\s+(?=[«\"'(]?[A-ZΑ-ΩΆ-Ώ0-9])")
def key(s): return hashlib.md5(re.sub(r"\s+", " ", s.strip().lower()).encode()).hexdigest()[:16]
def held(passage):
    if key(passage) in heldout: return True
    return any(len(s) >= 20 and key(s) in heldout for s in SPLIT.split(passage))

def paragraphs(doc):
    for para in doc.split("\n"):
        if len(para) < 30 or POLY.search(para) or BOILER.search(para):
            continue
        para = para.translate(table_for(para))
        para = re.sub(r"([!?.])\1{3,}", r"\1\1\1", para)
        para = re.sub(r"\s+", " ", para).strip(" -|:")
        letters = sum(c.isalpha() for c in para)
        if len(para) < 30 or letters < 0.65 * len(para) or len(GREEK.findall(para)) < 0.5 * letters:
            continue
        yield para

def passages(doc):
    buf = ""
    for para in paragraphs(doc):
        if len(para) > MAX_LINE:
            for s in SPLIT.split(para):
                if buf and len(buf) + 1 + len(s) > MAX_LINE: yield buf; buf = ""
                if len(s) <= MAX_LINE: buf = (buf + " " + s).strip()
            continue
        if buf and len(buf) + 1 + len(para) > MAX_LINE: yield buf; buf = ""
        buf = (buf + " " + para).strip()
    if buf: yield buf

def work(path_in_repo):
    from huggingface_hub import hf_hub_download
    import pyarrow.parquet as pq
    name = Path(path_in_repo).stem
    rng = random.Random(name)
    t0 = time.time()
    for attempt in range(5):
        try:
            local = hf_hub_download("HuggingFaceFW/fineweb-2", path_in_repo, repo_type="dataset", local_dir=str(TMP / name))
            break
        except Exception as e:
            print(name, "download failed", type(e).__name__, flush=True); time.sleep(30 * (attempt + 1))
    else:
        return {"file": name, "error": "download"}
    dl = time.time() - t0
    stats = {"file": name, "docs": 0, "general_docs": 0, "forum_docs": 0, "general_chars": 0, "forum_chars": 0, "held": 0}
    with gzip.open(WORK / f"part_{name}_general.txt.gz", "wt", encoding="utf-8", compresslevel=3) as g, \
         gzip.open(WORK / f"part_{name}_forum.txt.gz", "wt", encoding="utf-8", compresslevel=3) as fo:
        for batch in pq.ParquetFile(local).iter_batches(columns=["text", "url"], batch_size=20000):
            texts, urls = batch.column(0).to_pylist(), batch.column(1).to_pylist()
            for doc, url in zip(texts, urls):
                stats["docs"] += 1
                forum = bool(url and FORUM.search(url))
                general = rng.random() < P_GENERAL
                if not (forum or general):
                    continue
                for p in passages(doc):
                    if held(p):
                        stats["held"] += 1; continue
                    if forum:
                        fo.write(p + "\n"); stats["forum_chars"] += len(p) + 1
                    if general:
                        g.write(p + "\n"); stats["general_chars"] += len(p) + 1
                stats["forum_docs"] += forum; stats["general_docs"] += general
    shutil.rmtree(TMP / name, ignore_errors=True)
    stats["minutes"] = round((time.time() - t0) / 60, 1); stats["download_min"] = round(dl / 60, 1)
    print(json.dumps(stats), flush=True)
    return stats

def merge(kind, out):
    seen, chars, lines, dup = set(), 0, 0, 0
    with gzip.open(WORK / out, "wt", encoding="utf-8", compresslevel=5) as w:
        for part in sorted(WORK.glob(f"part_*_{kind}.txt.gz")):
            for line in gzip.open(part, "rt", encoding="utf-8"):
                k = int(hashlib.md5(line[:80].lower().encode()).hexdigest()[:15], 16)
                if k in seen:
                    dup += 1; continue
                seen.add(k); w.write(line); chars += len(line); lines += 1
            part.unlink()
    return {"file": out, "chars": chars, "lines": lines, "repeats_dropped": dup}

if __name__ == "__main__":
    from huggingface_hub import HfApi
    print("held-out fingerprints:", len(heldout), flush=True)
    files = sorted(f.path for f in HfApi().list_repo_tree("HuggingFaceFW/fineweb-2", repo_type="dataset",
                   path_in_repo="data/ell_Grek/train", recursive=True) if f.path.endswith(".parquet"))
    print(len(files), "files", flush=True)
    t0 = time.time()
    with Pool(4) as pool:
        stats = pool.map(work, files, chunksize=1)
    print(f"all files in {(time.time()-t0)/60:.0f} min", flush=True)
    summary = {"files": stats, "merged": [merge("general", "web_el.txt.gz"), merge("forum", "web_forum_el.txt.gz")]}
    json.dump(summary, open(WORK / "stats.json", "w"), indent=1)
    print(json.dumps(summary["merged"]), flush=True)
    for out in ("web_el.txt.gz", "web_forum_el.txt.gz"):
        lines = []
        for i, line in enumerate(gzip.open(WORK / out, "rt", encoding="utf-8")):
            if i % 20011 == 0: lines.append(line)
            if len(lines) >= 60: break
        (WORK / f"sample_{out[:-7]}.txt").write_text("".join(lines), encoding="utf-8")
    print("done", flush=True)
