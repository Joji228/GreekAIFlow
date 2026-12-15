"""Scores Epsilon 1 on dev_big and the training probes, for the reference line in big_chart.py. Run from the repo root."""
import json, sys, numpy as np, torch
sys.path.insert(0, str(__import__("pathlib").Path(__file__).resolve().parents[2]))
from gaf.model import CharLM, Vocab
from gaf.train import dev_bpc, probes, task_accuracy
torch.set_num_threads(4)
d = torch.load("models/gru384.pt", weights_only=False)
vocab = Vocab()
assert list(d["vocab"]) == list(vocab.chars)
m = CharLM(**d["config"]); m.load_state_dict(d["model"]); m.eval()
dev = np.fromfile("data/dev_big.bin", dtype=np.uint16)
t = probes(vocab)
with torch.no_grad():
    r = {"dev_bpc": dev_bpc(m, dev), "layout": task_accuracy(m, vocab, t["layout"]), "accent": task_accuracy(m, vocab, t["accent"])}
print(r)
