# Greek AI Flow

Fixes Greek and English typed with the wrong keyboard language, and turns Greeklish into Greek, as you type,
using a tiny AI model that runs on the CPU, with no dictionaries and no internet.

**Status:** early work. Building the data and the benchmark against
[GreekReFlow](https://github.com/Joji228/GreekReFlow), the dictionary-based engine it aims to beat.

## What it does

The same as GreekReFlow, with an AI engine in place of the dictionaries:

1. **Wrong keyboard language, fixed as you type.** Greek typed on the English keyboard (`kalhm;era` → καλημέρα)
   and English typed on the Greek one (`ηελλο` → hello) are retyped when the word ends, and the keyboard is switched
   for you so the rest comes out right. English words inside Greek text stay English. Shift twice swaps the last
   word; Backspace twice undoes a fix and remembers the word.
2. **Greeklish to Greek**, with accents: `pws eisai?` → πώς είσαι;
3. **Spelling and accent fixes** (new, optional): missing or wrong accents and common misspellings
   (`Πρεπει` → Πρέπει, `υπόθαση` → υπόθεση), only when the model is confident.

All three use the same small model: rules list what a word could be, the model picks the likeliest in context.

## How it works

- **The model:** a small character-level language model (about 3M parameters, a few MB) trained on Greek
  and English text. It answers one question: given the words just typed, how likely is this next word?
- **Wrong keyboard language:** every word has exactly two readings, one per layout (`kalhm;era` / καλημέρα).
  The model scores both in context, together with the few words before, and the word is retyped only if the
  other reading wins by a clear margin.
- **Greeklish:** a table of what each Latin letter can stand for (i → ι, η, υ, ει, οι…) and where an accent can
  go. The model searches those options and picks the likeliest word. It can only write words that match the
  keys pressed.
- **Rules where rules are better:** passwords, web and e-mail addresses, undo and your own list of words to
  leave alone are plain code, never left to the model.
- **Small and fast:** inference is plain C#, with no runtime to install, under 10 ms per word on an ordinary laptop.

## Plan

1. Data and benchmark: corpora, test sets, GreekReFlow's scores on them. The keyboard fix must be at least as good
   as GreekReFlow's, with no more false fixes; Greeklish and mixed text should be clearly better.
2. Train the model in Python and check it against GreekReFlow. Stop here if it isn't better.
3. The engine in C#: keyboard, word tracking, candidates, inference, decisions, guardrails.
4. Tune every threshold together; score the held-out test set once.
5. A Windows tray app, built by GitHub Actions.
6. A head-to-head report: accuracy, size, memory, speed.

## Layout

- `gaf/` Python: keyboard model, data, training, evaluation.
- `tools/` corpus extraction (Wikipedia, OpenSubtitles).
- `tests/` Python tests (`python3 -m pytest tests`).

Corpora are not in the repository; `tools/` downloads and rebuilds them.
