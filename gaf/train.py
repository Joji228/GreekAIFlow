"""Trains the character model on data/train.bin, logging progress for the charts.

Usage: python3 -m gaf.train RUN_NAME [--hidden 384] [--layers 2] [--chars 100] (million characters)
Fine-tune: python3 -m gaf.train RUN_NAME --init models/gru384.pt --data ft --chars 30 --lr 5e-4
  (starts from the checkpoint's weights and trains on data/train_ft.bin, scoring on data/dev_ft.bin)

On a GPU (found by itself) it trains in 16-bit floats. --minutes stops cleanly and saves the
state before a time limit (Kaggle runs end after 12 hours); --resume then goes on from there.
--runs DIR and --data_dir DIR put the run and read the data elsewhere (Kaggle's folders).

Writes runs/RUN_NAME/:
  log.csv    step, characters seen, training loss (bits per character), learning rate, speed
  eval.csv   step, dev bits per character, and two task checks on held-out sentences:
             layout:  the real word beats the same keys read on the other layout (καλημέρα vs kalhm;era)
             accent:  the accented word beats it without accents (καλημέρα vs καλημερα)
  model.pt   the checkpoint with the best dev score
"""
import argparse, csv, json, math, random, time
from pathlib import Path
import numpy as np
import torch
import torch.nn.functional as F
from .model import CharLM, Vocab, score
from .keyboard import swap, ENGLISH, GREEK
from .greeklish import strip_accents
from .data import SETS, token_language

ROOT = Path(__file__).resolve().parent.parent
LN2 = math.log(2)

def probes(vocab, limit=1500, seed=0):
    """(context, right, wrong, kind) from the dev sets: a word, the text before it, and a wrong reading."""
    rng = random.Random(seed)
    out = {"layout": [], "accent": []}
    for name in ("el_on_en", "en_on_el", "mixed"):
        path = SETS / f"dev_{name}.jsonl"
        if not path.exists():
            continue
        for line in open(path, encoding="utf-8"):
            words = json.loads(line)["text"].split(" ")
            i = rng.randrange(len(words))
            word = words[i].strip(".,!?;:\"'()…")
            lang = token_language(word)
            if lang not in (GREEK, ENGLISH) or not word.isalpha():
                continue
            context = " ".join(words[:i]) + (" " if i else "")
            wrong = swap(word, GREEK if lang == ENGLISH else ENGLISH)
            if wrong and wrong != word:
                out["layout"].append((context, word, wrong))
            if lang == GREEK and strip_accents(word) != word:
                out["accent"].append((context, word, strip_accents(word)))
    for k in out:
        rng.shuffle(out[k])
        out[k] = out[k][:limit]
    return out

def task_accuracy(model, vocab, items):
    if not items:
        return float("nan")
    right = 0
    for context, good, bad in items:
        a, b = score(model, vocab, context[-200:], [good, bad])
        right += a > b
    return right / len(items)

@torch.no_grad()
def dev_bpc(model, dev, T=256, batches=40, B=32):
    model.eval()
    rng = np.random.default_rng(0)
    total = 0.0
    for _ in range(batches):
        idx = rng.integers(0, len(dev) - T - 1, B)
        device = next(model.parameters()).device
        x = torch.from_numpy(np.stack([dev[i:i + T] for i in idx]).astype(np.int64)).to(device)
        y = torch.from_numpy(np.stack([dev[i + 1:i + T + 1] for i in idx]).astype(np.int64)).to(device)
        logits, _ = model(x)
        total += F.cross_entropy(logits.float().reshape(-1, logits.size(-1)), y.reshape(-1)).item()
    model.train()
    return total / batches / LN2

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("name")
    ap.add_argument("--hidden", type=int, default=384)
    ap.add_argument("--layers", type=int, default=2)
    ap.add_argument("--chars", type=float, default=100, help="million characters to train on")
    ap.add_argument("--batch", type=int, default=64)
    ap.add_argument("--seq", type=int, default=256)
    ap.add_argument("--lr", type=float, default=2e-3)
    ap.add_argument("--eval_every", type=int, default=250)
    ap.add_argument("--warmup", type=int, default=0, help="steps to ramp the learning rate up (0: min(300, steps/20))")
    ap.add_argument("--teacher", default="", help="distillation: also learn this model's next-character guesses (a model.pt)")
    ap.add_argument("--kd", type=float, default=0.7, help="with --teacher: weight of the teacher's guesses (the rest is the real text)")
    ap.add_argument("--kd_temp", type=float, default=1.0, help="with --teacher: softening of the teacher's guesses")
    ap.add_argument("--resume", action="store_true", help="continue runs/NAME from its last saved state")
    ap.add_argument("--init", default="", help="start from this checkpoint's weights (fine-tuning)")
    ap.add_argument("--data", default="", help="train on data/train_DATA.bin and score on data/dev_DATA.bin")
    ap.add_argument("--minutes", type=float, default=0, help="stop and save after this many minutes (0: no limit)")
    ap.add_argument("--runs", default="", help="folder for runs (default: runs/)")
    ap.add_argument("--data_dir", default="", help="folder with the .bin files (default: data/)")
    ap.add_argument("--resume_from", default="", help="with --resume: read the saved run from this folder (a read-only copy)")
    args = ap.parse_args()

    torch.manual_seed(0)
    torch.set_num_threads(4)
    device = torch.device("cuda" if torch.cuda.is_available() else "cpu")
    gpu = device.type == "cuda"
    run = (Path(args.runs) if args.runs else ROOT / "runs") / args.name
    run.mkdir(parents=True, exist_ok=True)
    if args.resume_from:   # copy an earlier run's files in (on Kaggle, the last run's output is read-only)
        import shutil
        for f in Path(args.resume_from).iterdir():
            if f.is_file() and not (run / f.name).exists():
                shutil.copy(f, run / f.name)
    resume = None
    if args.resume:
        saved = json.load(open(run / "config.json"))
        for k in ("hidden", "layers", "chars", "batch", "seq", "lr", "eval_every", "init", "data", "warmup", "teacher", "kd", "kd_temp"):
            setattr(args, k, saved.get(k, {"warmup": 0, "kd": 0.7, "kd_temp": 1.0}.get(k, "")))
        state_path = run / "state.pt" if (run / "state.pt").exists() else run / "model.pt"
        resume = torch.load(state_path, map_location="cpu", weights_only=False)
        print(f"resuming from step {resume['step']} ({state_path.name})", flush=True)
    vocab = Vocab()
    suffix = f"_{args.data}" if args.data else ""
    data_dir = Path(args.data_dir) if args.data_dir else ROOT / "data"
    # On a GPU, random reads from disk are the bottleneck (Kaggle's input drive is slow): load it all into memory.
    train = (np.fromfile if gpu else lambda f, dtype: np.memmap(f, dtype=dtype, mode="r"))(data_dir / f"train{suffix}.bin", dtype=np.uint16)
    dev = np.fromfile(data_dir / f"dev{suffix}.bin", dtype=np.uint16)
    model = CharLM(len(vocab), args.hidden, args.layers)
    if args.init and not resume:
        init = torch.load(ROOT / args.init, map_location="cpu", weights_only=False)
        assert init["vocab"] == vocab.chars, "the checkpoint's vocabulary differs from gaf/vocab.json"
        model.load_state_dict(init["model"])
        print(f"starting from {args.init} (dev {init.get('dev_bpc', float('nan')):.3f} bpc on its own data)", flush=True)
    model.to(device)
    teacher = None
    if args.teacher:   # distillation: the student learns the teacher's whole guess for each next character
        t = torch.load(args.teacher, map_location="cpu", weights_only=False)
        assert t["vocab"] == vocab.chars, "the teacher's vocabulary differs from gaf/vocab.json"
        teacher = CharLM(**t["config"])
        teacher.load_state_dict(t["model"])
        teacher.to(device).eval()
        for p in teacher.parameters():
            p.requires_grad_(False)
        print(f"teacher {args.teacher}: {sum(p.numel() for p in teacher.parameters())/1e6:.2f}M parameters, "
              f"dev {t.get('dev_bpc', float('nan')):.3f} bpc; kd {args.kd}, temperature {args.kd_temp}", flush=True)
    scaler = torch.amp.GradScaler("cuda", enabled=gpu)
    params = sum(p.numel() for p in model.parameters())
    steps = int(args.chars * 1e6 / (args.batch * args.seq))
    opt = torch.optim.AdamW(model.parameters(), lr=args.lr, weight_decay=0.01)
    warmup = args.warmup or min(300, steps // 20)
    start_step, rewarm = 0, None
    if resume:
        model.load_state_dict(resume["model"])
        start_step = resume["step"]
        if "optimizer" in resume:
            opt.load_state_dict(resume["optimizer"])
        if "scaler" in resume:
            scaler.load_state_dict(resume["scaler"])
        else:
            rewarm = start_step   # only the weights were saved: Adam starts afresh, so ramp the rate up again
    def rate(s):
        r = min(1, (s + 1) / warmup) * (0.1 + 0.9 * 0.5 * (1 + math.cos(math.pi * min(1, s / steps))))
        if rewarm is not None:
            r *= min(1, (s - rewarm + 1) / 100)
        return r
    sched = torch.optim.lr_scheduler.LambdaLR(opt, rate, last_epoch=-1)
    for _ in range(start_step):
        sched.step()
    task = probes(vocab)
    if not resume:
        json.dump({**vars(args), "params": params, "steps": steps, "vocab": len(vocab),
                   "probes": {k: len(v) for k, v in task.items()}}, open(run / "config.json", "w"), indent=1)
    print(f"{params/1e6:.2f}M parameters on {torch.cuda.get_device_name(0) if gpu else 'CPU'}, {steps} steps, probes {[(k, len(v)) for k, v in task.items()]}", flush=True)

    if resume:   # drop log rows written after the saved state
        for name in ("log.csv", "eval.csv"):
            lines = open(run / name).read().splitlines()
            keep = [lines[0]] + [l for l in lines[1:] if l and int(l.split(",")[0]) <= start_step]
            open(run / name, "w").write("\n".join(keep) + "\n")
    mode = "a" if resume else "w"
    log = csv.writer(open(run / "log.csv", mode, newline="", buffering=1))
    ev = csv.writer(open(run / "eval.csv", mode, newline="", buffering=1))
    if not resume:
        log.writerow(["step", "chars", "train_bpc", "lr", "chars_per_s"])
        ev.writerow(["step", "chars", "dev_bpc", "layout_acc", "accent_acc", "minutes"])
    rng = np.random.default_rng(1 + start_step)   # new windows after a resume
    best = resume.get("best", resume.get("dev_bpc", float("inf"))) if resume else float("inf")
    if resume and best == float("inf"):
        best = dev_bpc(model, dev)
    elapsed_before = 0.0
    if resume:
        with open(run / "eval.csv") as f:
            rows = list(csv.DictReader(f))
        elapsed_before = float(rows[-1]["minutes"]) if rows else 0.0
    start = time.time()
    t0, running = time.time(), 0.0
    for step in range(start_step + 1, steps + 1):
        idx = rng.integers(0, len(train) - args.seq - 1, args.batch)
        x = torch.from_numpy(np.stack([train[i:i + args.seq] for i in idx]).astype(np.int64)).to(device, non_blocking=True)
        y = torch.from_numpy(np.stack([train[i + 1:i + args.seq + 1] for i in idx]).astype(np.int64)).to(device, non_blocking=True)
        with torch.autocast(device.type, dtype=torch.float16, enabled=gpu):
            logits, _ = model(x)
            if teacher is not None:
                with torch.no_grad():
                    t_logits, _ = teacher(x)
        flat = logits.float().reshape(-1, logits.size(-1))
        text_loss = F.cross_entropy(flat, y.reshape(-1))
        if teacher is None:
            loss = text_loss
        else:
            T = args.kd_temp
            soft = F.softmax(t_logits.float().reshape(-1, flat.size(-1)) / T, -1)
            kd_loss = -(soft * F.log_softmax(flat / T, -1)).sum(-1).mean() * T * T
            loss = (1 - args.kd) * text_loss + args.kd * kd_loss
        opt.zero_grad(set_to_none=True)
        scaler.scale(loss).backward()
        scaler.unscale_(opt)
        torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
        scaler.step(opt)
        scaler.update()
        sched.step()
        running += text_loss.item()   # logged train bpc is always on the real text
        if step % 25 == 0:
            dt = time.time() - t0
            log.writerow([step, step * args.batch * args.seq, f"{running / 25 / LN2:.4f}", f"{sched.get_last_lr()[0]:.2e}",
                          f"{25 * args.batch * args.seq / dt:.0f}"])
            running, t0 = 0.0, time.time()
        out_of_time = args.minutes and (time.time() - start) / 60 >= args.minutes
        if step % args.eval_every == 0 or step == steps or out_of_time:
            model.eval()
            bpc = dev_bpc(model, dev)
            lay = task_accuracy(model, vocab, task["layout"])
            acc = task_accuracy(model, vocab, task["accent"])
            model.train()
            minutes = elapsed_before + (time.time() - start) / 60
            ev.writerow([step, step * args.batch * args.seq, f"{bpc:.4f}", f"{lay:.4f}", f"{acc:.4f}", f"{minutes:.1f}"])
            print(f"step {step}/{steps}  dev {bpc:.3f} bpc  layout {lay:.2%}  accent {acc:.2%}  {minutes:.0f} min", flush=True)
            if bpc < best:
                best = bpc
                torch.save({"model": model.state_dict(), "config": model.config, "vocab": vocab.chars, "step": step, "dev_bpc": bpc},
                           run / "model.pt")
            # Everything needed to continue after an interruption.
            torch.save({"model": model.state_dict(), "optimizer": opt.state_dict(), "scaler": scaler.state_dict(), "step": step,
                        "best": best, "config": model.config, "vocab": vocab.chars}, run / "state.pt.tmp")
            (run / "state.pt.tmp").replace(run / "state.pt")
            t0 = time.time()
            if out_of_time:
                print(f"stopped at step {step} for the time limit; continue with --resume", flush=True)
                return
    print(f"done, best dev {best:.3f} bpc", flush=True)

if __name__ == "__main__":
    main()
