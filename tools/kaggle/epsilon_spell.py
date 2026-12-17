# Epsilon 1 Spellcheck: a small model that fixes Greek accents and sound-alike spellings, for the Greek AI Flow app.
#
# Epsilon is the line of small models behind Greek AI Flow (https://github.com/Joji228/GreekAIFlow), an
# open-source Windows app that fixes Greek and English typed on the wrong keyboard, and Greek accents and spelling,
# as you type, on the CPU of an ordinary laptop. This model reads a sentence in both directions and says, for every
# character, what it should be: kept, given or stripped of an accent, or swapped for a letter that sounds the
# same. It learns from clean Greek lines that it spoils the way people type (no accents at all, some, an accent
# on the wrong vowel, a sound-alike letter).
#
# Version 2 (17 Dec): both GPUs go on training the 384x2 model of version 1 (the one in the app), with the
# corrected list of one-syllable words that need no accent (ποιος, γιος...), at two learning rates; each stops
# itself after MINUTES. Version 1 trained a 384x2 and a 512x2 model from scratch for 215 minutes.
#
# The training code (gaf/spellnet.py and tools/kaggle/spell_train.py in the repository) is put into SOURCE below
# when this notebook is pushed, and written out as spelltrain.py to run.
import os, subprocess, sys, time
from pathlib import Path

SOURCE = None

RUNS = {
    # name: (hidden size, layers, learning rate, GPU)
    "spell-384x2-v2-lr5e-4": (384, 2, 5e-4, 0),
    "spell-384x2-v2-lr1e-3": (384, 2, 1e-3, 1),
}
MINUTES = 95    # training time; with start-up and the last check the run takes about 1 h 50 min

root = Path(os.environ.get("SPELL_ROOT", "/kaggle"))   # another folder only for a dry run elsewhere
inputs = root / "input"
train_bin = next(inputs.rglob("train_big.bin"))
dev_bin = next(inputs.rglob("dev_big.bin"))
vocab = next(p for p in inputs.rglob("vocab.json") if p.parent.name == "gaf")
start = next(inputs.rglob("spell-384x2.pt"))   # the version 1 model to go on from
work = root / "working"
runs = work / "runs"
runs.mkdir(parents=True, exist_ok=True)
script = work / "spelltrain.py"
script.write_text(SOURCE)
try:
    print(subprocess.run(["nvidia-smi", "-L"], capture_output=True, text=True).stdout, flush=True)
except OSError:
    print("no nvidia-smi", flush=True)
import torch
gpus = torch.cuda.device_count()
print("GPUs:", gpus, "train:", train_bin, "dev:", dev_bin, "vocab:", vocab, flush=True)

# Training reads short pieces from random places in the 2.2 GB file. On Kaggle's input disk each
# first read of a place is slow: the first run spent 15 minutes on its first 200 steps, then went
# 10 times faster once the file sat in memory. One read from start to end puts it there first.
t0 = time.time()
with open(train_bin, "rb") as f:
    while f.read(64 << 20):
        pass
print(f"read {train_bin.stat().st_size / 1e9:.1f} GB into memory in {time.time() - t0:.0f} s", flush=True)

procs = []
for name, (hidden, layers, lr, gpu) in RUNS.items():
    cmd = [sys.executable, "-u", str(script), name, str(hidden), str(layers), str(lr), str(MINUTES),
           str(train_bin), str(dev_bin), str(vocab), str(runs)]
    env = {**os.environ, "CUDA_VISIBLE_DEVICES": str(gpu if gpu < gpus else 0), "SPELL_WORKERS": "2",
           "SPELL_INIT": str(start), "SPELL_WARMUP": "300"}
    out = open(runs / f"{name}.out", "w")
    procs.append((name, subprocess.Popen(cmd, cwd=work, env=env, stdout=out, stderr=subprocess.STDOUT), out))
    print("started", name, flush=True)

shown = {name: 0 for name, _, _ in procs}
def show():
    for name, _, _ in procs:
        lines = (runs / f"{name}.out").read_text(errors="replace").splitlines()
        for line in lines[shown[name]:]:
            print(line, flush=True)
        shown[name] = len(lines)

while any(p.poll() is None for _, p, _ in procs):
    time.sleep(60)
    show()
show()
for name, p, _ in procs:
    print(name, "exit code", p.returncode, flush=True)
