"""Greek AI Flow's engine, reference version in Python (the C# engine must match it).

Two modes, one model:
  LayoutEngine     words typed on the wrong keyboard layout are retyped, and the keyboard is switched.
  GreeklishEngine  Greeklish words become Greek, with accents; English words are left alone.

Both work word by word, when a word ends, and judge it in the context of the text already on screen.
"""
import math
from dataclasses import dataclass, field
import torch
from .keyboard import type_keys, render, keys_for, ENGLISH, GREEK, DEAD
from .model import Vocab
from . import spelling

def other(layout):
    return GREEK if layout == ENGLISH else ENGLISH

def portable(sep):
    """The separator types the same with the same keys on both layouts (space, comma, period...)."""
    return bool(sep) and all(keys_for(c, ENGLISH) is not None and keys_for(c, ENGLISH) == keys_for(c, GREEK) for c in sep)

class Scorer:
    """Log-probabilities of text after a context, from the character model."""
    def __init__(self, model, vocab: Vocab, context_chars=200):
        self.model, self.vocab, self.context_chars = model, vocab, context_chars

    @torch.no_grad()
    def state(self, context):
        ids = [1] + self.vocab.encode(context[-self.context_chars:])
        if len(ids) == 1:
            return None, 1
        _, st = self.model(torch.tensor([ids[:-1]], dtype=torch.long))
        return st, ids[-1]

    @torch.no_grad()
    def score(self, context, texts, state=None):
        """log P(text | context) for each text, in nats."""
        st, last = state or self.state(context)
        seqs = [self.vocab.encode(t) for t in texts]
        n = max(1, max(len(s) for s in seqs))
        inp = torch.tensor([([last] + s)[:len(s)] + [0] * (n - len(s)) for s in seqs], dtype=torch.long)
        tgt = torch.tensor([s + [0] * (n - len(s)) for s in seqs], dtype=torch.long)
        mask = torch.tensor([[1.0] * len(s) + [0.0] * (n - len(s)) for s in seqs])
        h0 = None if st is None else st.expand(-1, len(seqs), -1).contiguous()
        logits, _ = self.model(inp, h0)
        logp = torch.log_softmax(logits, -1).gather(-1, tgt.unsqueeze(-1)).squeeze(-1)
        return (logp * mask).sum(-1).tolist()

# ---------------------------------------------------------------- keyboard layout fix

def retype(keys, layout, after=""):
    """The keys as the layout types them; in Greek a σ that ends a word is ς (unless an abbreviation's period follows)."""
    text = type_keys(keys, layout)
    if layout != GREEK or text is None:
        return text
    last = len(text) - 1
    while last >= 0 and not text[last].isalpha():
        last -= 1
    if last >= 1 and text[last] == "σ" and text[last - 1].isalpha() and not (text[last + 1:] + after).startswith("."):
        text = text[:last] + "ς" + text[last + 1:]
    return text

@dataclass
class Word:
    keys: list
    typed_in: str
    layout: str           # the layout its text on screen is in now
    screen: str
    sep: str = ""         # what follows it on screen (" ", ", "...)
    settled: bool = False # decided with confidence: not re-judged with later words

@dataclass
class Action:
    """Erase `backspaces` characters, type `text`, then switch the keyboard to `switch_to` if set."""
    backspaces: int = 0
    text: str = ""
    switch_to: str | None = None

@dataclass
class LayoutSettings:
    margin: float = 3.0         # nats the other reading must win by
    span_margin: float = 1.0    # extra words before it are retyped too if that scores this much better
    max_span: int = 4
    context_chars: int = 200
    spelling: bool = False      # also fix Greek spelling and accents
    # Nats a spelling fix must win by, by kind of fix (tuned on the dev split with gaf/spelltune.py):
    spell_accent_add: float = 3.5    # an accent on a word typed without one
    spell_accent_move: float = 9.0   # the accent moved to another vowel
    spell_letters: float = 9.0       # a vowel sound spelled another way (ι/η/υ/ει/οι, ο/ω, ε/αι)
    spell_name_extra: float = 3.0    # more for a capitalised word in mid-sentence: probably a name
    spell_later: bool = True         # judge a word's spelling when the next word ends, with that word as context

class LayoutEngine:
    """Judges each finished word: is it the language of the layout it was typed in, or the other one?"""
    def __init__(self, scorer: Scorer, settings: LayoutSettings = None):
        self.s = scorer
        self.cfg = settings or LayoutSettings()
        self.reset()

    def reset(self, screen=""):
        self.history, self.before = [], screen
        self.pending = None      # with spell_later: the word whose spelling is judged when the next word ends
        self._new_pending = None

    def screen_text(self):
        return self.before + "".join(w.screen + w.sep for w in self.history)

    def end_word(self, keys, typed_in, sep):
        """A word ended by `sep` (as the current layout types the ending key). Returns an Action or None.
        With spell_later, the word before it may be respelled too, now that the model can see this word."""
        prev, self.pending, self._new_pending = self.pending, None, None
        shown, _ = render(keys, typed_in)
        action = self._end_word(keys, typed_in, sep)
        cur = self.history[-1] if self.history else None
        if (prev is not None and cur is not None and len(self.history) >= 2 and self.history[-2] is prev
                and prev.layout == GREEK and shown is not None and (action is None or action.backspaces == len(shown))):
            context = self.text_before(len(self.history) - 2)
            fixed = self.spell(context, prev.screen, prev.sep + cur.screen + (" " if sep == " " else ""))
            if fixed:
                now = action.text if action else shown
                erase = len(prev.screen) + len(prev.sep) + len(shown)
                text = fixed + prev.sep + now
                prev.screen = fixed
                action = Action(backspaces=erase, text=text, switch_to=action.switch_to if action else None)
        self.pending = self._new_pending
        return action

    def flush(self):
        """With spell_later: judge the waiting word now, with nothing after it (the text ended: Enter, focus lost,
        a pause). Returns an Action or None."""
        p, self.pending = self.pending, None
        if p is None or not self.history or self.history[-1] is not p:
            return None
        fixed = self.spell(self.text_before(len(self.history) - 1), p.screen, "")
        if not fixed:
            return None
        erase = len(p.screen) + len(p.sep)
        text = fixed + p.sep
        p.screen = fixed
        return Action(backspaces=erase, text=text)

    def text_before(self, i):
        """The screen text before the i-th word of history."""
        return self.before + "".join(w.screen + w.sep for w in self.history[:i])

    def _end_word(self, keys, typed_in, sep):
        screen, eats_space = render(keys, typed_in)
        if screen is None:
            self._push(Word(keys, typed_in, typed_in, "?", sep, True))
            return None
        target = other(typed_in)
        alt = retype(keys, target, sep)
        word = Word(keys, typed_in, typed_in, screen, sep)
        if alt is None or alt == screen or not any(c.isalpha() for c in screen + alt):
            word.settled = not any(c.isalpha() for c in screen)
            self._push(word)
            return None

        context = self.screen_text()
        tail = " " if sep == " " else ""
        a, b = self.s.score(context, [screen + tail, alt + tail])
        if b - a < self.cfg.margin:
            word.settled = a - b > self.cfg.margin
            if typed_in == GREEK and self.cfg.spelling and self.cfg.spell_later:
                self._push(word)
                self._new_pending = word   # judged when the next word ends (or at flush)
                return None
            fixed = self.spell(context, screen, tail) if typed_in == GREEK else None
            if fixed:
                word.screen = fixed
                self._push(word)
                return Action(backspaces=len(screen), text=fixed)
            self._push(word)
            return None

        # Retype it; and the unsettled words just before it, typed in the same layout, if that reads better.
        span = 0
        best_gain = 0.0
        cands = []
        for k in range(1, self.cfg.max_span + 1):
            if len(self.history) < k:
                break
            w = self.history[-k]
            if (w.settled and any(c.isalpha() for c in w.screen)) or w.layout != typed_in or not portable(w.sep) \
                    or retype(w.keys, target, w.sep) is None:   # some keys have no character on the other layout
                break
            cands.append(k)
        if cands:
            k_max = cands[-1]
            start = len(self.history) - k_max
            ctx = self.before + "".join(w.screen + w.sep for w in self.history[:start])
            texts = []
            for k in [0] + cands:
                parts = []
                for i, w in enumerate(self.history[start:]):
                    converted = i >= k_max - k
                    parts.append((retype(w.keys, target, w.sep) if converted else w.screen) + w.sep)
                texts.append("".join(parts) + alt + tail)
            scores = self.s.score(ctx, texts)
            for k, sc in zip(cands, scores[1:]):
                if sc - scores[0] > self.cfg.span_margin and sc - scores[0] > best_gain:
                    span, best_gain = k, sc - scores[0]

        erase = len(screen)
        new_text = alt
        for w in self.history[len(self.history) - span:]:
            pass
        if span:
            old = "".join(w.screen + w.sep for w in self.history[-span:])
            new = ""
            for w in self.history[-span:]:
                w.screen = retype(w.keys, target, w.sep)
                w.layout = target
                w.settled = True
                new += w.screen + w.sep
            erase += len(old)
            new_text = new + alt
        if target == GREEK:
            ctx = context if not span else self.screen_text()[:len(self.screen_text()) - len("".join(w.screen + w.sep for w in self.history[-span:]))] + new_text[:-len(alt)]
            fixed = self.spell(ctx, alt, tail)
            if fixed:
                new_text = new_text[:-len(alt)] + fixed
                alt = fixed
        word.screen, word.layout, word.settled = alt, target, True
        if eats_space:
            # The Space after an accent key was used up showing the accent (Λοοκ¨); with the fix it is typed.
            word.sep = " "
            self._push(word)
            return Action(backspaces=erase, text=new_text + " ", switch_to=target)
        self._push(word)
        return Action(backspaces=erase, text=new_text, switch_to=target)

    def spell(self, context, text, tail):
        """A better spelling of a Greek word (keeping any punctuation stuck to it), or None."""
        if not self.cfg.spelling:
            return None
        start, end = 0, len(text)
        while start < end and not text[start].isalpha():
            start += 1
        while end > start and not text[end - 1].isalpha():
            end -= 1
        core = text[start:end]
        cands = spelling.candidates(core)
        if len(cands) < 2:
            return None
        scores = self.s.score(context, [text[:start] + c + text[end:] + tail for c in cands])
        prev = context.rstrip(" ").rsplit(" ", 1)[-1] if context.strip() else ""
        best = spelling.choose(core, cands, scores, spelling.sentence_start(prev), self.cfg)
        return None if best == core else text[:start] + best + text[end:]

    def _push(self, word):
        self.history.append(word)
        while len(self.history) > 8:
            w = self.history.pop(0)
            self.before += w.screen + w.sep
        self.before = self.before[-self.cfg.context_chars:]

    def boundary(self, text):
        """Space or punctuation after nothing (no word): it goes onto the last word's separator."""
        if self.history:
            self.history[-1].sep += text
        else:
            self.before += text

# ---------------------------------------------------------------- Greeklish

# What each Latin spelling can stand for, with a small cost for the less usual readings.
GL_MULTI = {
    "th": [("θ", 0)], "ch": [("χ", 0)], "kh": [("χ", 0)], "ps": [("ψ", 0), ("πσ", 2)], "ks": [("ξ", 0), ("κσ", 2)],
    "ou": [("ου", 0)], "oy": [("ου", 0), ("οι", 1)], "ei": [("ει", 0), ("ι", 2)], "oi": [("οι", 0)], "ai": [("αι", 0)],
    "au": [("αυ", 0), ("αου", 2)], "av": [("αυ", 0), ("αβ", 0.5)], "af": [("αυ", 0.5), ("αφ", 0)],
    "eu": [("ευ", 0), ("εου", 2)], "ev": [("ευ", 0), ("εβ", 0.5)], "ef": [("ευ", 0.5), ("εφ", 0)],
    "mp": [("μπ", 0)], "nt": [("ντ", 0)], "gk": [("γκ", 0)], "gg": [("γγ", 0), ("γκ", 1)], "ng": [("γγ", 0.5), ("νγ", 0.5)],
    "ts": [("τσ", 0)], "tz": [("τζ", 0)],
}
GL_SINGLE = {
    "a": [("α", 0)], "b": [("β", 0), ("μπ", 0.5)], "c": [("ψ", 1), ("κ", 1), ("σ", 1.5)], "d": [("δ", 0), ("ντ", 0.5)],
    "e": [("ε", 0), ("αι", 0.5), ("η", 2)], "f": [("φ", 0)], "g": [("γ", 0), ("γκ", 1)], "h": [("η", 0), ("χ", 0.5)],
    "i": [("ι", 0), ("η", 0), ("υ", 0), ("ει", 0), ("οι", 0)], "j": [("ξ", 0.5), ("τζ", 1)], "k": [("κ", 0)], "l": [("λ", 0)],
    "m": [("μ", 0)], "n": [("ν", 0)], "o": [("ο", 0), ("ω", 0)], "p": [("π", 0)], "q": [("ς", 2), ("κ", 2)], "r": [("ρ", 0)],
    "s": [("σ", 0)], "t": [("τ", 0)], "u": [("υ", 0), ("ου", 0), ("θ", 1)], "v": [("β", 0), ("ω", 1), ("υ", 1)],
    "w": [("ω", 0), ("ς", 0.5)], "x": [("χ", 0), ("ξ", 0)], "y": [("υ", 0), ("ι", 0.5), ("η", 1)], "z": [("ζ", 0)],
    "8": [("θ", 0)], "9": [("θ", 0.5)], "3": [("ξ", 0.5)], "4": [("ψ", 0.5)], "0": [("ο", 1.5)],
}
VOWELS = set("αεηιουω")
ACCENT = {"α": "ά", "ε": "έ", "η": "ή", "ι": "ί", "ο": "ό", "υ": "ύ", "ω": "ώ"}
DIALYTIKA = {"ι": "ϊ", "υ": "ϋ"}
ACCENT_COST = 0.0

def options(word, pos):
    """(consumed, greek, cost) readings of the Latin word at pos."""
    out = []
    low = word.lower()
    two = low[pos:pos + 2]
    if len(two) == 2 and two in GL_MULTI:
        out += [(2, g, c) for g, c in GL_MULTI[two]]
    one = low[pos]
    for g, c in GL_SINGLE.get(one, []):
        out.append((1, g, c))
    if not out:
        out.append((1, word[pos], 0))   # digits, hyphens...: as typed
    return out

def accented(greek):
    """The reading with one accent on its last vowel (ου → ού, αι → αί), and dialytika variants (αϊ)."""
    res = []
    for i in range(len(greek) - 1, -1, -1):
        if greek[i] in ACCENT:
            res.append(greek[:i] + ACCENT[greek[i]] + greek[i + 1:])
            break
    if len(greek) == 2 and greek[0] in "αεο" and greek[1] in DIALYTIKA:
        res.append(greek[0] + DIALYTIKA[greek[1]])
        res.append(ACCENT[greek[0]] + greek[1])
    return res

def apply_case(latin_piece, greek):
    if latin_piece[:1].isupper():
        return greek[:1].upper() + greek[1:] if not (len(latin_piece) > 1 and latin_piece.isupper()) else greek.upper()
    return greek

@dataclass
class GreeklishSettings:
    beam: int = 12
    keep_margin: float = 2.0   # an English/Latin word stays as typed if it scores this much better than the best Greek
    context_chars: int = 200

class GreeklishEngine:
    def __init__(self, scorer: Scorer, settings: GreeklishSettings = None):
        self.s = scorer
        self.cfg = settings or GreeklishSettings()

    @torch.no_grad()
    def convert(self, context, word, after=" "):
        """The Greek for one Greeklish word (or the word itself if it reads better as typed)."""
        if not any(c.isalpha() for c in word):
            return word
        model, vocab = self.s.model, self.s.vocab
        st, last = self.s.state(context)
        # Hypothesis: (score, greek text, accent used, state, last id)
        beams = {0: [(0.0, "", False, st, last)]}
        n = len(word)
        all_caps = word.isupper() and len(word) > 1
        for pos in range(n):
            hyps = beams.pop(pos, [])
            if not hyps:
                continue
            ext = []
            for score, text, acc, hs, hl in hyps:
                for consumed, greek, cost in options(word, pos):
                    if pos + consumed > n:
                        continue
                    piece = word[pos:pos + consumed]
                    end = pos + consumed == n
                    variants = [(greek, acc)]
                    if not acc:
                        variants += [(g, True) for g in accented(greek)]
                    for g, a in variants:
                        if end:
                            g = g[:-1] + "ς" if g.endswith("σ") else g
                        g = g.upper() if all_caps else apply_case(piece, g) if pos == 0 or piece[:1].isupper() else g
                        ext.append((score - cost - (ACCENT_COST if a and not acc else 0), text, g, a, hs, hl, pos + consumed))
            # Score the new characters with the model, in one batch.
            m = max(len(e[2]) for e in ext)
            inp = torch.tensor([[e[5]] + vocab.encode(e[2])[:-1] + [0] * (m - len(e[2])) for e in ext], dtype=torch.long)
            tgt = torch.tensor([vocab.encode(e[2]) + [0] * (m - len(e[2])) for e in ext], dtype=torch.long)
            states = [e[4] for e in ext]
            h0 = None if states[0] is None else torch.cat(states, 1)
            logits, hn = model(inp, h0)
            logp = torch.log_softmax(logits, -1).gather(-1, tgt.unsqueeze(-1)).squeeze(-1)
            # The state after each one's own last character: run them one length at a time.
            lengths = [len(e[2]) for e in ext]
            out_states = []
            if all(L == m for L in lengths):
                out_states = [hn[:, i:i + 1] for i in range(len(ext))]
            else:
                outs = {}
                for L in set(lengths):
                    idx = [i for i, l in enumerate(lengths) if l == L]
                    h_sub = None if h0 is None else h0[:, idx]
                    _, h_l = model(inp[idx, :L], h_sub)
                    for j, i in enumerate(idx):
                        outs[i] = h_l[:, j:j + 1]
                out_states = [outs[i] for i in range(len(ext))]
            for i, e in enumerate(ext):
                sc = e[0] + logp[i, :lengths[i]].sum().item()
                ids = vocab.encode(e[2])
                beams.setdefault(e[6], []).append((sc, e[1] + e[2], e[3], out_states[i], ids[-1]))
            for p in list(beams):
                beams[p] = sorted(beams[p], key=lambda h: -h[0])[:self.cfg.beam]
        finals = beams.get(n, [])
        if not finals:
            return word
        # Add the end of the word (the space or punctuation after it) and pick the best.
        tail = after if after else " "
        greek_scores = []
        for sc, text, _, hs, hl in finals:
            ids = vocab.encode(tail)
            logits, _ = model(torch.tensor([[hl] + ids[:-1]], dtype=torch.long), hs)
            lp = torch.log_softmax(logits, -1)[0, torch.arange(len(ids)), torch.tensor(ids)].sum().item()
            greek_scores.append((sc + lp, text))
        best_score, best = max(greek_scores)
        keep = self.s.score(context, [word + tail], state=(st, last))[0]
        if keep - best_score > self.cfg.keep_margin:
            return word
        return best
