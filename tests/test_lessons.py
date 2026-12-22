from gaf.lessons import Lessons, align

VOCAB = ["<unk>", "\n", " "] + list("αβγδεζηθικλμνξοπρστυφχψωςάέήίόύώΑΒΓΔΕΖΗΘΙΚΛΜΝΞΟΠΡΣΤΥΦΧΨΩabcdefghijklmnopqrstuvwxyz.,")


def fixed(text, acts, ins):
    return "".join((c if a == "=" else a) + i for c, a, i in zip(text, acts, ins))


def test_every_kind_of_typo_round_trips():
    lessons = Lessons(VOCAB, seed=1)
    cases = [("Το σπτι είναι μεγάλο.", "Το σπίτι είναι μεγάλο."),       # missing letter (and its accent)
             ("Το σπίιτι είναι μεγάλο.", "Το σπίτι είναι μεγάλο."),     # extra letter
             ("Το σπίτι ενίαι μεγάλο.", "Το σπίτι είναι μεγάλο."),      # swapped letters
             ("Το σπιτι ειναι μεγαλο.", "Το σπίτι είναι μεγάλο."),      # no accents
             ("Το σπίτι είναι μεγάλω.", "Το σπίτι είναι μεγάλο."),      # ο / ω
             ("ο σπίτι", "το σπίτι"),                                   # missing first letter of the line
             ("Το σπίτι είναι μεγάλο.", "Το σπίτι είναι μεγάλο.")]      # nothing to fix
    for typed, right in cases:
        text, acts, ins = lessons.label(typed.split(" "), right.split(" "))
        assert len(text) == len(acts) == len(ins)
        assert fixed(text, acts, ins) == "\n" + right


def test_two_letters_missing_in_one_place_cannot_be_written():
    assert align("σπτ", "σπίτι") is not None      # ί and ι missing in two different places: fine
    assert align("σπι", "σπίτι") is None          # «τι» missing together at the end: cannot be written


def test_machine_lessons_round_trip_and_leave_english_alone():
    lessons = Lessons(VOCAB, seed=3)
    line = "Η Μαρία έστειλε το report στον Νίκο χθες το βράδυ."
    for _ in range(300):
        text, acts, ins, kind = lessons.make(line)
        assert fixed(text, acts, ins) == "\n" + line
        start = text.index("report")
        assert all(a == "=" and i == "" for a, i in zip(acts[start:start + 6], ins[start:start + 6]))


def test_real_typos_without_a_sentence_are_put_into_clean_lines():
    rows = [{"wrong": "σπτι", "right": "σπίτι"}, {"wrong": "Μαρια", "right": "Μαρία", "name": True}]
    lessons = Lessons(VOCAB, rows, seed=2, real_share=1.0)
    line = "Το σπίτι, είναι της Μαρία."
    text, acts, ins, kind = lessons.make(line)
    assert kind == "real" and text == "\nΤο σπτι, είναι της Μαρία."      # punctuation kept, the name not used
    assert fixed(text, acts, ins) == "\n" + line
