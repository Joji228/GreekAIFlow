# Epsilon 1 Big: the teacher model for Greek AI Flow, trained on Kaggle's GPUs.
#
# Epsilon is the line of character-level language models behind Greek AI Flow
# (https://github.com/Joji228/GreekAIFlow), an open-source Windows app that fixes Greek and
# English typed on the wrong keyboard layout, and Greek accents and spelling, as you type.
# Epsilon 1 (1.9M parameters) runs in the app on the CPU. This run trains bigger models on about
# 1.2 billion characters of Greek and English text; the best one, Epsilon 1 Big, then teaches a
# small model for the app (distillation).
#
# Each GPU trains one candidate. A run stops itself before Kaggle's 12-hour limit and the next
# version of this notebook continues from the saved state (its own earlier output is an input).
import os, shutil, subprocess, sys, time
from pathlib import Path

SETTINGS = {
    # name: (hidden size, layers, million characters to train on, learning rate)
    # Version 3 used 2e-3 for both: dev bpc rose after about 3,000 steps, so the rates are lower now.
    "eps1big-1024x3": (1024, 3, CHARS_1024, 6e-4),
    "eps1big-768x3": (768, 3, CHARS_768, 8e-4),
}
WARMUP = 2000          # steps to ramp the learning rate up
MINUTES = 680          # stop and save after this long (Kaggle allows 12 hours)

inputs = Path("/kaggle/input")
data = next(p.parent for p in inputs.rglob("train_big.bin"))
codes = [p.parent.parent for p in inputs.rglob("gaf/train.py")]
code = next((c for c in codes if "greek-ai-flow-code" in str(c)), codes[0])   # the code dataset is newer than the copy beside the text
earlier = [p.parent for p in inputs.rglob("runs/*/state.pt")]
src = Path("/kaggle/working/src")
if src.exists():
    shutil.rmtree(src)
shutil.copytree(code, src)
runs = Path("/kaggle/working/runs")
runs.mkdir(parents=True, exist_ok=True)
print(subprocess.run(["nvidia-smi", "-L"], capture_output=True, text=True).stdout, flush=True)
print("data:", data, "code:", code, "earlier runs:", [str(p) for p in earlier], flush=True)

procs = []
for gpu, (name, (hidden, layers, chars, lr)) in enumerate(SETTINGS.items()):
    before = [p for p in earlier if p.name == name]
    cmd = [sys.executable, "-u", "-m", "gaf.train", name, "--runs", str(runs), "--data_dir", str(data),
           "--minutes", str(MINUTES)]
    if before:
        cmd += ["--resume", "--resume_from", str(before[0])]
    else:
        cmd += ["--hidden", str(hidden), "--layers", str(layers), "--chars", str(chars), "--data", "big",
                "--batch", "128", "--seq", "256", "--lr", str(lr), "--warmup", str(WARMUP), "--eval_every", "1000"]
    env = {**os.environ, "CUDA_VISIBLE_DEVICES": str(gpu), "PYTHONPATH": str(src)}
    log = open(runs / f"{name}.out", "a")
    procs.append((name, subprocess.Popen(cmd, cwd=src, env=env, stdout=log, stderr=subprocess.STDOUT), log))
    print("started", name, "on GPU", gpu, " ".join(cmd[3:]), flush=True)

# Show both runs' progress in this notebook's log while they train.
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
