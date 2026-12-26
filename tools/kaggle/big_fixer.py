# Big Fixer: the typo teacher of Epsilon 2 Big, for Greek AI Flow (https://github.com/Joji228/GreekAIFlow).
#
# A character-level transformer that reads a whole sentence as typed, in both directions, and labels every typed
# character with how to fix it (gaf/lessons.py: keep / delete / replace by X, and add X after it). It learns from
# lessons made on the fly from the Library's tidy lines (Typo Machine typos, sentences without accents, real Typo Hunt
# fixes, clean sentences) plus clean English lines. It is never shipped: the spellcheck model learns from its labels.
#
#   python big_fixer.py [--minutes M] [--dry_run] [--resume_from DIR] [--tiny]
# Needs on the input drive: the Library (notebook epsilon-2-library), the code (gaf/ with typos.py, typo_profile.json,
# lessons.py), typo_train.jsonl and the dev sets (dev_typo, dev_spell_fix, dev_no_accents, dev_spell_ok).
# Dev numbers, per set and per "sure" threshold: typos fixed, typos changed into another wrong word, correct words
# changed (the Hands-Off measure), sentences fully right.
import argparse, csv, glob, json, math, os, random, sys, time
from pathlib import Path
import numpy as np
import torch
import torch.nn as nn
import torch.nn.functional as F

KAGGLE_ARGS = ""
HERE = Path(__file__).resolve().parent
_IN = Path(os.environ.get("BR_IN", "/kaggle/input"))
for _p in [HERE / "big_reader.py"] + sorted(_IN.rglob("big_reader.py")):   # on Kaggle it comes in the code dataset
    if _p.exists(): sys.path.insert(0, str(_p.parent)); break
import big_reader as BR                                     # shared blocks, the Library, warm-up, clock schedule

def add_code_path():
    for p in [HERE.parent.parent] + sorted(BR.IN.rglob("gaf/lessons.py")):
        root = p if p.is_dir() and (p / "gaf" / "lessons.py").exists() else (p.parent.parent if p.is_file() else None)
        if root is not None and (root / "gaf" / "lessons.py").exists():
            sys.path.insert(0, str(root)); return
    raise SystemExit("gaf/lessons.py not found")
add_code_path()
from gaf.lessons import Lessons, load_real, KEEP, NONE, strip_accents

OUT = Path(os.environ.get("BF_OUT", "/kaggle/working/fixer"))
# Share of lessons per source: tidy Greek lines only (they are the answers), and clean English lines.
MIX = {"wiki_el": .22, "news_el": .14, "web_el": .26, "forum_el": .08, "subs_el": .14, "tweets_el": .02,
       "reviews_el": .02, "mixtape_el": .02, "wiki_en": .04, "subs_en": .03, "web_en": .03}
MAX_CHARS = 500

class Fixer(nn.Module):
    def __init__(self, vocab, d=512, layers=10, heads=8, ff=1376, ctx=576):
        super().__init__()
        self.config = dict(vocab=vocab, d=d, layers=layers, heads=heads, ff=ff, ctx=ctx)
        self.embed = nn.Embedding(vocab, d)
        self.blocks = nn.ModuleList(BR.Block(d, heads, ff, causal=False) for _ in range(layers))
        self.norm = BR.RMSNorm(d)
        self.act = nn.Linear(d, 2 + vocab)
        self.ins = nn.Linear(d, 1 + vocab)
        hd = d // heads
        inv = 1.0 / (10000 ** (torch.arange(0, hd, 2).float() / hd))
        ang = torch.outer(torch.arange(ctx).float(), inv)
        self.register_buffer("cos", ang.cos()[None, None], persistent=False)
        self.register_buffer("sin", ang.sin()[None, None], persistent=False)
        self.apply(BR.Reader._init)
        for b in self.blocks:
            nn.init.normal_(b.proj.weight, std=0.02 / math.sqrt(2 * layers)); nn.init.normal_(b.down.weight, std=0.02 / math.sqrt(2 * layers))
    def forward(self, ids, pad):
        T = ids.shape[1]
        x = self.embed(ids)
        cos, sin = self.cos[:, :, :T], self.sin[:, :, :T]
        mask = (~pad)[:, None, None, :]                      # attend to real characters only
        for b in self.blocks:
            x = b(x, cos, sin, mask)
        h = self.norm(x)
        return self.act(h), self.ins(h)

# ------------------------------------------------------------------ lessons
class LineSource:
    """Random whole lines from the Library's tidy Greek files and its English files."""
    def __init__(self, root, seed):
        self.meta = json.load(open(root / "meta.json", encoding="utf-8")); self.vocab = self.meta["vocab"]
        self.files, w = [], []
        for src, share in MIX.items():
            name = f"{src}.tidy.u8" if src.endswith("_el") else f"{src}.u8"
            f = root / "train" / name
            if not f.exists():
                if os.environ.get("BR_ALLOW_MISSING"): continue
                raise SystemExit(f"missing {f}")
            self.files.append(np.memmap(f, np.uint8, mode="r")); w.append(share)
        self.w = np.array(w) / sum(w); self.rng = np.random.default_rng(seed)
    def line(self):
        a = self.files[self.rng.choice(len(self.files), p=self.w)]
        s = int(self.rng.integers(0, len(a) - 1300))
        chunk = a[s:s + 1300]
        nl = np.flatnonzero(chunk == 1)
        if len(nl) < 2: return None
        ids = chunk[nl[0] + 1:nl[1]]
        t = "".join(self.vocab[i] if i > 1 else "\x00" for i in ids.tolist())
        if "\x00" in t or len(t) < 8: return None
        if len(t) > MAX_CHARS:
            cut = t.rfind(" ", 0, MAX_CHARS); t = t[:cut if cut > 50 else MAX_CHARS]
        return t

class LessonStream(torch.utils.data.IterableDataset):
    def __init__(self, root, real_path, batch, seed, lesson_args=None):
        self.root, self.real_path, self.batch, self.seed = root, real_path, batch, seed
        self.lesson_args = lesson_args or {}
    def __iter__(self):
        info = torch.utils.data.get_worker_info()
        seed = self.seed * 100 + (info.id if info else 0)
        src = LineSource(self.root, seed)
        les = Lessons(src.vocab, load_real(self.real_path) if self.real_path else (), seed=seed, **self.lesson_args)
        while True:
            rows = []
            while len(rows) < self.batch:
                t = src.line()
                if t is None: continue
                text, acts, ins, kind = les.make(t)
                if len(text) > MAX_CHARS + 20: continue
                rows.append(les.encode(text, acts, ins))
            T = max(len(r[0]) for r in rows)
            x = torch.full((len(rows), T), 1, dtype=torch.long); a = torch.full((len(rows), T), -100, dtype=torch.long)
            b = torch.full((len(rows), T), -100, dtype=torch.long); pad = torch.ones((len(rows), T), dtype=torch.bool)
            for i, (xi, ai, bi) in enumerate(rows):
                n = len(xi); x[i, :n] = torch.tensor(xi); a[i, :n] = torch.tensor(ai); b[i, :n] = torch.tensor(bi); pad[i, :n] = False
            yield x, a, b, pad

# ------------------------------------------------------------------ dev scoring
def load_dev(vocab):
    """Dev sets as (name, typed, right) sentences."""
    sets = {}
    for name in ("dev_typo", "dev_spell_fix", "dev_no_accents", "dev_spell_ok"):
        hits = sorted(BR.IN.rglob(f"{name}.jsonl")) or sorted((HERE.parent.parent / "data" / "sets").glob(f"{name}.jsonl"))
        if not hits: continue
        rows = [json.loads(l) for l in open(hits[0], encoding="utf-8")]
        sets[name] = [(r.get("typed", r["text"]), r["text"]) for r in rows if len(r["text"]) <= MAX_CHARS][:1000]
    if "dev_spell_ok" in sets:   # correct sentences with one accented word left unaccented: the common case in typing
        rng, one = random.Random(7), []
        for _, right in sets["dev_spell_ok"]:
            words = right.split(" ")
            k = [i for i, w in enumerate(words) if strip_accents(w) != w]
            if not k: continue
            i = rng.choice(k)
            one.append((" ".join(words[:i] + [strip_accents(words[i])] + words[i + 1:]), right))
        sets["dev_one_accent"] = one[:500]
    return sets

@torch.no_grad()
def fix_sentences(model, vocab, typed_list, device, sure):
    """Apply the model's labels: a change is made only where the model is at least `sure` that the character needs
    one. Returns the fixed sentences, one list per threshold in `sure`."""
    idx = {c: i for i, c in enumerate(vocab)}
    outs = {s: [] for s in sure}
    model.eval()
    for k in range(0, len(typed_list), 64):
        part = ["\n" + t for t in typed_list[k:k + 64]]
        T = max(len(t) for t in part)
        x = torch.full((len(part), T), 1, dtype=torch.long); pad = torch.ones((len(part), T), dtype=torch.bool)
        for i, t in enumerate(part):
            x[i, :len(t)] = torch.tensor([idx.get(c, 0) for c in t]); pad[i, :len(t)] = False
        with torch.autocast(device.type, dtype=torch.float16, enabled=device.type == "cuda"):
            la, li = model(x.to(device), pad.to(device))
        pa, pi = la.float().softmax(-1).cpu(), li.float().softmax(-1).cpu()
        for s in sure:
            for i, t in enumerate(part):
                out = []
                for j, c in enumerate(t):
                    a = pa[i, j]; b = pi[i, j]
                    if 1 - a[KEEP] >= s:
                        best = int(a[1:].argmax()) + 1
                        out.append("" if best == 1 else vocab[best - 2])
                    else:
                        out.append(c)
                    if 1 - b[NONE] >= s:
                        out.append(vocab[int(b[1:].argmax())])
                outs[s].append("".join(out)[1:])
    model.train()
    return outs

def score(typed, right, got):
    """Word by word, for sentences whose word count did not change."""
    c = {"typos": 0, "fixed": 0, "wrong fix": 0, "ok words": 0, "ok changed": 0, "sentences": 0, "sentence right": 0}
    for t, r, g in zip(typed, right, got):
        c["sentences"] += 1; c["sentence right"] += g == r
        tw, rw, gw = t.split(" "), r.split(" "), g.split(" ")
        if not (len(tw) == len(rw) == len(gw)):
            c["typos"] += sum(a != b for a, b in zip(tw, rw)); c["ok words"] += 1; c["ok changed"] += 1; continue
        for a, b, o in zip(tw, rw, gw):
            if a != b:
                c["typos"] += 1; c["fixed"] += o == b; c["wrong fix"] += (o != b and o != a)
            else:
                c["ok words"] += 1; c["ok changed"] += o != a
    return {"fixed": c["fixed"] / max(1, c["typos"]), "wrong fix": c["wrong fix"] / max(1, c["typos"]),
            "ok changed": c["ok changed"] / max(1, c["ok words"]), "sentence right": c["sentence right"] / max(1, c["sentences"])}

def evaluate(model, vocab, dev, device, tag, step, used, sure=(0.5, 0.7, 0.9)):
    res = {}
    for name, rows in dev.items():
        typed, right = [t for t, _ in rows], [r for _, r in rows]
        got = fix_sentences(model, vocab, typed, device, sure)
        for s in sure:
            res[f"{name}@{s}"] = score(typed, right, got[s])
        again = fix_sentences(model, vocab, got[sure[0]], device, sure[:1])[sure[0]]   # a second pass over its own output
        res[f"{name}@{sure[0]}x2"] = score(typed, right, again)
    with open(OUT / "eval.csv", "a", newline="") as f:
        for k, v in res.items():
            csv.writer(f).writerow([tag, step, round(used), k] + [f"{a}={b:.4f}" for a, b in v.items()])
    for k, v in res.items():
        print(f"[{tag}] step {step} {k:22} " + "  ".join(f"{a} {b:.1%}" for a, b in v.items()), flush=True)
    return res

# ------------------------------------------------------------------ training
def train(args, minutes, resume, tag):
    ddp = "LOCAL_RANK" in os.environ
    if ddp:
        if not torch.distributed.is_initialized():   # once per process: a second start after a stop can fail to connect
            torch.distributed.init_process_group("nccl", device_id=torch.device("cuda", int(os.environ["LOCAL_RANK"])))
        rank, world = torch.distributed.get_rank(), torch.distributed.get_world_size()
        device = torch.device("cuda", int(os.environ["LOCAL_RANK"])); torch.cuda.set_device(device)
    else:
        rank, world, device = 0, 1, torch.device("cuda" if torch.cuda.is_available() else "cpu")
    root = BR.find_library()
    vocab = json.load(open(root / "meta.json", encoding="utf-8"))["vocab"]
    real = sorted(BR.IN.rglob("typo_train.jsonl")) or sorted((HERE.parent.parent / "data" / "typo").glob("typo_train.jsonl"))
    size = dict(d=128, layers=2, heads=4, ff=344) if args.tiny else {}
    model = Fixer(len(vocab), **size).to(device)
    opt = torch.optim.AdamW([{"params": [p for p in model.parameters() if p.dim() >= 2], "weight_decay": 0.1},
                             {"params": [p for p in model.parameters() if p.dim() < 2], "weight_decay": 0.0}],
                            lr=args.lr, betas=(0.9, 0.95), fused=device.type == "cuda")
    scaler = torch.amp.GradScaler(enabled=device.type == "cuda")
    step, used, total = 0, 0.0, args.total_minutes * 60
    if resume and (resume / "state.pt").exists():
        st = torch.load(resume / "state.pt", map_location=device, weights_only=False)
        model.load_state_dict(st["model"]); opt.load_state_dict(st["opt"]); scaler.load_state_dict(st["scaler"])
        step, used = st["step"], st["used"]
        if rank == 0: print(f"[{tag}] resumed at step {step}, {used/60:.1f} min used", flush=True)
    # --fresh_clock: a continuation gets its own warm-up and learning-rate curve over --total_minutes
    clock0, step0 = (used, step) if args.fresh_clock and tag == "run" and resume else (0.0, 0)
    if step0 and rank == 0: print(f"[{tag}] fresh clock from step {step0}", flush=True)
    net = torch.nn.parallel.DistributedDataParallel(model, device_ids=[device.index]) if ddp else model
    seed = int(time.time() * 1000) % 2**31 // 128 + 7919 * rank
    lesson_args = dict(shares=tuple(float(v) for v in args.shares.split(",")), real_share=args.real_share,
                       typo_rate=tuple(float(v) for v in args.typo_rate.split(",")))
    if rank == 0: print(f"[{tag}] lessons: {lesson_args}, fix weight {args.fix_weight}", flush=True)
    data = iter(torch.utils.data.DataLoader(LessonStream(root, real[0] if real else None, args.batch, seed, lesson_args), batch_size=None,
                                            num_workers=args.workers, pin_memory=device.type == "cuda", prefetch_factor=4 if args.workers else None))
    dev = load_dev(vocab) if rank == 0 else {}
    if rank == 0:
        OUT.mkdir(parents=True, exist_ok=True)
        print(f"[{tag}] {sum(p.numel() for p in model.parameters())/1e6:.1f}M weights, {world} GPU(s), {args.batch} lines per GPU; "
              f"dev sets: {[f'{k} {len(v)}' for k, v in dev.items()]}", flush=True)
    log = open(OUT / "log.csv", "a", newline="") if rank == 0 else None
    t0 = time.time(); last_save = t0; seen = 0; loss_avg = None; res = {}
    def save():
        if rank != 0: return
        st = {"model": model.state_dict(), "opt": opt.state_dict(), "scaler": scaler.state_dict(), "step": step,
              "used": used + time.time() - t0, "config": model.config, "vocab": vocab, "mix": MIX}
        torch.save(st, OUT / "state.pt.tmp"); os.replace(OUT / "state.pt.tmp", OUT / "state.pt")
        torch.save({"config": model.config, "vocab": vocab, "model": {k: v.half() for k, v in model.state_dict().items()}, "step": step}, OUT / "model.pt")
    model.train()
    while True:
        elapsed = used + time.time() - t0
        stop = torch.tensor([float(time.time() - t0 > minutes * 60)], device=device)
        if ddp: torch.distributed.all_reduce(stop)
        if stop.item() > 0: break
        lr = BR.lr_at((elapsed - clock0) / total, step - step0, args.lr, args.warmup)
        for g in opt.param_groups: g["lr"] = lr
        x, a, b, pad = (t.to(device, non_blocking=True) for t in next(data))
        with torch.autocast(device.type, dtype=torch.float16, enabled=device.type == "cuda"):
            la, li = net(x, pad)
        if args.fix_weight == 1:
            loss = F.cross_entropy(la.float().transpose(1, 2), a, ignore_index=-100) + F.cross_entropy(li.float().transpose(1, 2), b, ignore_index=-100)
        else:   # characters that need a fix count fix_weight times as much as those to keep
            real = (a != -100).float()
            wa = real * (1 + (args.fix_weight - 1) * ((a != KEEP) & (a != -100)).float())
            wb = real * (1 + (args.fix_weight - 1) * ((b != NONE) & (b != -100)).float())
            la_ = F.cross_entropy(la.float().transpose(1, 2), a, ignore_index=-100, reduction="none")
            li_ = F.cross_entropy(li.float().transpose(1, 2), b, ignore_index=-100, reduction="none")
            loss = (la_ * wa).sum() / wa.sum().clamp(min=1) + (li_ * wb).sum() / wb.sum().clamp(min=1)
        opt.zero_grad(set_to_none=True)
        scaler.scale(loss).backward(); scaler.unscale_(opt)
        gn = torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
        scaler.step(opt); scaler.update()
        step += 1; seen += int((~pad).sum()) * world
        if step % 20 == 0 or step < 20:
            l = loss.item()
            if not math.isfinite(l): raise SystemExit(f"loss is not finite at step {step}")
            loss_avg = l if loss_avg is None else 0.9 * loss_avg + 0.1 * l
            if rank == 0 and step % 100 == 0:
                rate = seen / (time.time() - t0)
                csv.writer(log).writerow([tag, step, round(elapsed), f"{lr:.2e}", f"{loss_avg:.4f}", f"{gn:.3f}", round(rate)]); log.flush()
                if step % 1000 == 0:
                    print(f"[{tag}] step {step} {elapsed/60:.0f} min  loss {loss_avg:.4f}  lr {lr:.1e}  {rate/1e3:.0f}k chars/s", flush=True)
        if rank == 0 and time.time() - last_save > args.save_every * 60:
            save(); last_save = time.time()
        if rank == 0 and args.eval_every and step % args.eval_every == 0:
            evaluate(model, vocab, dev, device, tag, step, elapsed)
    rate = seen / (time.time() - t0); used += time.time() - t0; t0 = time.time()   # the final save must not count this session twice
    save()
    if rank == 0: res = evaluate(model, vocab, dev, device, tag, step, used)
    if ddp: torch.distributed.barrier()
    return {"step": step, "rate": rate, "loss": loss_avg, "dev": res}

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--minutes", type=float, default=480)
    ap.add_argument("--total_minutes", type=float, default=480)
    ap.add_argument("--batch", type=int, default=48)
    ap.add_argument("--lr", type=float, default=5e-4)
    ap.add_argument("--warmup", type=int, default=1000)
    ap.add_argument("--workers", type=int, default=2)
    ap.add_argument("--save_every", type=float, default=30)
    ap.add_argument("--eval_every", type=int, default=5000)
    ap.add_argument("--resume_from", default="")              # a folder with state.pt, or "auto": the Big Fixer run in the inputs
    ap.add_argument("--fresh_clock", action="store_true")
    ap.add_argument("--shares", default="0.20,0.45,0.20,0.15")  # clean, typos, no accents, some accents missing[, spelling slips]
    ap.add_argument("--fix_weight", type=float, default=1.0)      # loss weight of characters that need a fix (KEEP = 1)
    ap.add_argument("--real_share", type=float, default=0.10)    # real Typo Hunt fixes
    ap.add_argument("--typo_rate", default="0.03,0.15")          # share of words spoiled in a typo lesson
    ap.add_argument("--dry_run", action="store_true")
    ap.add_argument("--tiny", action="store_true")
    if len(sys.argv) == 1 and KAGGLE_ARGS:
        sys.argv += KAGGLE_ARGS.split()
    args = ap.parse_args()
    if "LOCAL_RANK" not in os.environ:
        BR.warm(BR.find_library())
    if torch.cuda.device_count() > 1 and "LOCAL_RANK" not in os.environ:
        os.execvp(sys.executable, [sys.executable, "-m", "torch.distributed.run", "--standalone",
                                   f"--nproc_per_node={torch.cuda.device_count()}", __file__] + sys.argv[1:])
    rank0 = int(os.environ.get("RANK", "0")) == 0
    if args.resume_from == "auto":
        hits = [p.parent for p in sorted(BR.IN.rglob("fixer/state.pt"))]
        if not hits: raise SystemExit("--resume_from auto: no fixer/state.pt in the inputs")
        args.resume_from = str(hits[0])
    resume = Path(args.resume_from) if args.resume_from else None
    if resume and resume != OUT and rank0:
        OUT.mkdir(parents=True, exist_ok=True)
        for f in ("state.pt", "log.csv", "eval.csv"):
            if (resume / f).exists(): os.system(f"cp '{resume / f}' '{OUT / f}'")
    if resume: resume = OUT
    if not args.dry_run:
        r = train(args, args.minutes, resume, "run")
        if rank0: print(f"done: step {r['step']}, {r['rate']/1e3:.0f}k chars/s", flush=True)
        return
    a = train(args, args.minutes, None, "dry-a")
    b = train(args, max(2.0, args.minutes / 3), OUT, "dry-b")
    if rank0:
        report = {"steps_first": a["step"], "steps_after_resume": b["step"], "resume_ok": b["step"] > a["step"],
                  "chars_per_second": round(a["rate"]), "full_run_chars_in_480_min": round(a["rate"] * 480 * 60)}
        json.dump(report, open(OUT / "dry_run.json", "w"), indent=1); print(json.dumps(report, indent=1), flush=True)

if __name__ == "__main__":
    main()
