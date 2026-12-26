# CC2 Spellcheck: the second model of the CC2 family, for Greek AI Flow (https://github.com/Joji228/GreekAIFlow).
#
# The keyboard model (cc1.py --lm_only) tells Greek from English; this one fixes Greek accents, spelling and typos.
# It has the shape of Epsilon 1.1 Spellcheck (a 2 x 384 GRU read both ways, so it costs about the same per word) and
# starts from its weights, so the accent skills are there from the first step. Its answers are Big Fixer's labels
# (gaf/lessons.py: keep / delete / replace by X, and add X after it), so unlike Epsilon 1.1 it can also fix typos.
# It learns from the same lessons, and from Big Fixer's view of them.
#
# It is taught on windows as the app shows them: up to some 24 characters before a word, the word, and nothing, one or
# two words after it.
#
#   python cc2_spell.py [--init auto] [--minutes M] [--dry_run] [--resume_from DIR] [--tiny] [--no_teacher]
import argparse, csv, json, math, os, random, sys, time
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
from gaf.lessons import load_real, KEEP, NONE

OUT = Path(os.environ.get("CC2S_OUT", "/kaggle/working/speller"))
APP_LEFT = 24                       # characters before the word that the app gives the model (SpellContextChars)
# Today's app on the same dev sets (the bar to clear): words fixed, correct words changed.
BAR = "today: typos fixed 15.2%, spelling slips 83.2%, no accents 94.5%, one accent 92.6%, correct sentences untouched 99.3%"

class Speller(nn.Module):
    def __init__(self, vocab, hidden=384, layers=2, emb=64):
        super().__init__()
        self.config = dict(vocab=vocab, hidden=hidden, layers=layers, emb=emb)
        self.embed = nn.Embedding(vocab, emb)
        self.rnn = nn.GRU(emb, hidden, layers, batch_first=True, bidirectional=True)
        self.act = nn.Linear(2 * hidden, 2 + vocab)
        self.ins = nn.Linear(2 * hidden, 1 + vocab)
    def forward(self, ids, lens):
        p = pack_padded_sequence(self.embed(ids), lens.cpu(), batch_first=True, enforce_sorted=False)
        y, _ = self.rnn(p)
        y, _ = pad_packed_sequence(y, batch_first=True, total_length=ids.shape[1])
        return self.act(y), self.ins(y)

def load_spellcheck(model, vocab, path):
    """Copies Epsilon 1.1 Spellcheck (.gafm) into the embedding and the GRU. Characters are matched by name."""
    b = Path(path).read_bytes()
    n = int.from_bytes(b[8:12], "little"); head = json.loads(b[12:12 + n]); at = 12 + n
    old = {c: i for i, c in enumerate(head["vocab"])}
    both = [(i, old[c]) for i, c in enumerate(vocab) if c in old]
    new, was = [i for i, _ in both], [j for _, j in both]
    sd, copied = model.state_dict(), 0
    for t in head["tensors"]:
        size = int(np.prod(t["shape"]))
        w = torch.from_numpy(np.frombuffer(b, "<f4", size, at).reshape(t["shape"]).copy()); at += 4 * size
        if t["name"] == "emb.weight": sd["embed.weight"][new] = w[was].to(sd["embed.weight"].device); copied += 1
        elif t["name"].startswith("rnn."):
            if sd[t["name"]].shape != w.shape: raise SystemExit(f"--init: {t['name']} is {tuple(w.shape)}, the model's is {tuple(sd[t['name']].shape)}")
            sd[t["name"]].copy_(w); copied += 1
    if copied < 2: raise SystemExit("--init: not a spellcheck model")
    model.load_state_dict(sd)
    return len(both)

# ------------------------------------------------------------------ windows
def cut_windows(x, space, newline, rng, per_line):
    """Windows of one lesson line (ids, x[0] the newline) as the app would give them. Returns (ids, places) pairs:
    places[i] is where in x the labels of ids[i] come from, or -1 (not taught)."""
    n = len(x)
    starts = [1] + [j + 1 for j in range(1, n) if x[j] == space]
    out = []
    for ws in rng.sample(starts, min(per_line, len(starts))):
        if ws >= n: continue
        end = next((j for j in range(ws, n) if x[j] == space), n)
        left = APP_LEFT if rng.random() < 0.7 else rng.randrange(0, 2 * APP_LEFT + 1)
        a = max(1, ws - left)
        r = rng.random()
        for _ in range(0 if r < 0.45 else 1 if r < 0.85 else 2):   # words the writer has typed after this one
            if end >= n: break
            end = next((j for j in range(end + 1, n) if x[j] == space), n)
        ids = [newline] + x[a:end] + [space]
        places = [a - 1 if x[a - 1] in (space, newline) else -1] + list(range(a, end)) + [-1]
        if x[a - 1] not in (space, newline):      # the cut went through a word: its rest teaches nothing
            k = 1
            while k < len(places) - 1 and x[places[k]] != space: places[k] = -1; k += 1
        out.append((ids, places))
    return out

class Windows(BF.LessonStream):
    """Big Fixer's lessons (whole lines, for the teacher) and windows cut from them (for the student)."""
    def __init__(self, *a, per_line=6, **k):
        super().__init__(*a, **k); self.per_line = per_line
    def __iter__(self):
        vocab = json.load(open(self.root / "meta.json", encoding="utf-8"))["vocab"]
        space, newline = vocab.index(" "), vocab.index("\n")
        info = torch.utils.data.get_worker_info()
        rng = random.Random(self.seed * 31 + (info.id if info else 0))
        for x, a, b, pad in super().__iter__():
            L, T = x.shape
            wins = []
            for i, n in enumerate((~pad).sum(1).tolist()):
                wins += [(ids, [-1 if p < 0 else i * T + p for p in places])
                         for ids, places in cut_windows(x[i, :n].tolist(), space, newline, rng, self.per_line)]
            W = max(len(w) for w, _ in wins)
            ids = torch.zeros((len(wins), W), dtype=torch.long)
            idx = torch.full((len(wins), W), L * T, dtype=torch.long)
            lens = torch.empty(len(wins), dtype=torch.long)
            for k, (w, p) in enumerate(wins):
                ids[k, :len(w)] = torch.tensor(w); lens[k] = len(w)
                idx[k, :len(p)] = torch.tensor([L * T if q < 0 else q for q in p])
            yield x, a, b, pad, ids, idx, lens

# ------------------------------------------------------------------ dev scoring, one word at a time as the app does
@torch.no_grad()
def fix_sentences(model, vocab, typed_list, device, sure, later):
    """Word k of every sentence at once: the window is the text before it (already fixed), the word, the next typed
    word if `later`, and a space. A change is made only where the model is at least `sure` that one is needed."""
    idx = {c: i for i, c in enumerate(vocab)}
    words = [t.split(" ") for t in typed_list]
    done = [[] for _ in typed_list]
    model.eval()
    for k in range(max(len(w) for w in words)):
        rows = [s for s, w in enumerate(words) if k < len(w)]
        for at in range(0, len(rows), 512):
            part, wins = rows[at:at + 512], []
            for s in part:
                left = (" ".join(done[s]) + " " if done[s] else "")[-APP_LEFT:]
                right = " " + words[s][k + 1] if later and k + 1 < len(words[s]) else ""
                wins.append(("\n" + left + words[s][k] + right + " ", 1 + len(left)))
            T = max(len(w) for w, _ in wins)
            x = torch.zeros((len(wins), T), dtype=torch.long)
            lens = torch.tensor([len(w) for w, _ in wins])
            for i, (w, _) in enumerate(wins): x[i, :len(w)] = torch.tensor([idx.get(c, 0) for c in w])
            with torch.autocast(device.type, dtype=torch.float16, enabled=device.type == "cuda"):
                la, li = model(x.to(device), lens)
            pa, pi = la.float().softmax(-1), li.float().softmax(-1)
            # per place: change it? to what? add something after it? what? (plain lists: indexing tensors is slow)
            change, to = (1 - pa[..., KEEP] >= sure).tolist(), (pa[..., 1:].argmax(-1) + 1).tolist()
            add, what = (1 - pi[..., NONE] >= sure).tolist(), pi[..., 1:].argmax(-1).tolist()
            for i, s in enumerate(part):
                w, start = wins[i]
                out = []
                def added(j):
                    if add[i][j]: out.append(vocab[what[i][j]])
                added(start - 1)                         # a missing first letter is marked on the character before
                for j in range(start, start + len(words[s][k])):
                    if change[i][j]:
                        if to[i][j] != 1: out.append(vocab[to[i][j] - 2])
                    else:
                        out.append(w[j])
                    added(j)
                done[s].append("".join(out).replace(" ", "").replace("\n", ""))
    model.train()
    return [" ".join(d) for d in done]

def evaluate(model, vocab, dev, device, tag, step, used, quick=False):
    """quick: during training, 300 sentences a set at one setting; at the end all of them, at three."""
    res = {}
    sure, laters = ((0.7,), (True,)) if quick else ((0.5, 0.7, 0.9), (False, True))
    for name, rows in dev.items():
        if quick: rows = rows[:300]
        typed, right = [t for t, _ in rows], [r for _, r in rows]
        for later in laters:
            for s in sure:
                res[f"{name}@{s}/{'later' if later else 'now'}"] = BF.score(typed, right, fix_sentences(model, vocab, typed, device, s, later))
    with open(OUT / "eval.csv", "a", newline="") as f:
        for k, v in res.items():
            csv.writer(f).writerow([tag, step, round(used), k] + [f"{a}={b:.4f}" for a, b in v.items()])
    for k, v in res.items():
        print(f"[{tag}] step {step} {k:28} " + "  ".join(f"{a} {b:.1%}" for a, b in v.items()), flush=True)
    print(f"[{tag}] {BAR}", flush=True)
    return res

# ------------------------------------------------------------------ teacher
def load_teacher(device):
    env = os.environ.get("CC1_FIXER")
    hits = [Path(env)] if env else sorted(BR.IN.rglob("fixer/model.pt"))
    if not hits: raise SystemExit("Big Fixer not found (a fixer/model.pt on the input drive)")
    ck = torch.load(hits[0], map_location="cpu", weights_only=False)
    m = BF.Fixer(**ck["config"]); m.load_state_dict({k: v.float() for k, v in ck["model"].items()})
    print(f"teacher Big Fixer: {hits[0]} (step {ck.get('step')})", flush=True)
    m = m.to(device).eval().requires_grad_(False)
    return (m.half() if device.type == "cuda" else m), ck["vocab"]

def kd(student, teacher, mask):
    t = teacher.float().log_softmax(-1); s = student.float().log_softmax(-1)
    return ((t.exp() * (t - s)).sum(-1) * mask).sum() / mask.sum().clamp(min=1)

# ------------------------------------------------------------------ training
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
    vocab = json.load(open(root / "meta.json", encoding="utf-8"))["vocab"]
    real = sorted(BR.IN.rglob("typo_train.jsonl")) or sorted((HERE.parent.parent / "data" / "typo").glob("typo_train.jsonl"))
    size = dict(hidden=32, layers=1, emb=16) if args.tiny else {}
    model = Speller(len(vocab), **size).to(device)
    if args.init and not (resume and (resume / "state.pt").exists()):
        hits = sorted(BR.IN.rglob("epsilon-1.1-spellcheck.gafm")) if args.init == "auto" else [Path(args.init)]
        if not hits: raise SystemExit("--init auto: no epsilon-1.1-spellcheck.gafm in the inputs")
        known = load_spellcheck(model, vocab, hits[0])
        if rank == 0: print(f"[{tag}] started from {hits[0]} ({known} of {len(vocab)} characters)", flush=True)
    teacher = None
    if not args.no_teacher:
        teacher, tv = load_teacher(device)
        if tv != vocab: raise SystemExit("the teacher's alphabet differs from the Library's")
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
    clock0, step0 = (used, step) if args.fresh_clock and tag == "run" and resume else (0.0, 0)
    if step0 and rank == 0: print(f"[{tag}] fresh clock from step {step0}", flush=True)
    net = torch.nn.parallel.DistributedDataParallel(model, device_ids=[device.index]) if ddp else model
    seed = int(time.time() * 1000) % 2**31 // 128 + 7919 * rank
    lesson_args = dict(shares=tuple(float(v) for v in args.shares.split(",")), real_share=args.real_share,
                       typo_rate=tuple(float(v) for v in args.typo_rate.split(",")), more_slips=args.more_slips)
    if rank == 0: print(f"[{tag}] lessons: {lesson_args}, fix weight {args.fix_weight}", flush=True)
    data = iter(torch.utils.data.DataLoader(
        Windows(root, real[0] if real else None, args.lines, seed, lesson_args, per_line=args.per_line), batch_size=None,
        num_workers=args.workers, pin_memory=device.type == "cuda", prefetch_factor=4 if args.workers else None))
    dev = BF.load_dev(vocab) if rank == 0 else {}
    if args.tiny: dev = {k: v[:40] for k, v in dev.items()}
    if rank == 0:
        OUT.mkdir(parents=True, exist_ok=True)
        print(f"[{tag}] CC2 Spellcheck {model.config}: {sum(p.numel() for p in model.parameters())/1e6:.2f}M weights, {world} GPU(s); "
              f"teacher {'on' if teacher is not None else 'off'}; dev {[f'{k} {len(v)}' for k, v in dev.items()]}", flush=True)
    log = open(OUT / "log.csv", "a", newline="") if rank == 0 else None
    t0 = time.time(); last_save = last_eval = t0; seen = 0; avg = None; res = {}
    def save():
        if rank != 0: return
        st = {"model": model.state_dict(), "opt": opt.state_dict(), "scaler": scaler.state_dict(), "step": step,
              "used": used + time.time() - t0, "config": model.config, "vocab": vocab}
        torch.save(st, OUT / "state.pt.tmp"); os.replace(OUT / "state.pt.tmp", OUT / "state.pt")
        torch.save({"config": model.config, "vocab": vocab, "model": {k: v.detach().cpu() for k, v in model.state_dict().items()},
                    "step": step}, OUT / "model.pt")
    model.train()
    while True:
        elapsed = used + time.time() - t0
        stop = torch.tensor([float(time.time() - t0 > minutes * 60)], device=device)
        if ddp: torch.distributed.all_reduce(stop)
        if stop.item() > 0: break
        lr = BR.lr_at((elapsed - clock0) / total, step - step0, args.lr, args.warmup)
        for g in opt.param_groups: g["lr"] = lr
        x, a, b, pad, ids, idx, lens = next(data)
        x, a, b, pad, ids, idx = (t.to(device, non_blocking=True) for t in (x, a, b, pad, ids, idx))
        flat = lambda t: torch.cat([t.reshape(-1), t.new_full((1,), -100)])[idx]
        ya, yi = flat(a), flat(b)
        with torch.autocast(device.type, dtype=torch.float16, enabled=device.type == "cuda"):
            la, li = net(ids, lens)
            if teacher is not None:
                with torch.no_grad():
                    ta, ti = teacher(x, pad)
        real_a, real_i = (ya != -100).float(), (yi != -100).float()
        wa = real_a * (1 + (args.fix_weight - 1) * ((ya != KEEP) & (ya != -100)).float())
        wb = real_i * (1 + (args.fix_weight - 1) * ((yi != NONE) & (yi != -100)).float())
        ce_a = F.cross_entropy(la.float().transpose(1, 2), ya, ignore_index=-100, reduction="none")
        ce_i = F.cross_entropy(li.float().transpose(1, 2), yi, ignore_index=-100, reduction="none")
        ce = (ce_a * wa).sum() / wa.sum().clamp(min=1) + (ce_i * wb).sum() / wb.sum().clamp(min=1)
        if teacher is not None:
            at = lambda t: torch.cat([t.reshape(-1, t.shape[-1]), t.new_zeros(1, t.shape[-1])])[idx]
            distil = kd(la, at(ta), real_a) + kd(li, at(ti), real_i)
            loss = (1 - args.kd) * ce + args.kd * distil
        else:
            distil = torch.zeros((), device=device)
            loss = ce
        opt.zero_grad(set_to_none=True)
        scaler.scale(loss).backward(); scaler.unscale_(opt)
        gn = torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
        scaler.step(opt); scaler.update()
        step += 1; seen += int(lens.sum()) * world
        if step % 20 == 0 or step < 20:
            vals = (ce.item(), distil.item())
            if not all(map(math.isfinite, vals)): raise SystemExit(f"loss is not finite at step {step}: {vals}")
            avg = vals if avg is None else tuple(0.9 * p + 0.1 * v for p, v in zip(avg, vals))
            if rank == 0 and step % 100 == 0:
                rate = seen / (time.time() - t0)
                csv.writer(log).writerow([tag, step, round(elapsed), f"{lr:.2e}", f"{avg[0]:.4f}", f"{avg[1]:.4f}", f"{gn:.3f}", round(rate)]); log.flush()
                if step % 1000 == 0:
                    print(f"[{tag}] step {step} {elapsed/60:.0f} min  labels {avg[0]:.4f}  teacher {avg[1]:.4f}  lr {lr:.1e}  {rate/1e3:.0f}k chars/s", flush=True)
        if rank == 0 and time.time() - last_save > args.save_every * 60:
            save(); last_save = time.time()
        if rank == 0 and args.eval_minutes and time.time() - last_eval > args.eval_minutes * 60:
            evaluate(model, vocab, dev, device, tag, step, elapsed, quick=True); last_eval = time.time()
    rate = seen / (time.time() - t0); used += time.time() - t0; t0 = time.time()
    save()
    if rank == 0: res = evaluate(model, vocab, dev, device, tag, step, used)
    if ddp: torch.distributed.barrier()
    return {"step": step, "rate": rate, "loss": avg, "dev": res}

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--minutes", type=float, default=470)
    ap.add_argument("--total_minutes", type=float, default=470)
    ap.add_argument("--lines", type=int, default=64)       # lesson lines per step and GPU (the teacher reads them whole)
    ap.add_argument("--per_line", type=int, default=6)     # windows cut from each line for the student
    ap.add_argument("--lr", type=float, default=1.5e-3)
    ap.add_argument("--warmup", type=int, default=1000)
    ap.add_argument("--workers", type=int, default=2)
    ap.add_argument("--kd", type=float, default=0.5)       # Big Fixer's share of the lesson: it sees the whole sentence
    ap.add_argument("--shares", default="0.20,0.30,0.20,0.10,0.20")  # clean, typos, no accents, some accents missing, slips
    ap.add_argument("--fix_weight", type=float, default=2.0)
    ap.add_argument("--real_share", type=float, default=0.20)
    ap.add_argument("--typo_rate", default="0.05,0.20")
    ap.add_argument("--more_slips", action="store_true")
    ap.add_argument("--save_every", type=float, default=30)
    ap.add_argument("--eval_minutes", type=float, default=45)
    ap.add_argument("--init", default="")                  # Epsilon 1.1 Spellcheck's .gafm, or "auto" (in the inputs)
    ap.add_argument("--resume_from", default="")           # a folder with state.pt, or "auto" (speller/state.pt in the inputs)
    ap.add_argument("--fresh_clock", action="store_true")
    ap.add_argument("--dry_run", action="store_true")
    ap.add_argument("--tiny", action="store_true")
    ap.add_argument("--no_teacher", action="store_true")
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
        hits = [p.parent for p in sorted(BR.IN.rglob("speller/state.pt"))]
        if not hits: raise SystemExit("--resume_from auto: no speller/state.pt in the inputs")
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
    b = train(args, max(0.3, args.minutes / 3), OUT, "dry-b")
    if rank0:
        report = {"steps_first": a["step"], "steps_after_resume": b["step"], "resume_ok": b["step"] > a["step"],
                  "chars_per_second": round(a["rate"])}
        json.dump(report, open(OUT / "dry_run.json", "w"), indent=1); print(json.dumps(report, indent=1), flush=True)

if __name__ == "__main__":
    main()
