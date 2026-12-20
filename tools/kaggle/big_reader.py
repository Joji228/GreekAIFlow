# Big Reader: the reading teacher of Epsilon 2 Big, for Greek AI Flow (https://github.com/Joji228/GreekAIFlow).
#
# A character-level transformer that predicts the next character of Greek and English text, trained on the Library
# (notebook epsilon-2-library). It is never shipped: the app's model (CC1, CC2...) learns from its predictions.
#
#   python big_reader.py [--minutes M] [--dry_run] [--resume_from DIR] [--tiny]
# On a machine with two GPUs it starts itself once per GPU (torchrun) and trains on both (DDP).
# Every SAVE_EVERY minutes it writes OUT/state.pt (weights, optimizer, step, clock) and OUT/model.pt (weights only,
# half precision, with its config and alphabet); OUT/log.csv and OUT/eval.csv hold the training and dev numbers.
# The learning rate follows the clock, not a step count: warm-up, then a cosine down to 10% when the time is up.
# --dry_run: trains for a few minutes, stops and saves, starts again from the saved state, checks the step and loss
# carried over, scores the dev files and Epsilon 1 Big on the same text, and prints how much text a full run reads.
import argparse, csv, glob, json, math, os, random, sys, time
from pathlib import Path
import numpy as np
import torch
import torch.nn as nn
import torch.nn.functional as F

KAGGLE_ARGS = ""        # options for a Kaggle run, which cannot pass any (set when pushing, e.g. "--dry_run --minutes 12")
IN = Path(os.environ.get("BR_IN", "/kaggle/input"))
OUT = Path(os.environ.get("BR_OUT", "/kaggle/working/reader"))

# Share of training characters per source (Greek 80%, English 20%). A source's tidy and rest files are drawn in
# proportion to their sizes. Small sources are kept small so they are not repeated too often.
MIX = {"web_el": .33, "wiki_el": .13, "news_el": .08, "forum_el": .09, "subs_el": .11, "tweets_el": .02,
       "reviews_el": .015, "mixtape_el": .01, "wiki_en": .05, "subs_en": .07, "web_en": .085}
NO_ACCENTS, CAPITALS = 0.10, 0.02        # share of Greek windows read without accents / in capitals

# ------------------------------------------------------------------ the model
class RMSNorm(nn.Module):
    def __init__(self, d):
        super().__init__(); self.w = nn.Parameter(torch.ones(d))
    def forward(self, x):
        return (x.float() * torch.rsqrt(x.float().pow(2).mean(-1, keepdim=True) + 1e-6)).type_as(x) * self.w

def rotary(x, cos, sin):
    a, b = x[..., ::2], x[..., 1::2]
    return torch.stack((a * cos - b * sin, a * sin + b * cos), -1).flatten(-2)

class Block(nn.Module):
    def __init__(self, d, heads, ff, causal=True):
        super().__init__()
        self.heads, self.causal = heads, causal
        self.n1, self.n2 = RMSNorm(d), RMSNorm(d)
        self.qkv = nn.Linear(d, 3 * d, bias=False); self.proj = nn.Linear(d, d, bias=False)
        self.up = nn.Linear(d, 2 * ff, bias=False); self.down = nn.Linear(ff, d, bias=False)
    def forward(self, x, cos, sin, mask=None):
        B, T, D = x.shape
        q, k, v = self.qkv(self.n1(x)).view(B, T, 3, self.heads, D // self.heads).transpose(1, 3).unbind(2)
        cos, sin = cos.to(q.dtype), sin.to(q.dtype)
        q, k = rotary(q, cos, sin), rotary(k, cos, sin)
        x = x + self.proj(F.scaled_dot_product_attention(q, k, v, attn_mask=mask, is_causal=self.causal and mask is None).transpose(1, 2).reshape(B, T, D))
        g, u = self.up(self.n2(x)).chunk(2, -1)
        return x + self.down(F.silu(g) * u)

class Reader(nn.Module):
    def __init__(self, vocab, d=640, layers=12, heads=10, ff=1728, ctx=512):
        super().__init__()
        self.config = dict(vocab=vocab, d=d, layers=layers, heads=heads, ff=ff, ctx=ctx)
        self.embed = nn.Embedding(vocab, d)
        self.blocks = nn.ModuleList(Block(d, heads, ff) for _ in range(layers))
        self.norm = RMSNorm(d)
        self.out = nn.Linear(d, vocab, bias=False)
        hd = d // heads
        inv = 1.0 / (10000 ** (torch.arange(0, hd, 2).float() / hd))
        ang = torch.outer(torch.arange(ctx).float(), inv)
        self.register_buffer("cos", ang.cos()[None, None], persistent=False)
        self.register_buffer("sin", ang.sin()[None, None], persistent=False)
        self.apply(self._init)
        for b in self.blocks:      # smaller start for the layers that add into the running sum
            nn.init.normal_(b.proj.weight, std=0.02 / math.sqrt(2 * layers)); nn.init.normal_(b.down.weight, std=0.02 / math.sqrt(2 * layers))
    @staticmethod
    def _init(m):
        if isinstance(m, (nn.Linear, nn.Embedding)): nn.init.normal_(m.weight, std=0.02)
    def forward(self, ids):
        T = ids.shape[1]
        x = self.embed(ids)
        cos, sin = self.cos[:, :, :T].to(x.dtype), self.sin[:, :, :T].to(x.dtype)
        for b in self.blocks:
            x = b(x, cos, sin)
        return self.out(self.norm(x))

# ------------------------------------------------------------------ the Library
def find_library():
    metas = sorted(IN.rglob("meta.json"))
    metas = [m for m in metas if (m.parent / "train").is_dir()]
    if not metas: raise SystemExit("Library not found (meta.json next to train/)")
    return metas[0].parent

class Library:
    def __init__(self, root, seed):
        self.root = root
        self.meta = json.load(open(root / "meta.json", encoding="utf-8"))
        self.vocab = self.meta["vocab"]
        self.no_acc = torch.tensor(self.meta["map_no_accents"], dtype=torch.long)
        self.caps = torch.tensor(self.meta["map_capitals"], dtype=torch.long)
        self.files, weights = [], []
        for src, share in MIX.items():
            fs = sorted(glob.glob(str(root / "train" / f"{src}*.u8")))
            fs = [f for f in fs if Path(f).name in (f"{src}.u8", f"{src}.tidy.u8", f"{src}.rest.u8")]
            if not fs:
                if os.environ.get("BR_ALLOW_MISSING"): continue          # local tests only
                raise SystemExit(f"Library has no training file for {src}")
            sizes = [os.path.getsize(f) for f in fs]
            for f, n in zip(fs, sizes):
                if n > 10_000:
                    self.files.append((src, np.memmap(f, np.uint8, mode="r")))
                    weights.append(share * n / sum(sizes))
        self.weights = np.array(weights) / sum(weights)
        self.rng = np.random.default_rng(seed)

    def batch(self, B, T, device):
        x = np.empty((B, T + 1), np.uint8)
        which = self.rng.choice(len(self.files), B, p=self.weights)
        greek = np.zeros(B, bool)
        for i, w in enumerate(which):
            src, a = self.files[w]
            s = self.rng.integers(0, len(a) - T - 1)
            x[i] = a[s:s + T + 1]; greek[i] = src.endswith("_el")
        t = torch.from_numpy(x.astype(np.int64))
        r = torch.from_numpy(self.rng.random(B))
        g = torch.from_numpy(greek)
        na = g & (r < NO_ACCENTS); cp = g & (r >= NO_ACCENTS) & (r < NO_ACCENTS + CAPITALS)
        if na.any(): t[na] = self.no_acc[t[na]]
        if cp.any(): t[cp] = self.caps[t[cp]]
        t = t.to(device, non_blocking=True)
        return t[:, :-1], t[:, 1:]

    def dev_sets(self, chars=200_000):
        out = {}
        for f in sorted(glob.glob(str(self.root / "dev" / "*.u8"))):
            a = np.fromfile(f, np.uint8, count=chars)
            if len(a) > 2048: out[Path(f).stem] = a
        return out

def warm(root):
    """Read every training file once, so it sits in memory (the page cache, shared by both GPU processes) and
    training never waits on random reads from the input drive."""
    t0, n = time.time(), 0
    for f in sorted(glob.glob(str(root / "train" / "*.u8"))):
        with open(f, "rb") as h:
            while True:
                b = h.read(64 << 20)
                if not b: break
                n += len(b)
    print(f"read {n/1e9:.2f} GB of training text in {time.time()-t0:.0f} s", flush=True)

# ------------------------------------------------------------------ Epsilon 1 Big, for the gate
class CharLM(nn.Module):              # the GRU of Epsilon 1 / Epsilon 1 Big (gaf/model.py)
    def __init__(self, vocab_size, hidden=384, layers=2):
        super().__init__()
        self.embed = nn.Embedding(vocab_size, hidden)
        self.rnn = nn.GRU(hidden, hidden, layers, batch_first=True)
        self.out = nn.Linear(hidden, vocab_size)
    def forward(self, ids):
        return self.out(self.rnn(self.embed(ids))[0])

def epsilon_1_big(device):
    hits = sorted(IN.rglob("eps1big-1024x3/model.pt"))
    if not hits: return None
    ck = torch.load(hits[0], map_location="cpu", weights_only=False)
    m = CharLM(**ck["config"]); m.load_state_dict(ck["model"]); return m.to(device).eval()

# ------------------------------------------------------------------ scoring
@torch.no_grad()
def bits_per_char(model, arr, T, device, old_vocab=None):
    """Average bits per character over non-overlapping windows; the first 64 characters of each window only give
    context. old_vocab: characters the model does not know (ids >= old_vocab) count as its <unk>."""
    model.eval()
    W = T; ids = torch.from_numpy(arr.astype(np.int64))
    n = (len(ids) - 1) // (W - 64)
    tot = cnt = 0.0
    starts = [i * (W - 64) for i in range(n) if i * (W - 64) + W + 1 <= len(ids)]
    for k in range(0, len(starts), 32):
        xs = torch.stack([ids[s:s + W + 1] for s in starts[k:k + 32]]).to(device)
        x, y = xs[:, :-1], xs[:, 1:]
        if old_vocab:
            x = torch.where(x >= old_vocab, 0, x); y = torch.where(y >= old_vocab, 0, y)
        with torch.autocast(device.type, dtype=torch.float16, enabled=device.type == "cuda"):
            logits = model(x)
        lp = F.cross_entropy(logits.float().transpose(1, 2), y, reduction="none")[:, 64:]
        tot += lp.sum().item(); cnt += lp.numel()
    return tot / cnt / math.log(2)

# ------------------------------------------------------------------ training
def lr_at(frac, step, base, warmup):
    w = min(1.0, (step + 1) / warmup)
    return base * w * (0.1 + 0.9 * 0.5 * (1 + math.cos(math.pi * min(1.0, frac))))

def train(args, minutes, resume, tag):
    ddp = "LOCAL_RANK" in os.environ
    if ddp:
        if not torch.distributed.is_initialized():   # once per process: a second start after a stop can fail to connect
            torch.distributed.init_process_group("nccl", device_id=torch.device("cuda", int(os.environ["LOCAL_RANK"])))
        rank, world = torch.distributed.get_rank(), torch.distributed.get_world_size()
        device = torch.device("cuda", int(os.environ["LOCAL_RANK"])); torch.cuda.set_device(device)
    else:
        rank, world = 0, 1
        device = torch.device("cuda" if torch.cuda.is_available() else "cpu")
    lib = Library(find_library(), seed=int(time.time() * 1000) % 2**31 + 7919 * rank)   # fresh text after a resume
    size = dict(d=128, layers=2, heads=4, ff=344, ctx=128) if args.tiny else {}
    model = Reader(len(lib.vocab), **size).to(device)
    T, B = model.config["ctx"], args.batch
    opt = torch.optim.AdamW([{"params": [p for p in model.parameters() if p.dim() >= 2], "weight_decay": 0.1},
                             {"params": [p for p in model.parameters() if p.dim() < 2], "weight_decay": 0.0}],
                            lr=args.lr, betas=(0.9, 0.95), fused=device.type == "cuda")
    scaler = torch.amp.GradScaler(enabled=device.type == "cuda")
    step, used, total = 0, 0.0, args.total_minutes * 60
    if resume and (resume / "state.pt").exists():
        st = torch.load(resume / "state.pt", map_location=device, weights_only=False)
        model.load_state_dict(st["model"]); opt.load_state_dict(st["opt"]); scaler.load_state_dict(st["scaler"])
        step, used = st["step"], st["used"]
        if rank == 0: print(f"[{tag}] resumed at step {step}, {used/60:.1f} min used, last loss {st.get('loss')}", flush=True)
    net = torch.nn.parallel.DistributedDataParallel(model, device_ids=[device.index]) if ddp else model
    if args.compile and device.type == "cuda":
        # fused GPU code: faster steps. Tried first on a throwaway copy, so a failure only means the plain mode.
        try:
            test = Reader(len(lib.vocab), **size).to(device)
            with torch.autocast("cuda", dtype=torch.float16):
                torch.compile(test)(torch.randint(0, len(lib.vocab), (2, T), device=device)).float().mean().backward()
            del test
            net = torch.compile(net)
            if rank == 0: print(f"[{tag}] compiled", flush=True)
        except Exception as e:
            if rank == 0: print(f"[{tag}] compile failed, plain mode: {e!r}"[:400], flush=True)
    if rank == 0:
        OUT.mkdir(parents=True, exist_ok=True)
        print(f"[{tag}] {sum(p.numel() for p in model.parameters())/1e6:.1f}M weights, {world} GPU(s), batch {B}x{T} per GPU", flush=True)
    log = open(OUT / "log.csv", "a", newline="") if rank == 0 else None
    t0 = time.time(); last_save = t0; seen = 0; loss_avg = None
    devs = lib.dev_sets() if rank == 0 else {}
    def save(final=False):
        if rank != 0: return
        st = {"model": model.state_dict(), "opt": opt.state_dict(), "scaler": scaler.state_dict(), "step": step,
              "used": used + time.time() - t0, "loss": loss_avg, "config": model.config, "vocab": lib.vocab, "mix": MIX}
        torch.save(st, OUT / "state.pt.tmp"); os.replace(OUT / "state.pt.tmp", OUT / "state.pt")
        torch.save({"config": model.config, "vocab": lib.vocab, "model": {k: v.half() for k, v in model.state_dict().items()},
                    "step": step}, OUT / "model.pt")
    def evaluate():
        if rank != 0: return {}
        res = {k: bits_per_char(model, a, T, device) for k, a in devs.items()}
        model.train()
        w = {k: MIX.get(k, 0) for k in res}
        res["mix"] = sum(res[k] * w[k] for k in res) / max(1e-9, sum(w.values()))
        with open(OUT / "eval.csv", "a", newline="") as f:
            csv.writer(f).writerow([tag, step, round(used + time.time() - t0)] + [f"{k}={v:.4f}" for k, v in res.items()])
        print(f"[{tag}] step {step} dev bits/char: " + "  ".join(f"{k} {v:.3f}" for k, v in res.items()), flush=True)
        return res
    model.train()
    while True:
        elapsed = used + time.time() - t0
        stop = torch.tensor([float(time.time() - t0 > minutes * 60)], device=device)
        if ddp: torch.distributed.all_reduce(stop)
        if stop.item() > 0: break
        lr = lr_at(elapsed / total, step, args.lr, args.warmup)
        for g in opt.param_groups: g["lr"] = lr
        x, y = lib.batch(B, T, device)
        with torch.autocast(device.type, dtype=torch.float16, enabled=device.type == "cuda"):
            logits = net(x)
        loss = F.cross_entropy(logits.float().view(-1, logits.shape[-1]), y.reshape(-1))
        opt.zero_grad(set_to_none=True)
        scaler.scale(loss).backward()
        scaler.unscale_(opt)
        gn = torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
        scaler.step(opt); scaler.update()
        step += 1; seen += B * T * world
        l = loss.item() if step % 20 == 0 or step < 20 else None
        if l is not None:
            loss_avg = l if loss_avg is None else 0.9 * loss_avg + 0.1 * l
            if rank == 0 and step % 100 == 0:
                rate = seen / (time.time() - t0)
                csv.writer(log).writerow([tag, step, round(elapsed), f"{lr:.2e}", f"{loss_avg/math.log(2):.4f}", f"{gn:.3f}", round(rate)]); log.flush()
                if step % 1000 == 0:
                    print(f"[{tag}] step {step} {elapsed/60:.0f} min  train {loss_avg/math.log(2):.3f} bits/char  lr {lr:.1e}  {rate/1e3:.0f}k chars/s", flush=True)
        if not math.isfinite(loss.item() if step % 50 == 0 else 0.0):
            raise SystemExit(f"loss is not finite at step {step}")
        if rank == 0 and time.time() - last_save > args.save_every * 60:
            save(); last_save = time.time()
        if rank == 0 and args.eval_every and step % args.eval_every == 0:
            evaluate()
    rate = seen / (time.time() - t0)
    used += time.time() - t0; t0 = time.time()      # the final save must not count this session twice
    save(); res = evaluate()
    if ddp: torch.distributed.barrier()
    return {"step": step, "rate": rate, "loss": loss_avg, "dev": res, "device": device, "lib": lib, "model": model}

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--minutes", type=float, default=560)          # this session's training time
    ap.add_argument("--total_minutes", type=float, default=560)    # the whole run (sets the learning-rate clock)
    ap.add_argument("--batch", type=int, default=32)          # per GPU: 32 x 512 characters fits a 16 GB T4
    ap.add_argument("--lr", type=float, default=5e-4)
    ap.add_argument("--warmup", type=int, default=1000)
    ap.add_argument("--save_every", type=float, default=30)
    ap.add_argument("--eval_every", type=int, default=5000)
    ap.add_argument("--resume_from", default="")
    ap.add_argument("--dry_run", action="store_true")
    ap.add_argument("--tiny", action="store_true", help="a tiny model, for a quick test on a CPU")
    ap.add_argument("--no_compile", dest="compile", action="store_false")
    if len(sys.argv) == 1 and KAGGLE_ARGS:
        sys.argv += KAGGLE_ARGS.split()
    args = ap.parse_args()
    if "LOCAL_RANK" not in os.environ:
        warm(find_library())
    if torch.cuda.device_count() > 1 and "LOCAL_RANK" not in os.environ:
        os.execvp(sys.executable, [sys.executable, "-m", "torch.distributed.run", "--standalone",
                                   f"--nproc_per_node={torch.cuda.device_count()}", __file__] + sys.argv[1:])
    rank0 = int(os.environ.get("RANK", "0")) == 0
    resume = Path(args.resume_from) if args.resume_from else None
    if resume and resume != OUT and rank0:                   # read-only earlier output: copy it in first
        OUT.mkdir(parents=True, exist_ok=True)
        for f in ("state.pt", "log.csv", "eval.csv"):
            if (resume / f).exists(): os.system(f"cp '{resume / f}' '{OUT / f}'")
    if resume:
        resume = OUT
    if not args.dry_run:
        r = train(args, args.minutes, resume, "run")
        if rank0: print(f"done: step {r['step']}, {r['rate']/1e3:.0f}k chars/s", flush=True)
        return
    # dry run: train, stop, resume, check, compare with Epsilon 1 Big, project a full run
    a = train(args, args.minutes, None, "dry-a")
    b = train(args, max(2.0, args.minutes / 3), OUT, "dry-b")
    if not rank0: return
    ok_step = b["step"] > a["step"]
    report = {"steps_first": a["step"], "steps_after_resume": b["step"], "resume_ok": ok_step,
              "chars_per_second": round(a["rate"]), "dev_bits_per_char": a["dev"], "dev_after_resume": b["dev"],
              "full_run_chars_in_560_min": round(a["rate"] * 560 * 60)}
    old = epsilon_1_big(b["device"])
    if old is not None:
        devs = b["lib"].dev_sets()
        e = {k: bits_per_char(old, v, 512, b["device"], old_vocab=184) for k, v in devs.items()}
        w = {k: MIX.get(k, 0) for k in e}
        e["mix"] = sum(e[k] * w[k] for k in e) / max(1e-9, sum(w.values()))
        report["epsilon_1_big_dev"] = {k: round(v, 4) for k, v in e.items()}
    json.dump(report, open(OUT / "dry_run.json", "w"), indent=1)
    print(json.dumps(report, indent=1), flush=True)

if __name__ == "__main__":
    main()
