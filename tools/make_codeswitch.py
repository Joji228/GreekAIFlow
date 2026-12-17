#!/usr/bin/env python3
"""Makes Greek text with English words written in Latin letters, the way people type them today.

Usage: python3 tools/make_codeswitch.py [max_lines_per_source]

Greek text often spells English loanwords in Greek letters (το λινκ, το λάπτοπ, ένα πάρτι). In everyday typing the
same words are usually written in Latin letters (το link, το laptop, ένα party), and the model had seen too little
of that: it wrote report, restart and link in Greek letters. This takes training lines that hold such a loanword
and writes it in Latin letters (70% of the time per word, so both spellings stay possible). Grammar is untouched:
these loanwords do not change their ending in Greek. Words that are also names (Τιμ, Τζιμ, Μπραντ) are not
listed, capitalised words in mid-sentence are left alone, and no word is used more than CAP times.

Reads data/text/{subs_el,subs_el_b,tweets_el,reviews_el,news_el,wiki_el}.txt, keeps only lines of the train split
(so no dev or test sentence is used), writes data/text/codeswitch_el.txt and prints how often each word was used.
"""
import random, re, sys
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT))
from gaf.data import split_of

# Greek spelling(s) -> how it is written in Latin letters. Only words that keep one form in Greek.
LOAN = {
    "λινκ": "link", "λίνκ": "link", "λάπτοπ": "laptop", "λαπτοπ": "laptop", "πάρτι": "party", "παρτι": "party",
    "πάρτυ": "party", "κλαμπ": "club", "μέιλ": "mail", "μειλ": "mail", "ίμεϊλ": "email", "ιμέιλ": "email",
    "ημέιλ": "email", "σάιτ": "site", "σάιτς": "sites", "ίντερνετ": "internet", "ιντερνετ": "internet",
    "βίντεο": "video", "βιντεο": "video", "ποστ": "post", "πόστ": "post", "σέρβερ": "server", "σερβερ": "server",
    "μίτινγκ": "meeting", "μιτινγκ": "meeting", "ντεντλάιν": "deadline", "πρότζεκτ": "project", "πρότζεκτς": "projects",
    "φιντμπάκ": "feedback", "γουίκεντ": "weekend", "γουίκεντς": "weekends", "μπάγκ": "bug", "απντέιτ": "update",
    "σόρι": "sorry", "σόρυ": "sorry", "κουλ": "cool", "λάικ": "like", "λάικς": "likes", "τσατ": "chat",
    "πόντκαστ": "podcast", "γκέιμινγκ": "gaming", "γουάιφάι": "wifi", "γουάι φάι": "wifi", "λόγκιν": "login",
    "μπράουζερ": "browser", "μπάκαπ": "backup", "σκρίνσοτ": "screenshot", "μάρκετινγκ": "marketing",
    "μάνατζερ": "manager", "σταρτάπ": "startup", "μπίζνες": "business", "φίτνες": "fitness", "πιλάτες": "pilates",
    "μπέργκερ": "burger", "μπέργκερς": "burgers", "σνακ": "snack", "σνάκς": "snacks", "σόου": "show",
    "σοου": "show", "ριάλιτι": "reality", "τρέιλερ": "trailer", "σπόιλερ": "spoiler", "σπόιλερς": "spoilers",
    "πλέιλιστ": "playlist", "στρίμινγκ": "streaming", "ταμπλέτ": "tablet", "τάμπλετ": "tablet", "μπλουτούθ": "bluetooth",
    "αππ": "app", "απλικέισον": "application", "ντάουνλοουντ": "download", "απλόουντ": "upload", "κλάουντ": "cloud",
    "σέιλ": "sale", "αουτλετ": "outlet", "άουτλετ": "outlet",
    "σι-ι-όου": "CEO", "ρίπορτ": "report", "ριπορτ": "report", "ρεστάρτ": "restart", "σέτινγκς": "settings",
    "ντελίβερι": "delivery", "ντιλίβερι": "delivery",
    "σοπινγκ": "shopping", "σόπινγκ": "shopping", "λόουνζ": "lounge",
    "πάσγουορντ": "password", "φάιλ": "file", "φόλντερ": "folder", "ονλάιν": "online", "οφλάιν": "offline",
    "ίνφλουενσερ": "influencer", "ινφλουένσερ": "influencer", "ινφλουένσερς": "influencers", "φόλοουερς": "followers",
    "φόλοουερ": "follower", "στόρι": "story", "στόρυ": "story", "στόρις": "stories", "χάσταγκ": "hashtag",
    "τουίτ": "tweet", "τουίτερ": "Twitter", "φέισμπουκ": "Facebook", "ινσταγκράμ": "Instagram", "γιουτιούμπ": "YouTube",
    "γκουγκλ": "Google", "νετφλιξ": "Netflix", "σπότιφαϊ": "Spotify", "άιφον": "iPhone", "ζουμ": "Zoom",
    "οκ": "ok", "οκέι": "okay", "όκεϊ": "okay",
}
WORD = re.compile(r"(?<![\w-])(" + "|".join(sorted(map(re.escape, LOAN), key=len, reverse=True)) + r")(?![\w-])", re.I)
SOURCES = ["subs_el", "subs_el_b", "tweets_el", "reviews_el", "news_el", "wiki_el"]
KEEP = 0.3     # share of loanwords left in Greek letters
CAP = 3000     # uses per word at most, so βίντεο and πάρτι do not crowd out the rest

def latin(match, rng, used):
    g = match.group(0)
    start = match.start()
    before = match.string[:start].rstrip()
    if g[0].isupper() and before and before[-1] not in ".!;?:\"«(-":
        return g          # capitalised in mid-sentence: probably a name (Τιμ, Μπραντ), left alone
    if used[g.lower()] >= CAP or rng.random() < KEEP:
        return g
    used[g.lower()] += 1
    e = LOAN[g.lower()]
    if g.isupper() and len(g) > 1:
        return e.upper()
    if g[0].isupper() and e[0].islower():
        return e[0].upper() + e[1:]
    return e

def main():
    limit = int(sys.argv[1]) if len(sys.argv) > 1 else 10**9
    rng = random.Random(7)
    used, total = Counter(), 0
    with open(ROOT / "data/text/codeswitch_el.txt", "w", encoding="utf-8") as out:
        for source in SOURCES:
            path = ROOT / "data/text" / f"{source}.txt"
            if not path.exists():
                continue
            n = 0
            for line in open(path, encoding="utf-8"):
                if not WORD.search(line) or split_of(line.rstrip("\n")) != "train":
                    continue
                new = WORD.sub(lambda m: latin(m, rng, used), line.rstrip("\n"))
                if new == line.rstrip("\n"):
                    continue
                out.write(new + "\n"); n += 1; total += len(new) + 1
                if n >= limit:
                    break
            print(f"  {source}: {n} lines")
    print(f"codeswitch_el.txt: {total/1e6:.1f}M chars")
    print("most used (written in Latin):", ", ".join(f"{w} {c}" for w, c in used.most_common(40)))
    print("never found:", ", ".join(sorted(w for w in LOAN if w not in used)))

if __name__ == "__main__":
    main()
