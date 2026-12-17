"""The Typo Machine (gaf/typos.py): kinds of typos, and spoiled words that look like real ones."""
import collections

from gaf.typos import KINDS, TypoMachine, neighbours, what


def test_kinds_of_real_typos():
    assert what("ποιητης", "ποιητής") == "accent"
    assert what("Συντροφός", "Σύντροφος") == "accent"
    assert what("βασιληά", "βασιλιά") == "sound-alike vowel"
    assert what("βρίσκετε", "βρίσκεται") == "sound-alike vowel"
    assert what("άνρωπο", "άνθρωπο") == "missing letter"
    assert what("φέρντοντας", "φέρνοντας") == "extra letter"
    assert what("Όλλοι", "Όλοι") == "doubled letter"
    assert what("μηέρες", "ημέρες") == "swapped letters"
    assert what("τεχνολιγικά", "τεχνολογικά") == "neighbouring key"   # ι and ο are side by side
    assert what("πληθυσσό", "πληθυσμό") == "other letter"
    assert what("αναχυψής", "αναψυχής") == "other"


def test_keyboard_neighbours():
    assert neighbours("α", "σ") and neighbours("ι", "ο") and neighbours("ν", "μ")
    assert not neighbours("α", "π") and not neighbours("α", "α")


def test_machine_spoils_like_people():
    m = TypoMachine(seed=1)
    words = ["άνθρωπος", "σημαντικό", "δημιουργήθηκαν", "εκλογές", "Αθήνα", "τεχνολογία", "καλημέρα"] * 60
    seen = collections.Counter()
    for w in words:
        out, kind = m.word(w)
        assert out and out != w and kind in KINDS
        assert out[0].isupper() == w[0].isupper()   # keeps a capital first letter
        seen[kind] += 1
    assert len(seen) >= 8                            # every kind shows up
    assert seen["missing letter"] > seen["doubled letter"]


def test_machine_leaves_other_words_alone():
    m = TypoMachine(seed=2)
    assert m.word("Excel") == (None, None)
    assert m.word("ΟΗΕ") == (None, None)             # all capitals: an acronym
    typed, done = m.sentence("Θα σε πάρω τηλέφωνο μετά το meeting, εντάξει;", rate=1.0)
    assert "meeting," in typed and done
    assert TypoMachine(seed=3).sentence("Καλημέρα σε όλους", 1.0) == TypoMachine(seed=3).sentence("Καλημέρα σε όλους", 1.0)
