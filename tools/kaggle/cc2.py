# CC2: the next candidate for Epsilon 2, the one model of Greek AI Flow (https://github.com/Joji228/GreekAIFlow).
#
# What changed from CC1 (tools/kaggle/cc1.py), and why (docs/DEVELOPMENT.md, "CC2 design"):
#   - The fix head WRITES the right word, letter by letter (a small GRU decoder with attention over the typed word),
#     instead of labelling each typed letter keep / delete / replace / add. CC1's labels were decided letter by
#     letter, so a fix of two or three letters often came out half made ("σποιτια" -> "σποίτια"); and labels cannot
#     express two letters missing side by side. The writer scores whole words, so the app compares the best word it
#     can write with the word as typed, and changes it only when the difference is large ("margin").
#   - No Big Fixer teacher: it is itself a letter labeller (62-65% of real typos, its ceiling); the writer learns
#     from the right words, which every lesson has. The Big Reader still teaches the next-letter part.
#   - Lessons as words (gaf/lessons.py make_words), so every typo is a lesson, plus the commonest Greek spelling
#     slips: endings that sound the same and double letters written single (more_slips).
# The trunk is CC1's: the same GRU (embedding, GRU layers, next-letter output), so the app reads it as before.
#
#   python cc2.py [--init_trunk auto] [--writer_init auto] [--resume_from auto] [--minutes M] [--dry_run] [--tiny]
import argparse, csv, json, math, os, sys, time
from pathlib import Path
import numpy as np
import torch
import torch.nn as nn
import torch.nn.functional as F
from torch.nn.utils.rnn import pack_padded_sequence, pad_packed_sequence

KAGGLE_ARGS = ""
HERE = Path(__file__).resolve().parent
_IN = Path(os.environ.get("BR_IN", "/kaggle/input"))
for _p in [HERE / "big_reader.py"] + sorted(_IN.rglob("big_reader.py")):
    if _p.exists(): sys.path.insert(0, str(_p.parent)); break
import big_reader as BR
import big_fixer as BF
from gaf.lessons import Lessons, load_real
from gaf.writer import WordWriter, window_ids

OUT = Path(os.environ.get("CC2_OUT", "/kaggle/working/cc2"))
LM_T = 256

class CC2(nn.Module):
    def __init__(self, vocab_size, hidden=1024, layers=2, enc=256, dec=256, emb=64):
        super().__init__()
        self.config = dict(vocab_size=vocab_size, hidden=hidden, layers=layers, enc=enc, dec=dec, emb=emb, kind="cc2")
        self.embed = nn.Embedding(vocab_size, hidden)
        self.rnn = nn.GRU(hidden, hidden, layers, batch_first=True)
        self.out = nn.Linear(hidden, vocab_size)
        self.writer = WordWriter(vocab_size, hidden, enc, dec, emb)
    def trunk(self, ids):
        h, _ = self.rnn(self.embed(ids))
        return h

# ------------------------------------------------------------------ windows and targets
def word_spans(words):
    """(start, end) of each word in "\\n" + " ".join(words)."""
    out, p = [], 1
    for w in words: out.append((p, p + len(w))); p += len(w) + 1
    return out

def windows(lines, T):
    """One window per word: the character before it, the word, the character after it (if typed yet), reversed."""
    wins = []
    for i, tw in enumerate(lines):
        n = 1 + len(" ".join(tw))
        for a, e in word_spans(tw):
            stop = e + 1 if e < n else e
            wins.append([i * T + p for p in range(stop - 1, a - 2, -1)])
    L = max(len(w) for w in wins)
    idx = torch.full((len(wins), L), len(lines) * T, dtype=torch.long); lens = torch.empty(len(wins), dtype=torch.long)
    for k, w in enumerate(wins): idx[k, :len(w)] = torch.tensor(w); lens[k] = len(w)
    return idx, lens

def targets(words, idmap, EOW):
    T = max(len(w) for w in words) + 1
    y = torch.full((len(words), T), -100, dtype=torch.long)
    for k, w in enumerate(words):
        ids = [idmap.get(c, 0) for c in w] + [EOW]; y[k, :len(ids)] = torch.tensor(ids)
    return y

def encode_lines(lines, idmap):
    texts = ["\n" + " ".join(tw) for tw in lines]; T = max(len(t) for t in texts)
    x = torch.full((len(texts), T), 1, dtype=torch.long)
    for i, t in enumerate(texts): x[i, :len(t)] = torch.tensor([idmap.get(c, 0) for c in t])
    return x

class WordLessons(torch.utils.data.IterableDataset):
    def __init__(self, root, real_path, batch, seed, lesson_args):
        self.root, self.real_path, self.batch, self.seed, self.lesson_args = root, real_path, batch, seed, lesson_args
    def __iter__(self):
        info = torch.utils.data.get_worker_info()
        seed = self.seed * 100 + (info.id if info else 0)
        src = BF.LineSource(self.root, seed)
        les = Lessons(src.vocab, load_real(self.real_path) if self.real_path else (), seed=seed, **self.lesson_args)
        idmap = {c: i for i, c in enumerate(src.vocab)}; EOW = len(src.vocab)
        while True:
            lines, right = [], []
            while len(lines) < self.batch:
                t = src.line()
                if t is None: continue
                tw, rw, kind = les.make_words(t)
                if len(tw) != len(rw) or sum(len(w) + 1 for w in tw) > BF.MAX_CHARS: continue
                if any(not w or len(w) > 40 for w in tw + rw): continue
                lines.append(tw); right.append(rw)
            x = encode_lines(lines, idmap)
            idx, lens = windows(lines, x.shape[1])
            flat_t = [w for tw in lines for w in tw]; flat_r = [w for rw in right for w in rw]
            y = targets(flat_r, idmap, EOW)
            fix = torch.tensor([a != b for a, b in zip(flat_t, flat_r)])
            yield x, idx, lens, y, fix

# ------------------------------------------------------------------ deciding and scoring
@torch.no_grad()
def judge(model, vocab, typed_list, device, k=4, chunk=64):
    """For every word of every sentence: (best other word the writer can write, its margin over the typed word in
    log-probability). Each word is judged with what the app has when it is typed: the text before it and the
    character after it."""
    idmap = {c: i for i, c in enumerate(vocab)}; V = len(vocab)
    out = []
    model.eval()
    for k0 in range(0, len(typed_list), chunk):
        lines = [t.split(" ") for t in typed_list[k0:k0 + chunk]]
        lines = [[w if w else " " for w in tw] for tw in lines]
        x = encode_lines(lines, idmap).to(device)
        idx, lens = windows(lines, x.shape[1])
        flat = [w for tw in lines for w in tw]
        y = targets(flat, idmap, V).to(device)
        with torch.autocast(device.type, dtype=torch.float16, enabled=device.type == "cuda"):
            h = model.trunk(x)
            idx = idx.to(device)
            enc = model.writer.encode(h, idx, lens, window_ids(x, idx))
            lp_typed = model.writer.word_logp(enc, y)
            toks, score, done = model.writer.beam(enc, torch.tensor([len(w) + 3 for w in flat]), k)
        toks, score, done, lp_typed = toks.cpu(), score.cpu(), done.cpu(), lp_typed.float().cpu()
        w = 0
        for tw in lines:
            row = []
            for word in tw:
                best, margin = word, -99.0
                for b in range(k):
                    if not done[w, b]: continue
                    cand = "".join(vocab[int(j)] for j in toks[w, b] if int(j) < V)
                    if cand != word:
                        best, margin = cand, float(score[w, b] - lp_typed[w]); break
                row.append((word, best, margin)); w += 1
            out.append(row)
    model.train()
    return out

def apply_margin(judged, margin):
    return [" ".join(b if m >= margin else t for t, b, m in row) for row in judged]

def lm_bits(model, arr, device):
    class LM(nn.Module):
        def __init__(s, m): super().__init__(); s.m = m
        def forward(s, ids): return s.m.out(s.m.trunk(ids))
    r = BR.bits_per_char(LM(model), arr, LM_T, device)
    model.train()
    return r

MARGINS = (0.0, 1.0, 2.0, 3.0, 4.0)

def evaluate(model, vocab, lib_devs, fix_devs, device, tag, step, used):
    res = {}
    bits = {k: lm_bits(model, a, device) for k, a in lib_devs.items()}
    w = {k: BR.MIX.get(k, 0) for k in bits}
    bits["mix"] = sum(bits[k] * w[k] for k in bits) / max(1e-9, sum(w.values()))
    for name, rows in fix_devs.items():
        typed, right = [t for t, _ in rows], [r for _, r in rows]
        j = judge(model, vocab, typed, device)
        for mg in MARGINS: res[f"{name}@m{mg:g}"] = BF.score(typed, right, apply_margin(j, mg))
    with open(OUT / "eval.csv", "a", newline="") as f:
        cw = csv.writer(f)
        cw.writerow([tag, step, round(used), "bits"] + [f"{k}={v:.4f}" for k, v in bits.items()])
        for k, v in res.items(): cw.writerow([tag, step, round(used), k] + [f"{a}={b:.4f}" for a, b in v.items()])
    print(f"[{tag}] step {step} bits/char " + "  ".join(f"{k} {v:.3f}" for k, v in bits.items()), flush=True)
    for k, v in res.items():
        print(f"[{tag}] step {step} {k:26} " + "  ".join(f"{a} {b:.1%}" for a, b in v.items()), flush=True)
    res["bits"] = bits
    return res

# ------------------------------------------------------------------ training
def find_input(pattern):
    hits = sorted(_IN.rglob(pattern))
    return hits[0] if hits else None

def train(args, minutes, resume, tag):
    ddp = "LOCAL_RANK" in os.environ
    if ddp:
        if not torch.distributed.is_initialized():
            torch.distributed.init_process_group("nccl", device_id=torch.device("cuda", int(os.environ["LOCAL_RANK"])))
        rank, world = torch.distributed.get_rank(), torch.distributed.get_world_size()
        device = torch.device("cuda", int(os.environ["LOCAL_RANK"])); torch.cuda.set_device(device)
    else:
        rank, world, device = 0, 1, torch.device("cuda" if torch.cuda.is_available() else "cpu")
    root = BR.find_library()
    seed = int(time.time() * 1000) % 2**31 // 128 + 7919 * rank
    lib = BR.Library(root, seed=seed)
    vocab = lib.vocab
    hidden, layers, enc, dec, emb = (64, 1, 32, 32, 16) if args.tiny else (args.hidden, args.layers, args.enc, args.dec, args.emb)
    model = CC2(len(vocab), hidden, layers, enc, dec, emb).to(device)
    step, used, total = 0, 0.0, args.total_minutes * 60
    st = None
    if resume and (resume / "state.pt").exists():
        st = torch.load(resume / "state.pt", map_location=device, weights_only=False)
        model.load_state_dict(st["model"])
        step, used = st["step"], st["used"]
        if rank == 0: print(f"[{tag}] resumed at step {step}, {used/60:.1f} min used", flush=True)
    else:
        if args.init_trunk:
            p = find_input("cc1/model.pt") if args.init_trunk == "auto" else Path(args.init_trunk)
            if p is None: raise SystemExit("--init_trunk auto: no cc1/model.pt in the inputs")
            ck = torch.load(p, map_location="cpu", weights_only=False)
            if ck["vocab"] != vocab: raise SystemExit("CC1's alphabet differs from the Library's")
            sd = {k: v.float() for k, v in ck["model"].items() if k.split(".")[0] in ("embed", "rnn", "out")}
            model.load_state_dict(sd, strict=False)
            if rank == 0: print(f"[{tag}] trunk from {p} (step {ck.get('step')})", flush=True)
        if args.writer_init:
            p = find_input("ww_heads.pt") if args.writer_init == "auto" else Path(args.writer_init)
            if p is None: raise SystemExit("--writer_init auto: no ww_heads.pt in the inputs")
            model.writer.load_state_dict(torch.load(p, map_location="cpu", weights_only=False)["ww"])
            if rank == 0: print(f"[{tag}] writer from {p}", flush=True)
    reader = None
    if not args.no_teachers:
        hits = sorted(BR.IN.rglob("reader/model.pt"))
        if not hits: raise SystemExit("Big Reader not found (a reader/model.pt on the input drive)")
        ck = torch.load(hits[0], map_location="cpu", weights_only=False)
        if ck["vocab"] != vocab: raise SystemExit("the Big Reader's alphabet differs from the Library's")
        reader = BR.Reader(**ck["config"]); reader.load_state_dict({k: v.float() for k, v in ck["model"].items()})
        reader = reader.to(device).half().eval().requires_grad_(False)
        if rank == 0: print(f"teacher Big Reader: {hits[0]} (step {ck.get('step')})", flush=True)
    lm_T = min(LM_T, reader.config["ctx"]) if reader is not None else LM_T
    if reader is not None and device.type == "cuda" and not args.no_compile:
        try:
            fast = torch.compile(reader)
            with torch.no_grad(), torch.autocast("cuda", dtype=torch.float16):
                fast(torch.randint(0, len(vocab), (args.lm_batch, lm_T), device=device))
            reader = fast
            if rank == 0: print("Big Reader compiled", flush=True)
        except Exception as e:
            if rank == 0: print(f"Big Reader compile failed, plain mode: {e!r}"[:400], flush=True)
    head = [p for n, p in model.named_parameters() if n.startswith("writer.")]
    body = [p for n, p in model.named_parameters() if not n.startswith("writer.")]
    groups = [{"params": [p for p in body if p.dim() >= 2], "weight_decay": 0.01, "mult": 1.0},
              {"params": [p for p in body if p.dim() < 2], "weight_decay": 0.0, "mult": 1.0},
              {"params": [p for p in head if p.dim() >= 2], "weight_decay": 0.01, "mult": args.head_lr_mult},
              {"params": [p for p in head if p.dim() < 2], "weight_decay": 0.0, "mult": args.head_lr_mult}]
    opt = torch.optim.AdamW(groups, lr=args.lr, betas=(0.9, 0.99), fused=device.type == "cuda")
    scaler = torch.amp.GradScaler(enabled=device.type == "cuda")
    if st is not None:
        opt.load_state_dict(st["opt"]); scaler.load_state_dict(st["scaler"])
    clock0, step0 = (used, step) if args.fresh_clock and resume and st is not None else (0.0, 0)
    if ddp:
        for p in model.parameters(): torch.distributed.broadcast(p.data, 0)
    real = sorted(BR.IN.rglob("typo_train.jsonl")) or sorted((HERE.parent.parent / "data" / "typo").glob("typo_train.jsonl"))
    lesson_args = dict(shares=tuple(float(v) for v in args.shares.split(",")), real_share=args.real_share,
                       typo_rate=tuple(float(v) for v in args.typo_rate.split(",")), more_slips=not args.no_more_slips)
    if rank == 0: print(f"[{tag}] lessons: {lesson_args}", flush=True)
    data = iter(torch.utils.data.DataLoader(WordLessons(root, real[0] if real else None, args.fix_batch, seed, lesson_args),
                                            batch_size=None, num_workers=args.workers, pin_memory=device.type == "cuda",
                                            prefetch_factor=4 if args.workers else None))
    lib_devs = lib.dev_sets(args.dev_chars) if rank == 0 else {}
    fix_devs = BF.load_dev(vocab) if rank == 0 else {}
    if args.dev_limit and rank == 0: fix_devs = {k: v[:args.dev_limit] for k, v in fix_devs.items()}
    if rank == 0:
        OUT.mkdir(parents=True, exist_ok=True)
        n_all = sum(p.numel() for p in model.parameters()); n_head = sum(p.numel() for p in head)
        print(f"[{tag}] CC2 {hidden}x{layers} + writer: {n_all/1e6:.2f}M weights ({n_head/1e6:.2f}M writer), {world} GPU(s); "
              f"teacher {'on' if reader is not None else 'off'}; dev {[f'{k} {len(v)}' for k, v in fix_devs.items()]}", flush=True)
    log = open(OUT / "log.csv", "a", newline="") if rank == 0 else None
    t0 = time.time(); last_save = t0; seen = 0; avg = {}
    def save():
        if rank != 0: return
        s = {"model": model.state_dict(), "opt": opt.state_dict(), "scaler": scaler.state_dict(), "step": step,
             "used": used + time.time() - t0, "config": model.config, "vocab": vocab}
        torch.save(s, OUT / "state.pt.tmp"); os.replace(OUT / "state.pt.tmp", OUT / "state.pt")
        sd = {k: v.detach().cpu() for k, v in model.state_dict().items()}
        torch.save({"config": model.config, "vocab": vocab, "model": sd, "step": step}, OUT / "model.pt")
        trunk = {k: v for k, v in sd.items() if k.split(".")[0] in ("embed", "rnn", "out")}
        torch.save({"config": {"vocab_size": len(vocab), "hidden": hidden, "layers": layers}, "vocab": vocab, "model": trunk,
                    "step": step}, OUT / "trunk.pt")
    model.train()
    ac = dict(device_type=device.type, dtype=torch.float16, enabled=device.type == "cuda")
    while True:
        elapsed = used + time.time() - t0
        stop = torch.tensor([float(time.time() - t0 > minutes * 60)], device=device)
        if ddp: torch.distributed.all_reduce(stop)
        if stop.item() > 0: break
        lr = BR.lr_at((elapsed - clock0) / total, step - step0, args.lr, args.warmup)
        for g in opt.param_groups: g["lr"] = lr * g["mult"]
        x, y = lib.batch(args.lm_batch, lm_T, device)
        fx, idx, lens, fy, fix = next(data)
        fx, idx, fy, fix = (t.to(device, non_blocking=True) for t in (fx, idx, fy, fix))
        with torch.autocast(**ac):
            h_lm, h_fx = model.trunk(x), model.trunk(fx)
            lm = model.out(h_lm)
            lo = model.writer.logprobs(model.writer.encode(h_fx, idx, lens, window_ids(fx, idx)), fy)
            if reader is not None:
                with torch.no_grad(): t_lm = reader(x)
        ce_lm = F.cross_entropy(lm.float().transpose(1, 2), y)
        tok = F.nll_loss(lo.float().transpose(1, 2), fy, ignore_index=-100, reduction="none")
        valid = (fy != -100).float()
        wgt = valid * torch.where(fix, args.fix_weight, 1.0)[:, None]
        ce_fx = (tok * wgt).sum() / wgt.sum()
        with torch.no_grad():
            ce_fix_words = (tok * valid)[fix].sum() / valid[fix].sum().clamp(min=1)
            ce_ok_words = (tok * valid)[~fix].sum() / valid[~fix].sum().clamp(min=1)
        if reader is not None:
            t = t_lm.float().log_softmax(-1); s = lm.float().log_softmax(-1)
            kd_lm = (t.exp() * (t - s)).sum(-1).mean()
            loss = (1 - args.kd_lm) * ce_lm + args.kd_lm * kd_lm + args.fix_weight_all * ce_fx
        else:
            kd_lm = torch.zeros((), device=device); loss = ce_lm + args.fix_weight_all * ce_fx
        opt.zero_grad(set_to_none=True)
        scaler.scale(loss).backward()
        if ddp:
            for p in model.parameters():
                if p.grad is not None: torch.distributed.all_reduce(p.grad); p.grad /= world
        scaler.unscale_(opt)
        gn = torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
        scaler.step(opt); scaler.update()
        step += 1; seen += (x.numel() + fx.numel()) * world
        if step % 20 == 0 or step < 20:
            vals = {"lm": ce_lm.item() / math.log(2), "kd_lm": kd_lm.item(), "write": ce_fx.item(),
                    "fix_words": ce_fix_words.item(), "ok_words": ce_ok_words.item()}
            if not all(math.isfinite(v) for v in vals.values()): raise SystemExit(f"loss is not finite at step {step}: {vals}")
            avg = {k: v if k not in avg else 0.9 * avg[k] + 0.1 * v for k, v in vals.items()}
            if rank == 0 and step % 100 == 0:
                rate = seen / (time.time() - t0)
                csv.writer(log).writerow([tag, step, round(elapsed), f"{lr:.2e}"] + [f"{v:.4f}" for v in avg.values()] + [f"{gn:.3f}", round(rate)]); log.flush()
                if step % 1000 == 0:
                    print(f"[{tag}] step {step} {elapsed/60:.0f} min  " + "  ".join(f"{k} {v:.3f}" for k, v in avg.items()) +
                          f"  lr {lr:.1e}  {rate/1e3:.0f}k chars/s", flush=True)
        if rank == 0 and time.time() - last_save > args.save_every * 60:
            save(); last_save = time.time()
        if rank == 0 and args.eval_every and step % args.eval_every == 0:
            evaluate(model, vocab, lib_devs, fix_devs, device, tag, step, elapsed)
    rate = seen / (time.time() - t0); used += time.time() - t0; t0 = time.time()
    save()
    res = evaluate(model, vocab, lib_devs, fix_devs, device, tag, step, used) if rank == 0 else {}
    if ddp: torch.distributed.barrier()
    return {"step": step, "rate": rate, "dev": res, "device": device}

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--hidden", type=int, default=1024)
    ap.add_argument("--layers", type=int, default=2)
    ap.add_argument("--enc", type=int, default=256)
    ap.add_argument("--dec", type=int, default=256)
    ap.add_argument("--emb", type=int, default=64)
    ap.add_argument("--minutes", type=float, default=470)
    ap.add_argument("--total_minutes", type=float, default=470)
    ap.add_argument("--lm_batch", type=int, default=128)
    ap.add_argument("--fix_batch", type=int, default=48)
    ap.add_argument("--fix_weight", type=float, default=2.0)       # letters of words that need a fix count this much more
    ap.add_argument("--fix_weight_all", type=float, default=1.0)   # the writing lesson against the next-letter lesson
    ap.add_argument("--shares", default="0.15,0.35,0.05,0.20,0.25")
    ap.add_argument("--real_share", type=float, default=0.15)
    ap.add_argument("--typo_rate", default="0.05,0.20")
    ap.add_argument("--no_more_slips", action="store_true")
    ap.add_argument("--lr", type=float, default=5e-4)
    ap.add_argument("--head_lr_mult", type=float, default=2.0)
    ap.add_argument("--warmup", type=int, default=1000)
    ap.add_argument("--kd_lm", type=float, default=0.7)
    ap.add_argument("--workers", type=int, default=1)       # per GPU; the Kaggle machine has 4 CPU cores
    ap.add_argument("--save_every", type=float, default=30)
    ap.add_argument("--eval_every", type=int, default=5000)
    ap.add_argument("--dev_chars", type=int, default=200_000)
    ap.add_argument("--dev_limit", type=int, default=0)
    ap.add_argument("--init_trunk", default="")        # CC1's model.pt, or "auto" (cc1/model.pt in the inputs)
    ap.add_argument("--writer_init", default="")       # a trained writer (ww_heads.pt from the CPU trial), or "auto"
    ap.add_argument("--resume_from", default="")       # a folder with state.pt, or "auto" (cc2/state.pt in the inputs)
    ap.add_argument("--fresh_clock", action="store_true")
    ap.add_argument("--dry_run", action="store_true")
    ap.add_argument("--tiny", action="store_true")
    ap.add_argument("--no_teachers", action="store_true")
    ap.add_argument("--no_compile", action="store_true")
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
        hits = [p.parent for p in sorted(_IN.rglob("cc2/state.pt"))]
        if not hits: raise SystemExit("--resume_from auto: no cc2/state.pt in the inputs")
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
    a = train(args, args.minutes, resume, "dry-a")
    b = train(args, max(2.0, args.minutes / 3), OUT, "dry-b")
    if rank0:
        report = {"steps_first": a["step"], "steps_after_resume": b["step"], "resume_ok": b["step"] > a["step"],
                  "chars_per_second": round(a["rate"]), "full_run_chars_in_470_min": round(a["rate"] * 470 * 60)}
        json.dump(report, open(OUT / "dry_run.json", "w"), indent=1); print(json.dumps(report, indent=1), flush=True)

if __name__ == "__main__":
    main()
