# Typo Hunt: real typing mistakes that people fixed on Greek Wikipedia.
# Kaggle CPU notebook (internet on, dataset greek-ai-flow-words: Greek word counts from the clean training text).
# Reads the full edit history of Greek Wikipedia (elwiki pages-meta-history, CC BY-SA 4.0) from a Wikimedia mirror and
# keeps every article edit that changed one word into a close spelling of it (an accent, or one or two letters added,
# removed, swapped or replaced) where the new word is a common Greek word and the old one is not. Edits that were later
# undone, and the undoing edits themselves, are left out. Writes /kaggle/working/typo_hunt.jsonl.gz, stats.json and
# sample.txt. No user names are kept.
import collections, glob, gzip, json, os, re, shutil, subprocess, sys, time, unicodedata, urllib.request
from xml.etree.ElementTree import iterparse

START = time.time()
LIMIT_S = 11 * 3600            # Kaggle stops a session at 12 hours: write what we have before that
OUT = "/kaggle/working"
DUMPS = ["20261201", "20261101"]
MIRRORS = ["https://dumps.wikimedia.your.org/", "https://ftp.acc.umu.se/mirror/wikimedia.org/dumps/",
           "https://mirror.accum.se/mirror/wikimedia.org/dumps/", "https://dumps.wikimedia.org/"]
UA = {"User-Agent": "greek-ai-flow-typo-hunt/1.0"}


def log(*a):
    print(f"[{(time.time() - START) / 60:6.1f} min]", *a, flush=True)


def download():
    for d in DUMPS:
        for m in MIRRORS:
            url = f"{m}elwiki/{d}/elwiki-{d}-pages-meta-history.xml.7z"
            try:
                r = urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=60)
            except Exception as e:
                log("no", url, str(e)[:60]); continue
            size = int(r.headers.get("Content-Length", 0)); path = "/tmp/history.xml.7z"; got = 0
            log("downloading", url, f"{size / 1e9:.2f} GB")
            with open(path, "wb") as f:
                while True:
                    b = r.read(1 << 22)
                    if not b: break
                    f.write(b); got += len(b)
            if size and got != size:
                log("short download", got, size); continue
            log("downloaded", f"{got / 1e9:.2f} GB")
            return path, d
    sys.exit("no mirror has the history file")


def seven_zip():
    for b in ("7z", "7za", "7zz"):
        if shutil.which(b): return b
    subprocess.run("apt-get -qq update && apt-get -qq install -y p7zip-full", shell=True)
    if shutil.which("7z"): return "7z"
    urllib.request.urlretrieve("https://github.com/ip7z/7zip/releases/download/24.09/7z2409-linux-x64.tar.xz", "/tmp/7z.tar.xz")
    subprocess.run(["tar", "-xf", "/tmp/7z.tar.xz", "-C", "/tmp"], check=True)
    return "/tmp/7zz"


# Words: Greek word counts from the clean training text (Wikipedia articles and news), lower case.
WORDS = {}
for p in glob.glob("/kaggle/input/**/words_el.tsv", recursive=True):
    for line in open(p, encoding="utf-8"):
        w, n = line.rstrip("\n").split("\t"); WORDS[w] = int(n)
log("words", len(WORDS))

GREEK = set("αβγδεζηθικλμνξοπρστυφχψωςάέήίόύώϊϋΐΰΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩΆΈΉΊΌΎΏΪΫ")
LETTER = re.compile(r"\w")


def strip(s):
    return unicodedata.normalize("NFC", "".join(c for c in unicodedata.normalize("NFD", s) if c not in "\u0301\u0308"))


def damerau(a, b):
    if abs(len(a) - len(b)) > 2: return 9
    d = [[0] * (len(b) + 1) for _ in range(len(a) + 1)]
    for i in range(len(a) + 1): d[i][0] = i
    for j in range(len(b) + 1): d[0][j] = j
    for i in range(1, len(a) + 1):
        for j in range(1, len(b) + 1):
            c = a[i - 1] != b[j - 1]
            d[i][j] = min(d[i - 1][j] + 1, d[i][j - 1] + 1, d[i - 1][j - 1] + c)
            if i > 1 and j > 1 and a[i - 1] == b[j - 2] and a[i - 2] == b[j - 1]:
                d[i][j] = min(d[i][j], d[i - 2][j - 2] + 1)
    return d[-1][-1]


def prefix(a, b):
    n = min(len(a), len(b)); lo = 0; step = 4096
    while lo + step <= n and a[lo:lo + step] == b[lo:lo + step]: lo += step
    hi = min(n, lo + step)
    while lo < hi:
        m = (lo + hi + 1) // 2
        if a[lo:m] == b[lo:m]: lo = m
        else: hi = m - 1
    return lo


def suffix(a, b, p):
    la, lb = len(a), len(b); n = min(la, lb) - p; lo = 0; step = 4096
    while lo + step <= n and a[la - lo - step:la - lo] == b[lb - lo - step:lb - lo]: lo += step
    hi = min(n, lo + step)
    while lo < hi:
        m = (lo + hi + 1) // 2
        if a[la - m:la - lo] == b[lb - m:lb - lo]: lo = m
        else: hi = m - 1
    return lo


LINK2 = re.compile(r"\[\[(?:[^\]|]*\|)?([^\]|]*)\]\]")


def sentence(text, at, end):
    """The plain sentence around text[at:end], or None if it holds wiki markup."""
    a = max(text.rfind(". ", 0, at), text.rfind("\n", 0, at), at - 400) + 1
    e = [x for x in (text.find(". ", end), text.find("\n", end)) if x != -1]
    e = min(e + [end + 400]) + 1
    s = LINK2.sub(r"\1", text[a:e]).replace("'''", "").replace("''", "").strip()
    if any(t in s for t in ("{{", "}}", "[[", "]]", "<", ">", "|", "==", "http", "&")) or len(s) < 20: return None
    return s


def change(old, new):
    """The one word an edit changed, as (wrong, right, at, end in new), or None."""
    if abs(len(old) - len(new)) > 3: return None
    p = prefix(old, new); s = suffix(old, new, p)
    if len(old) - p - s > 4 or len(new) - p - s > 4: return None
    L = p
    while L > 0 and LETTER.match(old[L - 1]): L -= 1
    ra, rb = len(old) - s, len(new) - s
    while ra < len(old) and LETTER.match(old[ra]): ra += 1; rb += 1
    wrong, right = old[L:ra], new[L:rb]
    if len(right) < 3 or not set(wrong) <= GREEK or not set(right) <= GREEK or wrong == right: return None
    lw, lr = wrong.lower(), right.lower()
    nr, nw = WORDS.get(lr, 0), WORDS.get(lw, 0)
    if nr < 20 or nw * 50 > nr: return None          # the fix must be a common word, the mistake a rare one
    if strip(lw) == strip(lr): kind = "accent"
    elif damerau(lw, lr) <= 2: kind = "letters"
    else: return None
    return wrong, right, L, rb, kind


def main():
    path, dump = download()
    z = seven_zip(); log("7-zip:", z)
    proc = subprocess.Popen([z, "e", "-so", path], stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, bufsize=1 << 24)
    out = gzip.open(f"{OUT}/typo_hunt.jsonl.gz", "wt", encoding="utf-8")
    st = collections.Counter(); kinds = collections.Counter(); sample = []
    ns = title = None; idx = 0; prev = None; seen = {}; pending = []; nsp = ""
    for ev, el in iterparse(proc.stdout, events=("start", "end")):
        tag = el.tag.rsplit("}", 1)[-1]
        if ev == "start":
            if tag == "page": ns = title = None; idx = 0; prev = None; seen = {}; pending = []
            continue
        if tag == "title": title = el.text
        elif tag == "ns": ns = el.text
        elif tag == "revision":
            st["revisions"] += 1
            if nsp == "": nsp = el.tag[:el.tag.index("}") + 1] if "}" in el.tag else ""
            if ns == "0":
                t = el.find(nsp + "text"); text = (t.text or "") if t is not None else ""
                sha = el.findtext(nsp + "sha1") or str(hash(text))
                if sha in seen and seen[sha] < idx - 1:
                    k = seen[sha]   # a revert to revision k: the edits after k are undone
                    pending = [x for x in pending if not (k < x[0] < idx)]
                    st["reverts"] += 1
                elif prev is not None and text and text != prev:
                    c = change(prev, text)
                    if c:
                        pending.append((idx, c, text, el.findtext(nsp + "timestamp"), el.findtext(nsp + "id"),
                                        (el.findtext(nsp + "comment") or "")[:200]))
                seen.setdefault(sha, idx); prev = text; idx += 1
            el.clear()
        elif tag == "page":
            for i, (wrong, right, at, end, kind), text, ts, rid, comment in pending:
                s = sentence(text, at, end)
                row = {"wrong": wrong, "right": right, "kind": kind, "title": title, "rev": rid, "time": ts, "comment": comment}
                if s:
                    row["sentence"] = s
                    j = s.find(right)
                    if j != -1: row["typed"] = s[:j] + wrong + s[j + len(right):]
                out.write(json.dumps(row, ensure_ascii=False) + "\n")
                st["fixes"] += 1; kinds[kind] += 1; st["with_sentence"] += "typed" in row
                if len(sample) < 300 and len(sample) < st["fixes"] / 50 + 30: sample.append(f"{kind:7} {wrong} → {right}   | {row.get('typed', '')[:120]}")
            st["pages"] += 1
            if ns == "0": st["articles"] += 1
            if st["pages"] % 20000 == 0:
                log(f"pages {st['pages']:,} articles {st['articles']:,} revisions {st['revisions']:,} fixes {st['fixes']:,} ({dict(kinds)})")
            el.clear()
            if time.time() - START > LIMIT_S:
                st["stopped_early"] = 1; log("time limit: stopping"); break
    proc.kill(); out.close()
    st.update({f"kind_{k}": v for k, v in kinds.items()}); st["dump"] = dump; st["minutes"] = round((time.time() - START) / 60, 1)
    json.dump(st, open(f"{OUT}/stats.json", "w"), indent=1)
    open(f"{OUT}/sample.txt", "w", encoding="utf-8").write("\n".join(sample))
    log("done", dict(st))


main()
