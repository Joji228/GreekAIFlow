"""Trains Epsilon 1 Spellcheck (gaf/spellnet.py) on Greek lines picked from train_big.bin, spoiled on the fly.

    python tools/kaggle/spell_train.py NAME HIDDEN LAYERS LR MINUTES TRAIN_BIN DEV_BIN VOCAB_JSON OUT_DIR

On Kaggle this file is appended to gaf/spellnet.py (see epsilon_spell.py), so the import below is skipped.
The learning rate follows the clock: it warms up, then falls on a cosine to 10% when MINUTES are up, so the run
uses exactly the time it is given. A checkpoint is written every CHECK_MINUTES.
"""
import json, math, os, random, sys, time
import numpy as np
import torch
import torch.nn.functional as F
try:
    from gaf.spellnet import *   # run locally from the repository
except ImportError:
    if "SpellNet" not in globals():   # on Kaggle spellnet's code is above this point; locally, run from the repo root
        raise

BATCH, MAXLEN, WARMUP, CHECK_MINUTES, CUT_SHARE = 256, 192, 1000, 15, 0.4

def pick_lines(path, chars, rng, maxlen=MAXLEN):
    """Endless well-written Greek lines from random places in a .bin (uint16 ids, lines end in \\n)."""
    data = np.memmap(path, dtype=np.uint16, mode="r")
    table = np.array(chars, dtype=object)
    nl = chars.index("\n")
    n = len(data)
    while True:
        off = rng.randrange(0, n - 1200)
        win = np.asarray(data[off:off + 1200])
        ends = np.flatnonzero(win == nl)
        if len(ends) < 2:
            continue
        ids = win[ends[0] + 1:ends[1]]
        if len(ids) < 20 or (ids == 0).any():
            continue
        line = "".join(table[ids])
        if not well_written(line):
            continue
        words = WORD.findall(line)
        if sum(w.isupper() for w in words) > len(words) / 2:
            continue
        if len(line) > maxlen:   # a random stretch of it, from a word start to a word end
            starts = [0] + [m.start() for m in WORD.finditer(line) if m.start() < len(line) - maxlen // 2]
            s = rng.choice(starts)
            cut = line[s:s + maxlen]
            cut = cut[:cut.rfind(" ")] if " " in cut else cut
            line = cut
        yield line

def sample(line, rng, vocab):
    typed, labs = spoil_line(line, rng)
    if rng.random() < CUT_SHARE:   # sometimes the sentence is cut after a word, as in the app, which sees ahead one word
        ends = [m.end() for m in WORD.finditer(typed)]
        if len(ends) > 1:
            e = rng.choice(ends[:-1])
            typed, labs = typed[:e], labs[:e]
    return vocab.encode(typed), labs

class Lines(torch.utils.data.IterableDataset):
    def __init__(self, path, chars, seed):
        self.path, self.chars, self.seed = path, chars, seed

    def __iter__(self):
        info = torch.utils.data.get_worker_info()
        rng = random.Random(self.seed * 1000 + (info.id if info else 0))
        vocab = Vocab(self.chars)
        for line in pick_lines(self.path, self.chars, rng):
            yield sample(line, rng, vocab)

def collate(items, pad):
    n = max(len(i) for i, _ in items)
    ids = torch.full((len(items), n), pad, dtype=torch.long)
    labs = torch.full((len(items), n), -100, dtype=torch.long)
    for k, (i, l) in enumerate(items):
        ids[k, :len(i)] = torch.tensor(i)
        labs[k, :len(l)] = torch.tensor(l)
    return ids, labs, torch.tensor([len(i) for i, _ in items])

@torch.no_grad()
def evaluate(model, dev, device):
    """Over spoiled dev lines: share of wrong characters fixed, share of right ones changed, lines fully right."""
    model.eval()
    fixed = wrong = spoiled = right = lines_ok = 0
    for b in range(0, len(dev), 256):
        part = dev[b:b + 256]
        ids, labs, lens = collate(part, model.pad)
        with torch.autocast(device.type, dtype=torch.float16, enabled=device.type == "cuda"):
            pred = model(ids.to(device), lens.to(device)).argmax(-1).cpu()
        for k, (i, l) in enumerate(part):
            p, t = pred[k, :len(i)], torch.tensor(l)
            need = t != KEEP
            fixed += int((p[need] == t[need]).sum()); wrong += int(need.sum())
            spoiled += int((p[~need] != KEEP).sum()); right += int((~need).sum())
            lines_ok += bool((p == t).all())
    model.train()
    return dict(fixed=100 * fixed / max(wrong, 1), changed_right=100 * spoiled / max(right, 1), lines=100 * lines_ok / len(dev))

def save(model, chars, path, **info):
    tmp = path + ".tmp"
    torch.save({"config": model.config, "model": {k: v.float().cpu() for k, v in model.state_dict().items()},
                "chars": chars, "labels": LABELS, **info}, tmp)
    os.replace(tmp, path)

def train(name, hidden, layers, lr, minutes, train_bin, dev_bin, vocab_json, out_dir, workers=2, batch=BATCH, seed=0):
    torch.manual_seed(seed)
    device = torch.device("cuda" if torch.cuda.is_available() else "cpu")
    chars = json.load(open(vocab_json))
    out = os.path.join(out_dir, name)
    os.makedirs(out, exist_ok=True)
    log = open(os.path.join(out, "log.txt"), "a")
    def say(*a):
        s = " ".join(str(x) for x in a)
        print(f"[{name}] {s}", flush=True)
        log.write(s + "\n"); log.flush()

    rng = random.Random(123)   # the same dev lines and spoils every time
    vocab = Vocab(chars)
    dev = [sample(l, rng, vocab) for l, _ in zip(pick_lines(dev_bin, chars, rng), range(3000))]
    model = SpellNet(len(chars), hidden, layers).to(device)
    init = os.environ.get("SPELL_INIT")   # go on from a trained model (its weights only; a new clock and optimiser)
    if init:
        start = torch.load(init, map_location="cpu")
        assert start["chars"] == chars, "the starting model has another alphabet"
        model.load_state_dict(start["model"])
        m = evaluate(model, dev, device)
        say(f"start from {init}: fixed {m['fixed']:.2f}% · changed right {m['changed_right']:.3f}% · lines right {m['lines']:.1f}%")
    warmup = int(os.environ.get("SPELL_WARMUP", str(WARMUP)))
    say(f"{sum(p.numel() for p in model.parameters()):,} parameters on {device}; {len(LABELS)} labels; {minutes} minutes")
    opt = torch.optim.AdamW(model.parameters(), lr=lr, betas=(0.9, 0.98), weight_decay=0.01)
    scaler = torch.amp.GradScaler(enabled=device.type == "cuda")
    loader = torch.utils.data.DataLoader(Lines(train_bin, chars, seed), batch_size=batch, num_workers=workers,
                                         collate_fn=lambda b: collate(b, model.pad), persistent_workers=workers > 0,
                                         prefetch_factor=8 if workers else None)
    t0 = last_check = time.time()
    step, seen, run_loss = 0, 0, 0.0
    for ids, labs, lens in loader:
        progress = (time.time() - t0) / (minutes * 60)
        if progress >= 1:
            break
        rate = lr * min(1.0, (step + 1) / warmup) * (0.1 + 0.9 * 0.5 * (1 + math.cos(math.pi * progress)))
        for g in opt.param_groups:
            g["lr"] = rate
        ids, labs = ids.to(device, non_blocking=True), labs.to(device, non_blocking=True)
        with torch.autocast(device.type, dtype=torch.float16, enabled=device.type == "cuda"):
            logits = model(ids, lens)
        loss = F.cross_entropy(logits.float().reshape(-1, logits.shape[-1]), labs.reshape(-1), ignore_index=-100)
        opt.zero_grad(set_to_none=True)
        scaler.scale(loss).backward()
        scaler.unscale_(opt)
        torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
        scaler.step(opt)
        scaler.update()
        step += 1
        seen += int(lens.sum())
        run_loss = 0.98 * run_loss + 0.02 * loss.item() if step > 1 else loss.item()
        if step % 500 == 0:
            el = time.time() - t0
            say(f"step {step} · {el/60:.1f} min · loss {run_loss:.4f} · lr {rate:.2e} · {seen/1e6:.0f}M chars · {seen/el/1e3:.0f}k chars/s")
        if time.time() - last_check > CHECK_MINUTES * 60:
            last_check = time.time()
            m = evaluate(model, dev, device)
            say(f"dev at step {step}: fixed {m['fixed']:.2f}% · changed right {m['changed_right']:.3f}% · lines right {m['lines']:.1f}%")
            save(model, chars, os.path.join(out, "model.pt"), step=step, chars_seen=seen, minutes=(time.time() - t0) / 60, dev=m)
    m = evaluate(model, dev, device)
    say(f"final at step {step}: fixed {m['fixed']:.2f}% · changed right {m['changed_right']:.3f}% · lines right {m['lines']:.1f}%")
    save(model, chars, os.path.join(out, "model.pt"), step=step, chars_seen=seen, minutes=(time.time() - t0) / 60, dev=m)
    say("done")

if __name__ == "__main__" and len(sys.argv) >= 10:
    a = sys.argv[1:]
    train(a[0], int(a[1]), int(a[2]), float(a[3]), float(a[4]), a[5], a[6], a[7], a[8],
          workers=int(os.environ.get("SPELL_WORKERS", "2")), batch=int(os.environ.get("SPELL_BATCH", str(BATCH))))
