# Epsilon 1.1: small models for the Greek AI Flow app, taught by Epsilon 1 Big (distillation).
#
# Epsilon is the line of character-level language models behind Greek AI Flow
# (https://github.com/Joji228/GreekAIFlow), an open-source Windows app that fixes Greek and
# English typed on the wrong keyboard layout, and Greek accents and spelling, as you type.
# The app runs its model on the CPU of an ordinary laptop, so it must stay small. Here three
# student sizes learn from the real text and from Epsilon 1 Big's guess for every next character;
# the app then gets the biggest one that is still fast enough on a slow laptop.
#
# GPU 0 trains the largest student, GPU 1 the two smaller ones side by side. A run stops itself
# before Kaggle's 12-hour limit; the next version continues from the saved state.
import os, shutil, subprocess, sys, time
from pathlib import Path

STUDENTS = {
    # name: (hidden size, layers, million characters, learning rate, GPU)
    "eps11-512x3": (512, 3, 1500, 1e-3, 0),
    "eps11-512x2": (512, 2, 1500, 1.2e-3, 1),
    "eps11-384x2": (384, 2, 1500, 1.5e-3, 1),
}
WARMUP = 2000
KD, KD_TEMP = 0.7, 1.0   # weight of the teacher's guesses; the rest is the real text
MINUTES = 400            # stop and save after this long (Kaggle allows 12 hours; this also spares the weekly GPU quota)

inputs = Path("/kaggle/input")
data = next(p.parent for p in inputs.rglob("train_big.bin"))
codes = [p.parent.parent for p in inputs.rglob("gaf/train.py")]
code = next((c for c in codes if "greek-ai-flow-code" in str(c)), codes[0])
teacher = next(p for p in inputs.rglob("eps1big-1024x3/model.pt"))
earlier = [p.parent for p in inputs.rglob("runs/*/state.pt") if p.parent.name in STUDENTS]
src = Path("/kaggle/working/src")
if src.exists():
    shutil.rmtree(src)
shutil.copytree(code, src)
runs = Path("/kaggle/working/runs")
runs.mkdir(parents=True, exist_ok=True)
print(subprocess.run(["nvidia-smi", "-L"], capture_output=True, text=True).stdout, flush=True)
print("data:", data, "code:", code, "teacher:", teacher, "earlier runs:", [str(p) for p in earlier], flush=True)

procs = []
for name, (hidden, layers, chars, lr, gpu) in STUDENTS.items():
    before = [p for p in earlier if p.name == name]
    cmd = [sys.executable, "-u", "-m", "gaf.train", name, "--runs", str(runs), "--data_dir", str(data),
           "--minutes", str(MINUTES)]
    if before:
        cmd += ["--resume", "--resume_from", str(before[0])]
    else:
        cmd += ["--hidden", str(hidden), "--layers", str(layers), "--chars", str(chars), "--data", "big",
                "--batch", "128", "--seq", "256", "--lr", str(lr), "--warmup", str(WARMUP), "--eval_every", "1000",
                "--teacher", str(teacher), "--kd", str(KD), "--kd_temp", str(KD_TEMP)]
    env = {**os.environ, "CUDA_VISIBLE_DEVICES": str(gpu), "PYTHONPATH": str(src)}
    log = open(runs / f"{name}.out", "a")
    procs.append((name, subprocess.Popen(cmd, cwd=src, env=env, stdout=log, stderr=subprocess.STDOUT), log))
    print("started", name, "on GPU", gpu, " ".join(cmd[3:]), flush=True)

# Show the runs' progress in this notebook's log while they train.
shown = {name: 0 for name, _, _ in procs}
while any(p.poll() is None for _, p, _ in procs):
    time.sleep(60)
    for name, _, _ in procs:
        lines = open(runs / f"{name}.out").read().splitlines()
        for line in lines[shown[name]:]:
            print(f"[{name}] {line}", flush=True)
        shown[name] = len(lines)
for name, p, log in procs:
    log.close()
    lines = open(runs / f"{name}.out").read().splitlines()
    for line in lines[shown[name]:]:
        print(f"[{name}] {line}", flush=True)
    print(name, "exit code", p.returncode, flush=True)
shutil.rmtree(src)   # keep only the runs in the output
