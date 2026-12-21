"""The word writer: the fix head of CC2 (tools/kaggle/cc2.py), shared by the trainer, the exporter (gaf/cc2app.py)
and the reference for the app's C# writer (src/GreekAIFlow.Core/WriterHead.cs).

When a word has been typed, the writer reads the trunk's states over it (with the character before it and the one
after it) backwards with a small GRU, then writes the word as it should be, letter by letter, with a GRU decoder that
looks back at the typed places (attention). Each letter is either written from the alphabet or copied from the typed
place it looks at (a pointer-generator, See et al. 2017). It ends the word with EOW. The app compares how likely the
best word it can write is with how likely the word as typed is, and changes the word only when the difference is
large enough.
"""
import torch
import torch.nn as nn
from torch.nn.utils.rnn import pack_padded_sequence, pad_packed_sequence


class WordWriter(nn.Module):
    """Writes the right word for a typed one. Reads the trunk's states over the typed word (with the character
    before it and the one after it) backwards with a small GRU; a GRU decoder then writes the word letter by letter,
    looking back at those places (attention), and ends it with EOW. Each letter is either written from the alphabet
    or copied from the typed place it looks at (a pointer-generator, See et al. 2017): most words are kept as typed,
    and digits, names and rare letters copy exactly instead of being guessed."""
    def __init__(self, V, H=1024, enc=256, dec=256, emb=64):
        super().__init__()
        self.V, self.EOW, self.BOS = V, V, V
        self.back = nn.GRU(H, enc, 1, batch_first=True)
        self.mem = nn.Linear(H + enc, dec)
        self.init = nn.Linear(H + enc, dec)
        self.emb = nn.Embedding(V + 1, emb)
        self.cell = nn.GRUCell(emb + dec, dec)
        self.q = nn.Linear(dec, dec, bias=False)
        self.out = nn.Linear(2 * dec, V + 1)
        self.gen = nn.Linear(2 * dec + emb, 1)      # write (1) or copy (0)
    def encode(self, h, idx, lens, ids):
        """h: trunk states (B, T, H). idx (N, L): places in h flattened, the window's last character first, padded
        with B*T (a zero row). ids (N, L): the typed characters there. Returns the memory (N, L, D), its mask, the
        decoder's first state and the ids."""
        H = h.shape[-1]
        flat = torch.cat([h.reshape(-1, H), h.new_zeros(1, H)])
        g = flat[idx]
        o, _ = self.back(pack_padded_sequence(g, lens.cpu(), batch_first=True, enforce_sorted=False))
        o, _ = pad_packed_sequence(o, batch_first=True, total_length=idx.shape[1])
        o = o.to(g.dtype)
        f = torch.cat([g, o], -1)
        m = torch.tanh(self.mem(f))
        mask = torch.arange(idx.shape[1], device=idx.device)[None, :] < lens.to(idx.device)[:, None]
        last = o[torch.arange(len(lens), device=idx.device), lens.to(idx.device) - 1]
        st = torch.tanh(self.init(torch.cat([g[:, 0], last], -1)))
        return m, mask, st, ids
    def step(self, prev, st, c, m, mask, ids):
        """One letter: log-probabilities (N, V+1) of the next one, and the new state."""
        e = self.emb(prev)
        st = self.cell(torch.cat([e, c], -1).to(st.dtype), st)
        a = torch.einsum("nld,nd->nl", m, self.q(st).to(m.dtype)).float().masked_fill(~mask, -1e9).softmax(-1)
        c = torch.einsum("nl,nld->nd", a.to(m.dtype), m)
        f = torch.cat([st, c.to(st.dtype)], -1)
        pg = torch.sigmoid(self.gen(torch.cat([f, e.to(f.dtype)], -1)).float())
        p = pg * self.out(f).float().softmax(-1)
        p = p.scatter_add(1, ids, (1 - pg) * a)
        return torch.log(p + 1e-9), st, c
    def logprobs(self, enc, tgt):
        """Teacher forced: log-probabilities (N, T, V+1) for target ids tgt (N, T), padded with -100."""
        m, mask, st, ids = enc
        N, T = tgt.shape
        prev = torch.full((N,), self.BOS, dtype=torch.long, device=tgt.device)
        c = m.new_zeros(N, m.shape[-1]); out = []
        for t in range(T):
            lo, st, c = self.step(prev, st, c, m, mask, ids)
            out.append(lo); prev = tgt[:, t].clamp(min=0)
        return torch.stack(out, 1)
    def word_logp(self, enc, tgt):
        lp = self.logprobs(enc, tgt)
        return (lp.gather(2, tgt.clamp(min=0)[..., None])[..., 0] * (tgt != -100)).sum(1)
    @torch.no_grad()
    def beam(self, enc, maxlen, k=4):
        """Beam search for every word at once. maxlen (N,): letters allowed. Returns tokens (N, k, T), log-probs
        (N, k) best first, and whether each beam ended with EOW."""
        m, mask, st, ids = enc
        N, D, V1, dev = m.shape[0], m.shape[-1], self.V + 1, m.device
        m, mask, st, ids = m.repeat_interleave(k, 0), mask.repeat_interleave(k, 0), st.repeat_interleave(k, 0), ids.repeat_interleave(k, 0)
        c = m.new_zeros(N * k, D)
        score = torch.full((N, k), -1e9, device=dev); score[:, 0] = 0
        done = torch.zeros((N, k), dtype=torch.bool, device=dev)
        toks = torch.zeros((N, k, 0), dtype=torch.long, device=dev)
        prev = torch.full((N * k,), self.BOS, dtype=torch.long, device=dev)
        maxlen = maxlen.to(dev); not_eow = torch.arange(V1, device=dev) != self.EOW
        for t in range(int(maxlen.max()) + 1):
            lo, st, c = self.step(prev, st, c, m, mask, ids)
            lp = lo.view(N, k, V1)
            lp = torch.where(done[..., None], torch.full_like(lp, -1e9), lp)
            lp[..., self.EOW] = torch.where(done, torch.zeros_like(score), lp[..., self.EOW])
            over = (t >= maxlen)[:, None, None] & not_eow
            lp = lp.masked_fill(over, -1e9)
            score, ix = (score[..., None] + lp).view(N, k * V1).topk(k, -1)
            parent, tok = ix // V1, ix % V1
            base = (torch.arange(N, device=dev)[:, None] * k + parent).view(-1)
            st, c = st[base], c[base]
            toks = torch.cat([toks.gather(1, parent[..., None].expand(-1, -1, toks.shape[2])), tok[..., None]], 2)
            done = done.gather(1, parent) | (tok == self.EOW)
            prev = tok.view(-1)
            if bool(done.all()): break
        return toks, score, done


def window_ids(x, idx):
    """The typed character at each window place (0 at padding)."""
    return torch.cat([x.reshape(-1), x.new_zeros(1)])[idx]
