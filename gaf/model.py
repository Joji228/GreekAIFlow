"""The language model: characters in, the probability of the next character out.

A small GRU: it reads text one character at a time and keeps a running state, so scoring the next
word after the words already typed costs only that word's characters.
"""
import json
from pathlib import Path
import torch
import torch.nn as nn

VOCAB_PATH = Path(__file__).resolve().parent / "vocab.json"

class CharLM(nn.Module):
    def __init__(self, vocab_size, hidden=384, layers=2, dropout=0.0):
        super().__init__()
        self.config = {"vocab_size": vocab_size, "hidden": hidden, "layers": layers}
        self.embed = nn.Embedding(vocab_size, hidden)
        self.rnn = nn.GRU(hidden, hidden, layers, batch_first=True, dropout=dropout if layers > 1 else 0)
        self.out = nn.Linear(hidden, vocab_size)

    def forward(self, ids, state=None):
        h, state = self.rnn(self.embed(ids), state)
        return self.out(h), state

class Vocab:
    def __init__(self, chars=None):
        self.chars = chars or json.load(open(VOCAB_PATH, encoding="utf-8"))
        self.index = {c: i for i, c in enumerate(self.chars)}

    def encode(self, text):
        return [self.index.get(c, 0) for c in text]

    def __len__(self):
        return len(self.chars)

def load(path):
    ckpt = torch.load(path, map_location="cpu", weights_only=False)
    vocab = Vocab(ckpt["vocab"])
    model = CharLM(**ckpt["config"])
    model.load_state_dict(ckpt["model"])
    model.eval()
    return model, vocab

@torch.no_grad()
def score(model, vocab, context, candidates):
    """log P(candidate | context) for each candidate, in nats, in one batch."""
    device = next(model.parameters()).device
    ctx = [1] + vocab.encode(context)               # start from a newline
    state = None
    if len(ctx) > 1:
        _, state = model(torch.tensor([ctx[:-1]], dtype=torch.long, device=device))   # read the context once
    last = ctx[-1]
    seqs = [vocab.encode(c) for c in candidates]
    n = max(len(s) for s in seqs)
    inp = torch.tensor([[last] + s + [0] * (n - len(s)) for s in seqs], dtype=torch.long)[:, :n]
    tgt = torch.tensor([s + [0] * (n - len(s)) for s in seqs], dtype=torch.long)
    mask = torch.tensor([[1] * len(s) + [0] * (n - len(s)) for s in seqs], dtype=torch.float)
    inp, tgt, mask = inp.to(device), tgt.to(device), mask.to(device)
    logits, _ = model(inp, None if state is None else state.expand(-1, len(seqs), -1).contiguous())
    logp = torch.log_softmax(logits.float(), -1).gather(-1, tgt.unsqueeze(-1)).squeeze(-1)
    return (logp * mask).sum(-1).tolist()
