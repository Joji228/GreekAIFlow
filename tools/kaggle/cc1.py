# CC1: the one model of Greek AI Flow (https://github.com/Joji228/GreekAIFlow) that does every job: it tells Greek
# from English typed on the wrong keyboard, and it fixes Greek spelling, accents and typos.
#
# The model:
#   trunk  - a GRU that reads each typed character once, left to right, and keeps a running state, shaped exactly like
#            Epsilon 1 / 1.1 (embedding, GRU layers, next-character output), so the app's engine runs it as it is.
#   fixer  - at the end of a word, a small GRU reads the trunk's states of the last two words backwards and labels
#            every character: keep / delete / replace by X, and add X after it (gaf/lessons.py). It costs about a
#            tenth of the trunk.
# How it learns, at the same time:
#   - next character on Library text: the right answer, and Big Reader's view of every possible next character;
#   - fixes on lessons (typos, missing accents, real Typo Hunt fixes, clean lines): the right labels, and Big Fixer's
#     view of them. Big Fixer reads the whole sentence; CC1 sees only up to the space after the word.
#
#   python cc1.py [--hidden 768 --layers 3] [--minutes M] [--dry_run] [--resume_from DIR] [--tiny] [--no_teachers]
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
from gaf.lessons import Lessons, load_real, KEEP, NONE

OUT = Path(os.environ.get("CC1_OUT", "/kaggle/working/cc1"))
LM_T = 256                          # characters per next-character window

class CC1(nn.Module):
    def __init__(self, vocab_size, hidden=768, layers=3, head=256):
        super().__init__()
        self.config = dict(vocab_size=vocab_size, hidden=hidden, layers=layers, head=head)
        self.embed = nn.Embedding(vocab_size, hidden)
        self.rnn = nn.GRU(hidden, hidden, layers, batch_first=True)
        self.out = nn.Linear(hidden, vocab_size)
        self.back = nn.GRU(hidden, head, 1, batch_first=True)
        self.act = nn.Linear(hidden + head, 2 + vocab_size)
        self.ins = nn.Linear(hidden + head, 1 + vocab_size)
    def trunk(self, ids):
        h, _ = self.rnn(self.embed(ids))
        return h
    def fixes(self, h, idx, lens):
        """h: trunk states (B, T, H). idx: (N, L) positions into h flattened, each window from its last character
        back to its first, padded with B*T. Returns action and insert logits (N, L, ...) in that same order."""
        H = h.shape[-1]
        flat = torch.cat([h.reshape(-1, H), h.new_zeros(1, H)])
        g = flat[idx]
        packed = pack_padded_sequence(g, lens.cpu(), batch_first=True, enforce_sorted=False)
        o, _ = self.back(packed)
        o, _ = pad_packed_sequence(o, batch_first=True, total_length=idx.shape[1])
        f = torch.cat([g, o.to(g.dtype)], -1)
        return self.act(f), self.ins(f)

def word_windows(x, n, space):
    """Windows of one typed line (x: ids, the first is the newline; n: its length). Window k covers word k-1, the
    space, word k and the character after it (what the app has when that character is typed); word 0's window starts
    at the newline. Returns (positions, scored) per window: positions in reading order; scored marks those that are
    taught (all but the last character after the word, which the window cannot judge yet)."""
    sp = [j for j in range(1, n) if x[j] == space]
    starts, ends = [1] + [s + 1 for s in sp], sp + [n]
    out = []
    for k in range(len(starts)):
        a = 0 if k == 0 else starts[k - 1]
        e = ends[k]
        stop = e + 1 if e < n else e
        pos = list(range(a, stop))
        if not pos: continue
        scored = [True] * len(pos)
        if e < n: scored[-1] = False
        out.append((pos, scored))
    return out

def pack_windows(rows, T, space):
    """Windows of a padded batch, reversed (last character first), as tensors."""
    wins = []
    for i, (x, n) in enumerate(rows):
        for pos, sc in word_windows(x, n, space):
            wins.append(([i * T + p for p in reversed(pos)], list(reversed(sc))))
    L = max(len(p) for p, _ in wins)
    idx = torch.full((len(wins), L), len(rows) * T, dtype=torch.long)
    msk = torch.zeros((len(wins), L), dtype=torch.bool)
    lens = torch.empty(len(wins), dtype=torch.long)
    for w, (p, s) in enumerate(wins):
        idx[w, :len(p)] = torch.tensor(p); msk[w, :len(s)] = torch.tensor(s); lens[w] = len(p)
    return idx, msk, lens

class CC1Lessons(BF.LessonStream):
    """Big Fixer's lessons, plus the word windows."""
    def __iter__(self):
        space = None
        for x, a, b, pad in super().__iter__():
            if space is None:
                space = json.load(open(self.root / "meta.json", encoding="utf-8"))["vocab"].index(" ")
            n = (~pad).sum(1).tolist()
            idx, msk, lens = pack_windows([(x[i].tolist(), n[i]) for i in range(len(n))], x.shape[1], space)
            yield x, a, b, pad, idx, msk, lens

# ------------------------------------------------------------------ warm start
def load_keyboard(model, vocab, path):
    """Copies a keyboard model (.gafm, float32: Epsilon 1.1) of the same size into the trunk. Characters are matched by
    name; those it does not know keep their fresh start."""
    b = Path(path).read_bytes()
    n = int.from_bytes(b[8:12], "little"); head = json.loads(b[12:12 + n]); at = 12 + n
    old = {c: i for i, c in enumerate(head["vocab"])}
    both = [(i, old[c]) for i, c in enumerate(vocab) if c in old]
    new, was = [i for i, _ in both], [j for _, j in both]
    sd = model.state_dict()
    for t in head["tensors"]:
        size = int(np.prod(t["shape"]))
        w = torch.from_numpy(np.frombuffer(b, "<f4", size, at).reshape(t["shape"]).copy()); at += 4 * size
        if t["name"] in ("embed.weight", "out.weight", "out.bias"): sd[t["name"]][new] = w[was].to(sd[t["name"]].device)
        else:
            if sd[t["name"]].shape != w.shape: raise SystemExit(f"--init_trunk: {t['name']} is {tuple(w.shape)}, CC1's is {tuple(sd[t['name']].shape)}")
            sd[t["name"]].copy_(w)
    model.load_state_dict(sd)
    return len(both)

# ------------------------------------------------------------------ teachers
def load_teacher(kind, device):
    env = os.environ.get("CC1_" + kind.upper())
    hits = [Path(env)] if env else sorted(BR.IN.rglob(f"{kind}/model.pt"))
    if not hits: raise SystemExit(f"Big {kind.title()} not found (a {kind}/model.pt on the input drive)")
    ck = torch.load(hits[0], map_location="cpu", weights_only=False)
    m = (BR.Reader if kind == "reader" else BF.Fixer)(**ck["config"])
    m.load_state_dict({k: v.float() for k, v in ck["model"].items()})
    print(f"teacher Big {kind.title()}: {hits[0]} (step {ck.get('step')})", flush=True)
    return m.to(device).half().eval().requires_grad_(False), ck["vocab"]

def kd(student, teacher, mask):
    """How far the student's choices are from the teacher's, averaged over the masked places."""
    t = teacher.float().log_softmax(-1); s = student.float().log_softmax(-1)
    k = (t.exp() * (t - s)).sum(-1)
    return (k * mask).sum() / mask.sum().clamp(min=1)

# ------------------------------------------------------------------ dev scoring
@torch.no_grad()
def fix_sentences(model, vocab, typed_list, device, sure, when):
    """when: "now" uses each word's own window (the fix the app makes at the space); "later" lets the next word's
    window have the last say on the word before it."""
    space = vocab.index(" "); idmap = {c: i for i, c in enumerate(vocab)}
    outs = {s: [] for s in sure}
    model.eval()
    for k0 in range(0, len(typed_list), 64):
        part = ["\n" + t for t in typed_list[k0:k0 + 64]]
        T = max(len(t) for t in part)
        x = torch.full((len(part), T), 1, dtype=torch.long)
        for i, t in enumerate(part): x[i, :len(t)] = torch.tensor([idmap.get(c, 0) for c in t])
        rows = [(x[i].tolist(), len(part[i])) for i in range(len(part))]
        idx, msk, lens = pack_windows(rows, T, space)
        with torch.autocast(device.type, dtype=torch.float16, enabled=device.type == "cuda"):
            h = model.trunk(x.to(device))
            la, li = model.fixes(h, idx.to(device), lens)
        pa, pi = la.float().softmax(-1).cpu(), li.float().softmax(-1).cpu()
        # which window decides each place
        pick = {}
        for w in range(idx.shape[0]):
            for j in range(int(lens[w])):
                if not msk[w, j]: continue
                p = int(idx[w, j])
                if when == "later" or p not in pick: pick[p] = (w, j)
        for s in sure:
            for i, t in enumerate(part):
                out = []
                for j, c in enumerate(t):
                    w, jj = pick.get(i * T + j, (None, None))
                    if w is None: out.append(c); continue
                    a, b = pa[w, jj], pi[w, jj]
                    if 1 - a[KEEP] >= s:
                        best = int(a[1:].argmax()) + 1
                        out.append("" if best == 1 else vocab[best - 2])
                    else:
                        out.append(c)
                    if 1 - b[NONE] >= s: out.append(vocab[int(b[1:].argmax())])
                outs[s].append("".join(out)[1:])
    model.train()
    return outs

@torch.no_grad()
def lm_bits(model, arr, device):
    class LM(nn.Module):
        def __init__(s, m): super().__init__(); s.m = m
        def forward(s, ids): return s.m.out(s.m.trunk(ids))
    r = BR.bits_per_char(LM(model), arr, LM_T, device)
    model.train()
    return r

def epsilon_11(device):
    hits = sorted(BR.IN.rglob("eps11-512x2/model.pt")) or sorted(Path(HERE.parent.parent / "runs").rglob("eps11-512x2/model.pt"))
    if not hits: return None
    ck = torch.load(hits[0], map_location="cpu", weights_only=False)
    m = BR.CharLM(**ck["config"]); m.load_state_dict(ck["model"]); return m.to(device).eval()

def evaluate(model, vocab, lib_devs, fix_devs, device, tag, step, used, sure=(0.5, 0.7, 0.9)):
    res = {}
    bits = {k: lm_bits(model, a, device) for k, a in lib_devs.items()}
    w = {k: BR.MIX.get(k, 0) for k in bits}
    bits["mix"] = sum(bits[k] * w[k] for k in bits) / max(1e-9, sum(w.values()))
    res["bits"] = bits
    for name, rows in fix_devs.items():
        typed, right = [t for t, _ in rows], [r for _, r in rows]
        for when in ("now", "later"):
            got = fix_sentences(model, vocab, typed, device, sure, when)
            for s in sure: res[f"{name}@{s}/{when}"] = BF.score(typed, right, got[s])
    with open(OUT / "eval.csv", "a", newline="") as f:
        cw = csv.writer(f)
        cw.writerow([tag, step, round(used), "bits"] + [f"{k}={v:.4f}" for k, v in bits.items()])
        for k, v in res.items():
            if k != "bits": cw.writerow([tag, step, round(used), k] + [f"{a}={b:.4f}" for a, b in v.items()])
    print(f"[{tag}] step {step} bits/char " + "  ".join(f"{k} {v:.3f}" for k, v in bits.items()), flush=True)
    for k, v in res.items():
        if k != "bits": print(f"[{tag}] step {step} {k:28} " + "  ".join(f"{a} {b:.1%}" for a, b in v.items()), flush=True)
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
    seed = int(time.time() * 1000) % 2**31 // 128 + 7919 * rank
    lib = BR.Library(root, seed=seed)
    vocab = lib.vocab
    hidden, layers, head = (64, 1, 32) if args.tiny else (args.hidden, args.layers, args.head)
    model = CC1(len(vocab), hidden, layers, head).to(device)
    if args.init_trunk and not (resume and (resume / "state.pt").exists()):
        hits = sorted(BR.IN.rglob("epsilon-1.1.gafm")) if args.init_trunk == "auto" else [Path(args.init_trunk)]
        if not hits: raise SystemExit("--init_trunk auto: no epsilon-1.1.gafm in the inputs")
        known = load_keyboard(model, vocab, hits[0])
        if rank == 0: print(f"[{tag}] trunk from {hits[0]} ({known} of {len(vocab)} characters)", flush=True)
    reader = fixer = None
    if not args.no_teachers:
        reader, rv = load_teacher("reader", device)
        fixer, fv = load_teacher("fixer", device) if not args.lm_only else (None, vocab)
        if rv != vocab or fv != vocab: raise SystemExit("a teacher's alphabet differs from the Library's")
    lm_T = min(LM_T, reader.config["ctx"]) if reader is not None else LM_T
    if reader is not None and device.type == "cuda" and not args.no_compile:
        # the Big Reader's guesses are the slowest part of a step: fused GPU code, tried first, plain mode if it fails
        try:
            fast = torch.compile(reader)
            with torch.no_grad(), torch.autocast("cuda", dtype=torch.float16):
                fast(torch.randint(0, len(vocab), (args.lm_batch, lm_T), device=device))
            reader = fast
            if rank == 0: print("Big Reader compiled", flush=True)
        except Exception as e:
            if rank == 0: print(f"Big Reader compile failed, plain mode: {e!r}"[:400], flush=True)
    opt = torch.optim.AdamW([{"params": [p for p in model.parameters() if p.dim() >= 2], "weight_decay": 0.01},
                             {"params": [p for p in model.parameters() if p.dim() < 2], "weight_decay": 0.0}],
                            lr=args.lr, betas=(0.9, 0.99), fused=device.type == "cuda")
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
    if ddp:          # every GPU starts from the same weights
        for p in model.parameters(): torch.distributed.broadcast(p.data, 0)
    real = sorted(BR.IN.rglob("typo_train.jsonl")) or sorted((HERE.parent.parent / "data" / "typo").glob("typo_train.jsonl"))
    lesson_args = dict(shares=tuple(float(v) for v in args.shares.split(",")), real_share=args.real_share,
                       typo_rate=tuple(float(v) for v in args.typo_rate.split(",")),
                       more_slips=args.more_slips)
    if rank == 0: print(f"[{tag}] lessons: {lesson_args}", flush=True)
    data = None if args.lm_only else iter(torch.utils.data.DataLoader(CC1Lessons(root, real[0] if real else None, args.fix_batch, seed, lesson_args), batch_size=None,
                                            num_workers=args.workers, pin_memory=device.type == "cuda",
                                            prefetch_factor=4 if args.workers else None))
    lib_devs = lib.dev_sets(args.dev_chars) if rank == 0 else {}
    fix_devs = BF.load_dev(vocab) if rank == 0 and not args.lm_only else {}
    if rank == 0:
        OUT.mkdir(parents=True, exist_ok=True)
        n_trunk = sum(p.numel() for n, p in model.named_parameters() if n.split(".")[0] in ("embed", "rnn", "out"))
        n_all = sum(p.numel() for p in model.parameters())
        print(f"[{tag}] CC1 {hidden}x{layers} + fixer {head}: {n_all/1e6:.2f}M weights ({n_trunk/1e6:.2f}M trunk), {world} GPU(s); "
              f"teachers {'on' if reader is not None else 'off'}; dev {list(lib_devs)} {[f'{k} {len(v)}' for k, v in fix_devs.items()]}", flush=True)
    log = open(OUT / "log.csv", "a", newline="") if rank == 0 else None
    t0 = time.time(); last_save = t0; seen = 0; avg = {}
    def save():
        if rank != 0: return
        st = {"model": model.state_dict(), "opt": opt.state_dict(), "scaler": scaler.state_dict(), "step": step,
              "used": used + time.time() - t0, "config": model.config, "vocab": vocab}
        torch.save(st, OUT / "state.pt.tmp"); os.replace(OUT / "state.pt.tmp", OUT / "state.pt")
        sd = {k: v.detach().cpu() for k, v in model.state_dict().items()}
        torch.save({"config": model.config, "vocab": vocab, "model": sd, "step": step}, OUT / "model.pt")
        trunk = {k: v for k, v in sd.items() if k.split(".")[0] in ("embed", "rnn", "out")}   # loads in gaf/model.py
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
        for g in opt.param_groups: g["lr"] = lr
        x, y = lib.batch(args.lm_batch, lm_T, device)
        if data is None:          # --lm_only: the keyboard model alone, next letters only
            with torch.autocast(**ac):
                lm = model.out(model.trunk(x))
                if reader is not None:
                    with torch.no_grad(): t_lm = reader(x)
            ce_lm = F.cross_entropy(lm.float().transpose(1, 2), y)
            ce_fx = kd_fx = kd_lm = torch.zeros((), device=device)
            loss = ce_lm
            if reader is not None:
                kd_lm = kd(lm, t_lm, torch.ones_like(y, dtype=torch.float))
                loss = (1 - args.kd_lm) * ce_lm + args.kd_lm * kd_lm
            fpad = torch.ones((0,), dtype=torch.bool, device=device)
        else:
            fx, fa, fb, fpad, idx, msk, lens = next(data)
            fx, fa, fb, fpad, idx, msk = (t.to(device, non_blocking=True) for t in (fx, fa, fb, fpad, idx, msk))
            with torch.autocast(**ac):
                h_lm, h_fx = model.trunk(x), model.trunk(fx)
                lm = model.out(h_lm)
                la, li = model.fixes(h_fx, idx, lens)
                if reader is not None:
                    with torch.no_grad():
                        t_lm = reader(x)
                        t_a, t_i = fixer(fx, fpad)
            ce_lm = F.cross_entropy(lm.float().transpose(1, 2), y)
            flat = lambda t, fill: torch.cat([t.reshape(-1), t.new_full((1,), fill)])[idx]
            ya, yi = flat(fa, -100), flat(fb, -100)
            ya = torch.where(msk, ya, -100); yi = torch.where(msk, yi, -100)
            ce_fx = F.cross_entropy(la.float().transpose(1, 2), ya, ignore_index=-100) + F.cross_entropy(li.float().transpose(1, 2), yi, ignore_index=-100)
            if reader is not None:
                kd_lm = kd(lm, t_lm, torch.ones_like(y, dtype=torch.float))
                V = t_a.shape[-1]; W = t_i.shape[-1]
                ta = torch.cat([t_a.reshape(-1, V), t_a.new_zeros(1, V)])[idx]; ti = torch.cat([t_i.reshape(-1, W), t_i.new_zeros(1, W)])[idx]
                m = (ya != -100).float()
                kd_fx = kd(la, ta, m) + kd(li, ti, m)
                loss = (1 - args.kd_lm) * ce_lm + args.kd_lm * kd_lm + args.fix_weight * ((1 - args.kd_fix) * ce_fx + args.kd_fix * kd_fx)
            else:
                kd_lm = kd_fx = torch.zeros((), device=device)
                loss = ce_lm + args.fix_weight * ce_fx
        opt.zero_grad(set_to_none=True)
        scaler.scale(loss).backward()
        if ddp:      # average the gradients by hand: the trunk runs twice per step, which DDP's hooks do not allow
            for p in model.parameters():
                if p.grad is not None: torch.distributed.all_reduce(p.grad); p.grad /= world
        scaler.unscale_(opt)
        gn = torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
        scaler.step(opt); scaler.update()
        step += 1; seen += (x.numel() + int((~fpad).sum())) * world
        if step % 20 == 0 or step < 20:
            vals = {"lm": ce_lm.item() / math.log(2), "fix": ce_fx.item(), "kd_lm": kd_lm.item(), "kd_fix": kd_fx.item()}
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
    return {"step": step, "rate": rate, "dev": res, "device": device, "lib_devs": lib_devs}

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--hidden", type=int, default=768)
    ap.add_argument("--layers", type=int, default=3)
    ap.add_argument("--head", type=int, default=256)
    ap.add_argument("--minutes", type=float, default=480)
    ap.add_argument("--total_minutes", type=float, default=480)
    ap.add_argument("--lm_batch", type=int, default=128)
    ap.add_argument("--fix_batch", type=int, default=48)
    ap.add_argument("--fix_weight", type=float, default=1.0)
    ap.add_argument("--shares", default="0.20,0.45,0.20,0.15")  # fix lessons: clean, typos, no accents, some accents missing[, spelling slips]
    ap.add_argument("--real_share", type=float, default=0.10)    # real Typo Hunt fixes
    ap.add_argument("--typo_rate", default="0.03,0.15")          # share of words spoiled in a typo lesson
    ap.add_argument("--more_slips", action="store_true")          # spelling slips also on same-sounding word endings
    ap.add_argument("--lr", type=float, default=1e-3)      # Epsilon 1.1 512x2 used 1.2e-3; a bigger GRU wants a little less
    ap.add_argument("--warmup", type=int, default=2000)
    ap.add_argument("--kd_lm", type=float, default=0.7)    # share of the Big Reader in the next-letter lesson (Epsilon 1.1: 0.7)
    ap.add_argument("--kd_fix", type=float, default=0.5)   # share of the Big Fixer in the fix lesson: it sees more than CC1, so half
    ap.add_argument("--workers", type=int, default=1)       # per GPU; the Kaggle machine has 4 CPU cores
    ap.add_argument("--save_every", type=float, default=30)
    ap.add_argument("--eval_every", type=int, default=5000)
    ap.add_argument("--dev_chars", type=int, default=200_000)
    ap.add_argument("--lm_only", action="store_true")       # train the keyboard model alone (CC2), no fix head
    ap.add_argument("--init_trunk", default="")              # a .gafm keyboard model to start from, or "auto" (in the inputs)
    ap.add_argument("--resume_from", default="")              # a folder with state.pt, or "auto": the CC run in the inputs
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
        hits = [p.parent for p in sorted(_IN.rglob("cc1/state.pt"))]
        if not hits: raise SystemExit("--resume_from auto: no cc1/state.pt in the inputs")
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
        old = epsilon_11(b["device"])
        if old is not None:
            e = {k: BR.bits_per_char(old, v, LM_T, b["device"], old_vocab=184) for k, v in b["lib_devs"].items()}
            w = {k: BR.MIX.get(k, 0) for k in e}
            e["mix"] = sum(e[k] * w[k] for k in e) / max(1e-9, sum(w.values()))
            report["epsilon_11_dev_bits"] = {k: round(v, 4) for k, v in e.items()}
        json.dump(report, open(OUT / "dry_run.json", "w"), indent=1); print(json.dumps(report, indent=1), flush=True)

if __name__ == "__main__":
    main()
