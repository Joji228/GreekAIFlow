"""Writes Greek text in Greeklish the way different people do, for test and training data.

Each writer is a "person": a fixed set of habits drawn at random (spell η as i or h, θ as th, 8 or u,
drop accents, ...). Accents are always dropped: people do not type them in Greeklish.
"""
import random
import unicodedata

def strip_accents(text):
    return unicodedata.normalize("NFC", "".join(
        c for c in unicodedata.normalize("NFD", text) if unicodedata.category(c) != "Mn"))

# Each letter: list of (spelling, habit name). Habits are chosen per person.
# Each letter: spellings people use, with rough weights (most common first).
CHOICES = {
    "η": [("i", .7), ("h", .3)], "υ": [("i", .55), ("y", .35), ("u", .1)], "ω": [("o", .7), ("w", .27), ("v", .03)],
    "θ": [("th", .6), ("8", .32), ("u", .05), ("9", .03)], "ξ": [("ks", .55), ("x", .3), ("3", .1), ("j", .05)],
    "ψ": [("ps", .82), ("4", .13), ("c", .05)], "χ": [("x", .55), ("h", .3), ("ch", .15)],
    "β": [("v", .92), ("b", .08)], "ς": [("s", .96), ("w", .04)],
    "ει": [("ei", .55), ("i", .45)], "οι": [("oi", .55), ("i", .45)], "αι": [("ai", .6), ("e", .4)],
    "ου": [("ou", .88), ("u", .08), ("oy", .04)],
    "αυ": [("av", .6), ("au", .3), ("ay", .1)], "ευ": [("ev", .6), ("eu", .3), ("ey", .1)],
    "μπ": [("mp", .8), ("b", .2)], "ντ": [("nt", .85), ("d", .15)], "γκ": [("gk", .7), ("g", .3)],
    "γγ": [("gg", .6), ("ng", .4)],
}
SIMPLE = {"α": "a", "γ": "g", "δ": "d", "ε": "e", "ζ": "z", "ι": "i", "κ": "k", "λ": "l", "μ": "m",
          "ν": "n", "ο": "o", "π": "p", "ρ": "r", "σ": "s", "τ": "t", "φ": "f"}

STYLES = {
    # A phonetic writer spells what they hear; an orthographic one keeps η, υ, ω apart.
    "phonetic": {"η": "i", "υ": "i", "ω": "o", "ει": "i", "οι": "i", "αι": "e", "ου": "ou", "ς": "s"},
    "orthographic": {"η": "h", "υ": "y", "ω": "w", "ει": "ei", "οι": "oi", "αι": "ai", "ου": "ou", "ς": "s"},
}

def pick(rng, options):
    return rng.choices([o for o, _ in options], weights=[w for _, w in options])[0]

class Person:
    def __init__(self, rng: random.Random):
        base = STYLES[rng.choice(list(STYLES))]
        self.map = {}
        for greek, options in CHOICES.items():
            if greek in base and rng.random() < 0.8:
                self.map[greek] = base[greek]
            else:
                # Mostly the first (most common) spelling, sometimes another.
                self.map[greek] = pick(rng, options)
        self.mixed = rng.random() < 0.3      # sometimes switches spelling mid-text
        self.rng = rng

    def letter(self, greek):
        if self.mixed and self.rng.random() < 0.15 and greek in CHOICES:
            return pick(self.rng, CHOICES[greek])
        return self.map.get(greek) or SIMPLE.get(greek)

    def write(self, text):
        """Greek letters become Greeklish; everything else stays as it is."""
        plain = strip_accents(text)
        out, i = [], 0
        while i < len(plain):
            two = plain[i:i + 2].lower()
            one = plain[i].lower()
            upper = plain[i].isupper()
            if len(two) == 2 and two in CHOICES and two.isalpha():
                spelled = self.letter(two)
                i += 2
            elif one in CHOICES or one in SIMPLE:
                spelled = self.letter(one)
                i += 1
            else:
                # The Greek question mark is typed as ? in Greeklish.
                out.append("?" if plain[i] in ";\u037e" else plain[i])
                i += 1
                continue
            if upper:
                spelled = spelled[0].upper() + spelled[1:]
            out.append(spelled)
        return "".join(out)
