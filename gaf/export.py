"""Exports a trained model for the C# engine.

Usage: python3 -m gaf.export runs/NAME/model.pt OUT.gafm [--parity OUT_parity.json]

File format (little-endian):
  "GAFM" magic, int32 version (1), int32 header length, header (UTF-8 JSON: config, vocab, tensors with
  name and shape, in order), then every tensor's float32 values in that order.
With --parity, also writes texts and their log-probabilities from the Python model, for the C# parity test.
"""
import json, struct, sys
import numpy as np
import torch
from .model import load
from .engine import Scorer

TENSORS = ["embed.weight"] + [f"rnn.{w}_l{l}" for l in range(8) for w in ("weight_ih", "weight_hh", "bias_ih", "bias_hh")] + ["out.weight", "out.bias"]

def main():
    src, dst = sys.argv[1], sys.argv[2]
    model, vocab = load(src)
    sd = model.state_dict()
    names = [n for n in TENSORS if n in sd]
    header = {"config": model.config, "vocab": vocab.chars,
              "tensors": [{"name": n, "shape": list(sd[n].shape)} for n in names]}
    blob = json.dumps(header, ensure_ascii=False).encode("utf-8")
    with open(dst, "wb") as f:
        f.write(b"GAFM")
        f.write(struct.pack("<ii", 1, len(blob)))
        f.write(blob)
        for n in names:
            f.write(sd[n].detach().float().numpy().astype("<f4").tobytes())
    print(f"{dst}: {sum(sd[n].numel() for n in names)/1e6:.2f}M weights")
    if "--parity" in sys.argv:
        out = sys.argv[sys.argv.index("--parity") + 1]
        scorer = Scorer(model, vocab)
        cases = [("", "Καλημέρα"), ("Θα σε πάρω ", "τηλέφωνο "), ("Good morning, ", "how are you?"),
                 ("Στείλε μου το ", "report "), ("Στείλε μου το ", "ρεπορτ "), ("I'm ", "tired.")]
        rows = [{"context": c, "text": t, "logp": scorer.score(c, [t])[0]} for c, t in cases]
        json.dump(rows, open(out, "w", encoding="utf-8"), ensure_ascii=False, indent=1)
        print(f"{out}: {len(rows)} cases")

if __name__ == "__main__":
    main()
