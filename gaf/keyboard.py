"""Physical keys and what the US English and the standard Windows Greek layouts type for them.

A key is (code, shift): code is what the key types on a US keyboard without Shift
('a'-'z', '0'-'9', and ` - = [ ] \\ ; ' , . /). For letters, shift means "comes out capital"
(Shift xor Caps Lock).

Greek has accent keys ("dead keys") that type nothing on their own and put their accent on
the next letter: ; then a gives ά, Shift+; then ι gives ϊ, Shift+W then ι gives ΐ.
"""
import unicodedata

Key = tuple  # (code: str, shift: bool)

LATIN = "abcdefghijklmnopqrstuvwxyz"
GREEK_LOWER = "αβψδεφγηιξκλμνοπ;ρστθωςχυζ"
GREEK_UPPER = "ΑΒΨΔΕΦΓΗΙΞΚΛΜΝΟΠ:ΡΣΤΘΩ\0ΧΥΖ"   # Shift+W is an accent key, see DEAD
US_PLAIN = " `1234567890-=[]\\;',./"
US_SHIFT = " ~!@#$%^&*()_+{}|:\"<>?"

TONOS, DIALYTIKA = "́", "̈"
DEAD = {(";", False): TONOS, (";", True): DIALYTIKA, ("w", True): DIALYTIKA + TONOS}
DEAD_ALONE = {(";", False): "΄", (";", True): "¨", ("w", True): "΅"}

ENGLISH, GREEK = "en", "el"

def english_char(key):
    code, shift = key
    if code in LATIN:
        return code.upper() if shift else code
    i = US_PLAIN.find(code)
    if i < 0:
        return None
    return US_SHIFT[i] if shift else US_PLAIN[i]

def greek_char(key):
    """What a non-accent key types on the Greek layout (None for accent keys)."""
    code, shift = key
    if key in DEAD:
        return None
    if code in LATIN:
        return (GREEK_UPPER if shift else GREEK_LOWER)[LATIN.index(code)]
    if code == ";":
        return None
    i = US_PLAIN.find(code)
    if i < 0:
        return None
    return US_SHIFT[i] if shift else US_PLAIN[i]

def type_english(keys):
    out = []
    for k in keys:
        c = english_char(k)
        if c is None:
            return None
        out.append(c)
    return "".join(out)

def type_greek(keys):
    """The text the keys type on the Greek layout, as Windows shows it; None if an accent key is left waiting."""
    out, i = [], 0
    while i < len(keys):
        k = keys[i]
        if k in DEAD:
            if i + 1 >= len(keys) or keys[i + 1] in DEAD:
                return None
            nxt = greek_char(keys[i + 1])
            if nxt is None:
                return None
            joined = unicodedata.normalize("NFC", nxt + DEAD[k])
            out.append(joined if len(joined) == 1 else DEAD_ALONE[k] + nxt)
            i += 2
            continue
        c = greek_char(k)
        if c is None:
            return None
        out.append(c)
        i += 1
    return "".join(out)

def type_keys(keys, layout):
    return type_english(keys) if layout == ENGLISH else type_greek(keys)

# Inverse maps: character -> keys that type it.
_EN_INV = {}
for code in LATIN + US_PLAIN:
    for shift in (False, True):
        c = english_char((code, shift))
        if c is not None:
            _EN_INV.setdefault(c, [(code, shift)])
_EL_INV = {}
for code in LATIN + US_PLAIN:
    for shift in (False, True):
        c = greek_char((code, shift))
        if c not in (None, "\0"):
            _EL_INV.setdefault(c, [(code, shift)])

def keys_for(text, layout):
    """The keys that type the text on the layout, or None if some character can't be typed there."""
    keys = []
    for ch in text:
        if layout == ENGLISH:
            k = _EN_INV.get(ch)
            if k is None:
                return None
            keys += k
            continue
        if ch in _EL_INV:
            keys += _EL_INV[ch]
            continue
        # An accented letter: the accent key, then the base letter.
        decomposed = unicodedata.normalize("NFD", ch)
        base, marks = decomposed[0], decomposed[1:]
        dead = next((d for d, m in DEAD.items() if m == marks), None)
        if dead is None or base not in _EL_INV:
            return None
        keys += [dead] + _EL_INV[base]
    return keys

def swap(text, typed_in):
    """Text as it comes out when the keys meant for one layout are typed in the other.
    swap("καλημέρα", ENGLISH) == "kalhm;era"."""
    meant = GREEK if typed_in == ENGLISH else ENGLISH
    keys = keys_for(text, meant)
    return None if keys is None else type_keys(keys, typed_in)

def is_word_key(key):
    """Letters, digits and the accent key make up a word; any other key ends it."""
    code, shift = key
    return code in LATIN or (code.isdigit() and not shift) or code == ";"

def render(keys, layout):
    """What Windows shows for the keys, and whether a Space after them is used up.
    An accent key left waiting before Space shows the accent alone (¨), and the Space types nothing."""
    text = type_keys(keys, layout)
    if text is not None:
        return text, False
    if layout == GREEK and keys and keys[-1] in DEAD:
        head = type_greek(keys[:-1])
        if head is not None:
            return head + DEAD_ALONE[keys[-1]], True
    return None, False
