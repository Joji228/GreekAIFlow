from gaf.keyboard import swap, keys_for, type_greek, type_english, ENGLISH, GREEK

def test_greek_typed_on_english():
    assert swap("καλημέρα", ENGLISH) == "kalhm;era"
    assert swap("Είδες;", ENGLISH) == "E;idewq"

def test_english_typed_on_greek():
    assert swap("hello", GREEK) == "ηελλο"
    assert swap("merge", GREEK) == "μεργε"

def test_accents_and_dialytika():
    for word in ["ά", "Ά", "ϊ", "ΐ", "ΰ", "πρωτεΐνη", "Ώρα", "ς"]:
        assert type_greek(keys_for(word, GREEK)) == word, word

def test_round_trip_sentence():
    greek_part = "Βάλε στη φόρτιση"
    assert type_greek(keys_for(greek_part, GREEK)) == greek_part
    assert type_english(keys_for("Hello, world!", ENGLISH)) == "Hello, world!"

def test_backslash_and_space():
    assert type_english(keys_for("a\\b c", ENGLISH)) == "a\\b c"
