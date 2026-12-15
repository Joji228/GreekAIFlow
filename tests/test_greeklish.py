import random
from gaf.greeklish import Person, strip_accents

def test_strip_accents():
    assert strip_accents("Καλημέρα, πρωτεΐνη") == "Καλημερα, πρωτεινη"

def test_writes_only_latin_for_greek_letters():
    rng = random.Random(0)
    text = "Θα σε πάρω τηλέφωνο αύριο, εντάξει; Ψάξε το κλειδί!"
    for _ in range(50):
        out = Person(rng).write(text)
        assert not any("Ͱ" <= c <= "Ͽ" for c in out), out
        assert out.count(" ") == text.count(" ")

def test_keeps_capitals_and_other_text():
    out = Person(random.Random(3)).write("Ο Νίκος έχει laptop 2020.")
    assert out[0] == "O" and "laptop 2020." in out
