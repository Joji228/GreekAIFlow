"""Exports Epsilon 1 Spellcheck (gaf/spellnet.py) for the C# engine.

Usage: python3 -m gaf.spellexport MODEL.pt OUT.gafm [--parity OUT_parity.json]

Same file format as gaf/export.py ("GAFM", version 1, JSON header, float32 tensors). The header's config has
"kind": "spell" and the list of labels, so the app can tell it from a keyboard model. With --parity, also writes
some texts and the label probabilities the Python model gives them, for the C# parity test.
"""
import json, struct, sys
from .spellnet import load, label_probs, LABELS

def tensor_names(layers):
    names = ["emb.weight"]
    for l in range(layers):
        for suffix in ("", "_reverse"):
            names += [f"rnn.{w}_l{l}{suffix}" for w in ("weight_ih", "weight_hh", "bias_ih", "bias_hh")]
    return names + ["out.weight", "out.bias"]

PARITY_TEXTS = ["Το ζευγαρι εχει αποκτησει μια κορη",
                "Θα σε παρω τηλεφωνο αυριο το πρωι.",
                "Ειναι πολυ ωραιο, δεν ειναι;",
                "ηταν εκει χθες"]

def main():
    src, dst = sys.argv[1], sys.argv[2]
    model, vocab = load(src)
    sd = model.state_dict()
    names = tensor_names(model.config["layers"])
    config = dict(model.config, kind="spell", label_names=LABELS)
    header = {"config": config, "vocab": vocab.chars,
              "tensors": [{"name": n, "shape": list(sd[n].shape)} for n in names]}
    blob = json.dumps(header, ensure_ascii=False).encode("utf-8")
    with open(dst, "wb") as f:
        f.write(b"GAFM")
        f.write(struct.pack("<ii", 1, len(blob)))
        f.write(blob)
        for n in names:
            f.write(sd[n].detach().float().numpy().astype("<f4").tobytes())
    print(f"{dst}: {sum(sd[n].numel() for n in names) / 1e6:.2f}M weights")
    if "--parity" in sys.argv:
        out = sys.argv[sys.argv.index("--parity") + 1]
        rows = [{"text": t, "probs": [[round(float(x), 6) for x in row] for row in p]}
                for t, p in zip(PARITY_TEXTS, label_probs(model, vocab, PARITY_TEXTS))]
        json.dump(rows, open(out, "w", encoding="utf-8"), ensure_ascii=False)
        print(f"{out}: {len(rows)} texts")

if __name__ == "__main__":
    main()
