"""Exports Epsilon 1 Spellcheck (gaf/spellnet.py) for the C# engine.

Usage: python3 -m gaf.spellexport MODEL.pt OUT.gafm [--parity OUT_parity.json]

A CC2 Spellcheck (tools/kaggle/cc2_spell.py: a checkpoint with "act" and "ins" heads) exports too; its header's
config says "edits": true. With --parity its probabilities are one row per character: the act head's, then ins's.

Same file format as gaf/export.py ("GAFM", version 1, JSON header, float32 tensors). The header's config has
"kind": "spell" and the list of labels, so the app can tell it from a keyboard model. With --parity, also writes
some texts and the label probabilities the Python model gives them, for the C# parity test.
"""
import json, struct, sys
import torch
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

def edit_probs(config, chars, sd, texts):
    """The Python side of the parity test for a model with edit heads (the shape of cc2_spell.Speller)."""
    rnn = torch.nn.GRU(config["emb"], config["hidden"], config["layers"], batch_first=True, bidirectional=True)
    rnn.load_state_dict({k[4:]: v for k, v in sd.items() if k.startswith("rnn.")})
    ids, out = {c: i for i, c in enumerate(chars)}, []
    with torch.no_grad():
        for t in texts:
            h, _ = rnn(sd["emb.weight"][[ids.get(c, 0) for c in t]][None])
            act = (h[0] @ sd["act.weight"].T + sd["act.bias"]).softmax(-1)
            ins = (h[0] @ sd["ins.weight"].T + sd["ins.bias"]).softmax(-1)
            out.append(torch.cat([act, ins], -1))
    return out

def main():
    src, dst = sys.argv[1], sys.argv[2]
    ck = torch.load(src, map_location="cpu", weights_only=False)
    edits = "act.weight" in ck["model"]
    if edits:
        sd = {("emb.weight" if k == "embed.weight" else k): v.float() for k, v in ck["model"].items()}
        chars = ck["vocab"]
        config = {k: ck["config"][k] for k in ("hidden", "layers", "emb")}
        config.update(kind="spell", edits=True)
        names = tensor_names(config["layers"])[:-2] + ["act.weight", "act.bias", "ins.weight", "ins.bias"]
    else:
        model, vocab = load(src)
        sd, chars = model.state_dict(), vocab.chars
        names = tensor_names(model.config["layers"])
        config = dict(model.config, kind="spell", label_names=LABELS)
    header = {"config": config, "vocab": chars,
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
        probs = edit_probs(config, chars, sd, PARITY_TEXTS) if edits else label_probs(model, vocab, PARITY_TEXTS)
        rows = [{"text": t, "probs": [[round(float(x), 6) for x in row] for row in p]} for t, p in zip(PARITY_TEXTS, probs)]
        json.dump(rows, open(out, "w", encoding="utf-8"), ensure_ascii=False)
        print(f"{out}: {len(rows)} texts")

if __name__ == "__main__":
    main()
