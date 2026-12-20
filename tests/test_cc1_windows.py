"""The word windows of CC1's fixer: each covers the word before, the word, and the character after it."""
import sys
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools" / "kaggle"))

def test_windows():
    from cc1 import word_windows
    text = "\nτο σπτι μου"
    x = [" " if c == " " else c for c in text]
    w = word_windows(x, len(x), " ")
    spans = ["".join(text[p] for p in pos) for pos, _ in w]
    assert spans == ["\nτο ", "το σπτι ", "σπτι μου"]
    pos, scored = w[1]
    assert scored[-1] is False and all(scored[:-1])          # the space after the word is not judged yet
    assert all(w[2][1])                                      # the last word has nothing after it
