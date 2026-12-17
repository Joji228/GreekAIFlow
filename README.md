<p align="center">
  <img src="docs/images/logo.svg" width="104" alt="">
</p>

<h1 align="center">Greek AI Flow</h1>

<p align="center">
  <b>Type in Greek or English. The keyboard catches up.</b><br>
  <sub>Epsilon 1.1, a tiny AI model on your own PC · works offline · one 19 MB file · open source</sub>
</p>

<p align="center">
  <a href="https://github.com/Joji228/GreekAIFlow/releases/latest/download/GreekAIFlow-win-x64.zip"><img src="https://img.shields.io/github/v/release/Joji228/GreekAIFlow?style=for-the-badge&label=Download%20Greek%20AI%20Flow&logo=windows&logoColor=white&color=E2703A&labelColor=1F1A17" alt="Download Greek AI Flow for Windows (latest version)"></a>
</p>

Greek AI Flow fixes words typed on the wrong keyboard language, in Greek, English or both mixed, and, if you want, fixes Greek accents and spelling, as you type.
Instead of dictionaries it uses **Epsilon 1.1**, a tiny language model (3.3M parameters) made for it. It runs on your own CPU. Nothing you type leaves your PC; the only time the app goes online is to check GitHub for a new version.

> **Status: engine and model work; the Windows app is a preview (see the latest release above).**
> On the same test sentences it beats GreekReFlow on wrong-keyboard fixes and mixed Greek/English, and is level on leaving correct text alone.
> The [Windows tray app](#windows-app-preview) is an early preview: one 19 MB exe with Epsilon 1.1 built in; keyboard fixes and spelling work, and other models can be downloaded in the app.

![Greek AI Flow (Epsilon 1.1) vs GreekReFlow on the same 2,000-sentence test sets](docs/images/results.png)

## About

If you write in Greek and English, you know the slip: you start a word and it comes out as `kalhm;era` or `ηελλο` because the other keyboard was on. Greek AI Flow catches that as you type. It retypes the word in the right letters and switches the keyboard for you. It can also add missing Greek accents and fix the vowel mix-ups that a spell checker would underline (ο/ω, ι/η/υ/ει/οι, ε/αι).

What makes it different is how it decides. Instead of word lists, it uses **Epsilon**, a family of tiny language models trained only for this job. The model reads the whole sentence, so it can tell when an English word in a Greek sentence is meant to be English. It is small enough to run on an ordinary laptop's CPU, so it works offline and nothing you type leaves your PC.

Greek AI Flow is free and open source: GPL-3.0 for the code, CC BY-SA 4.0 for the models.

## Contents

- [About](#about)
- [What it does](#what-it-does)
- [Windows app (preview)](#windows-app-preview)
- [Results](#results)
- [How it works](#how-it-works)
- [The models: Epsilon](#the-models-epsilon)
- [Build and run it yourself](#build-and-run-it-yourself)
- [Repository layout](#repository-layout)
- [Roadmap](#roadmap)
- [License](#license)
- [Credits](#credits)

## What it does

Two kinds of fixes, both as you type, both decided by the model.

### 1. Wrong keyboard language, fixed as you type

| You type | With the keyboard on | You get |
|---|---|---|
| `kalhm;era` | English | καλημέρα |
| `ηελλο` | Greek | hello |

- **When it acts:** the word is retyped when it ends, and the keyboard switches for you so the rest of the sentence comes out right.
- **Mixed text:** English words inside Greek text stay English, for example *Πήγα στο meeting με τον Γιώργο*.
- **Shift twice** swaps the last word to the other language.
- **Backspace twice** undoes a fix. With *Remember words you undo* on (in Typing), that word is never fixed again.

### 2. Greek spelling and accent fixes (optional)

Missing accents and common vowel mix-ups (ι/η/υ/ει/οι, ο/ω, ε/αι) are corrected, but only when the model is confident. A word is checked when you finish the next one, so the fix can use what comes after it (της ομάδας, τις ομάδες). This mode is off by default.

From v0.6.3 you can download a spellcheck model (15 MB; **Epsilon 1.1 Spellcheck** from v0.6.5) on the Spelling page: a second, smaller model trained only on Greek spelling. With it, a missing accent is added as soon as the word ends, and other fixes come after the next word.

### Never touched

- Passwords.
- Web and e-mail addresses.
- Words in your Exceptions list.

These rules are plain code, never left to the model.

## Windows app (preview)

A small tray app that fixes text as you type, in any program. **One 19 MB file, nothing to install, no .NET needed:** the model is inside the exe. Windows 10 and 11, 64-bit.

1. **[Download GreekAIFlow-win-x64.zip](https://github.com/Joji228/GreekAIFlow/releases/latest/download/GreekAIFlow-win-x64.zip)** (or pick a version from [Releases](https://github.com/Joji228/GreekAIFlow/releases)).
2. Unzip it anywhere. In the folder **`GreekAIFlow-<version>`**, run **`GreekAIFlow-<version>.exe`** (a short `README.txt` sits next to it). If Windows says the publisher is unknown (the exe is not signed): **More info → Run anyway**.
3. A short welcome checks your keyboards and shows you around. Then the **ρ** waits in the tray. Just type.

<p align="center"><img src="docs/images/app.png" width="760" alt="The Greek AI Flow window: on/off, words fixed, speed, and a box to try it"></p>

<p align="center"><img src="docs/images/models.png" width="760" alt="The Models page: the model in use, and the other models to download, use or delete"></p>

| | |
|---|---|
| **Double-click the ρ** | The window: settings, models, exceptions, a box to try it |
| **Ctrl+Alt+G**, or **Pause** in the menu | Pause and resume (the ρ turns stone grey). Pick other keys for the shortcut, or turn it off, in Typing. A single click on the ρ does nothing, so it never pauses by accident |
| **Right-click the ρ** | The menu |
| **How sure before fixing** | Careful, Balanced (the tested default) or Eager |
| **Fix Greek spelling and accents** | Optional, off at first. On the Spelling page you can also download the **Epsilon 1.1 Spellcheck** model (15 MB) for better accent and spelling fixes, and switch it on or off |
| **Models** | Switch the model while the app runs, download the others (Large, Small, the older Epsilon 1) or delete them, or keep only the one in use |
| **Exceptions** | Apps where it stays off, such as a game or a password manager (the ρ dims there), and words it never changes |
| **Backspace twice** right after a fix | Puts back what you typed. Turn on *Remember words you undo* in Typing to have that word left alone from then on |

- **Needs** the Greek and the US English keyboards in Windows (Settings › Time & language › Language).
- **Greek or English:** the switch at the bottom of the window's side bar (and on the welcome) changes the window, menu and tips at once. Until you choose, it follows the Windows language.
- **Settings,** the words left alone and the error log are in `%AppData%\GreekAIFlow`. Downloaded models are in `%LocalAppData%\GreekAIFlow\models`; put your own `.gafm` there and it shows up in Models.
- **Updates:** the app looks for a new version when it starts, when the PC wakes from sleep and every day at 10:00. When one is out, a note pops up by the clock and the menu and About show **Update to …**. One click downloads it from this repo's Releases, checks it against the release's SHA-256, puts the new exe next to the old one and restarts into it. Settings, exceptions and "Start with Windows" carry over, and the old exe is removed. The check only reads the latest release from GitHub; nothing about you or your typing is sent.
- **Uninstall:** double-click the ρ → About → **Uninstall**. It deletes the `%AppData%\GreekAIFlow` folder, the downloaded models and the start-with-Windows entry and closes the app; then delete the exe's folder. Run the exe again instead and it starts fresh from the welcome.
- **Not yet:** programs running as administrator are skipped unless the app runs as administrator too.

## Results

Both engines type the same sentences into a simulated text box, key by key, from the same starting keyboard. The test sentences come from Wikipedia and film subtitles, held out from training. There are 2,000 sentences per test.

A sentence counts as right only if every character matches; one wrong word makes the whole sentence wrong.

| Test | Greek AI Flow (Epsilon 1.1, v0.6.2) | Greek AI Flow (Epsilon 1, before v0.6.1) | GreekReFlow |
|---|---|---|---|
| Greek typed on the English keyboard | **99.7%** | 99.6% | 98.7% |
| English typed on the Greek keyboard | **99.7%** | 99.2% | 95.6% |
| Greek and English in one sentence | **79.1%** | 73.9% | 55.2% |
| Greek typed correctly: must stay as typed | **99.9%** | **99.9%** | 99.4% |
| English typed correctly: must stay as typed | **99.9%** | 99.8% | 99.7% |
| Greek with one spelling mistake (spelling fixes on) | **74.0%** | 63.2% | 0.0% |
| Correct Greek: must stay (spelling fixes on) | **98.7%** | 98.3% | 98.6% |
| Greek typed with no accents at all: words given their accents* | **80.9%** | 12.0% | 0.0% |

<sub>Sentences exactly right, dev split, measured with the C# engine that the app uses.

- The words-right figures are in the chart above.
- The "spelling fixes on" rows use Greek Wikipedia sentences.
- \*The no-accents row counts words, not sentences: 500 sentences with every accent removed. Added in v0.6.2, when the app stopped losing track of accents in long unaccented text (it was 19.1% in v0.6.1).
- GreekReFlow has no spelling-fix mode; its spelling-row numbers are its normal behaviour on the same text.
- The test split is kept back for one final measurement.</sub>

**With the Epsilon 1 Spellcheck model (v0.6.3, a download on the Spelling page)**, on the first 500 sentences of each spelling test, against v0.6.2 on the same sentences:

| Test (spelling fixes on) | v0.6.2 | v0.6.3 with Epsilon 1 Spellcheck |
|---|---|---|
| Greek typed with no accents at all: words given their accents | 80.9% | **94.1%** |
| Greek with one spelling mistake | 74.4% | **76.8%** |
| Correct Greek: must stay | 98.2% | **98.6%** |
| Everyday Greek (subtitles): must stay | 97.8% | **98.0%** |

<p align="center"><img src="docs/images/spellcheck-app.png" width="900" alt="Epsilon 1 Spellcheck in the app against v0.6.2 and Epsilon 1"></p>

**v0.6.4** keeps all of this and fixes three small spelling slips found in a night-long audit: a Greek word typed on the Greek keyboard with σ at the end now gets its ς (καλοσ → καλός), cut-off words keep no accent ('κουσε, not 'κουσέ), and δώσ' μου stays as typed. Keyboard fixes are the same as v0.6.2 on all four keyboard tests.

<p align="center"><img src="docs/images/night-audit.png" width="900" alt="Night audit: v0.6.4 against v0.6.3, v0.6.2 and Epsilon 1"></p>

**Long mixed texts.** 10 texts of about 100 words each, typed in one go with the Greek keyboard on. Each mixes Greek with no accents, Greek with a spelling mistake, Greek with English words, and correct Greek. Words left wrong: **22 of 1,056** with the spellcheck model, 43 without it, 56 with the older Epsilon 1. The model fixed 93.6% of the words that needed a fix (85.0% without it), and the words that were already right stay right either way (99.1% vs 99.0%).

<p align="center"><img src="docs/images/hundred-word-texts.png" width="900" alt="10 texts of about 100 words: with and without the spellcheck model"></p>

**v0.6.5: Epsilon 1.1 Spellcheck.** The spellcheck model trained 95 minutes more on Kaggle's GPUs (starting from Epsilon 1 Spellcheck, with a corrected list of words that need no accent). Same size and speed. On the same 500 sentences per test: spelling mistakes fixed 76.8% → **79.2%**, correct Greek left alone 98.6% → **99.2%**, words typed with no accents 94.1% → **94.5%**, words left wrong in the 10 long texts 22 → **19**. It loses 2 sentences of everyday Greek (old spellings it modernises, βοηθήση → βοηθήσει) and 2 of Greek with English. The app replaces the first model by itself for people who downloaded it.

<p align="center"><img src="docs/images/spellcheck-v2.png" width="900" alt="Epsilon 1.1 Spellcheck against Epsilon 1 Spellcheck, no spellcheck model and Epsilon 1"></p>

**What the numbers say**

- **Mixed Greek and English is the biggest win.** A dictionary has to guess one word at a time, while the model reads the whole sentence.
- **Wrong keyboard fixes are at least as good as GreekReFlow's,** with fewer false fixes in both Greek and English.
- **Epsilon 1.1 is better than Epsilon 1 almost everywhere:** mixed text from 73.9% to 79.1%, spelling fixes from 63% to 74%, and fewer false fixes.
- **Spelling fixes are new; GreekReFlow has none.** Epsilon 1.1 catches 74% of the mistakes and leaves 98.7% of correct sentences untouched, level with GreekReFlow's 98.6%. On casual Greek typed without accents they add the accents, which the tests count against them (95.9% left as typed; on the properly written sentences it is 99.2%). Before tuning, they changed about 1 in 11 correct sentences. The margins are set per kind of fix, capitalised words in mid-sentence (probably names) get extra care, and each word is judged once the next word is typed, so pairs like της/τις and τον/των are read in context. Spelling fixes are still off by default.

### Speed and size

| | Greek AI Flow (Epsilon 1.1) | GreekReFlow |
|---|---|---|
| What it needs | Epsilon 1.1, a 13 MB model, inside the exe | 20.6 MB of word lists |
| Time per word, keyboard fix | about 7 ms on average; 99 words in 100 under 25 ms | about 0.02 ms |
| Time per word, spelling check | about 30 ms on average; a check is never allowed more than 60 ms | none (no spelling mode) |
| Time per word, with the spellcheck model | about 24 ms on average on one core (18 ms on two); no check skipped | none |
| Runs on | CPU, plain C#, no extra runtime | CPU, C# |

- The speeds were measured on **one core** of a 2.1 GHz cloud CPU, with the same native build as the app and no AVX2, so they hold for cheap laptops too. Most laptop cores are as fast or faster.
- At about 7 ms per word, the fix lands well before the next key press.
- A spelling check that would take longer than 60 ms is skipped, so typing never waits for it. On that slow core this skips about 1 check in 8, and spelling fixes drop from 75.6% to 66.0% on the 500-sentence check set; Epsilon 1 under the same limit gets 60.4%. On a faster core fewer checks are skipped.
- The **Small** model (download it in Models) is as fast as Epsilon 1 (about 4 ms per word) and still better at mixed text and spelling, for very slow PCs.

## How it works

Rules decide **what a word could be**; the model decides **which reading fits the sentence**.

```
 keys pressed ──► candidate readings ──► model scores each in context ──► retype only if one wins clearly
                  (rules)                (tiny character model)          (margin, guardrails)
```

- **Wrong keyboard language.**
  - Every word has exactly two readings, one per layout: `kalhm;era` and καλημέρα.
  - The model scores both after the words before it.
  - The word is retyped only if the other reading wins by a clear margin.
  - The few unsure words just before it can be fixed together with it.
- **Spelling.**
  - The candidates are every accent position plus one vowel-sound swap.
  - A candidate replaces the word only if it beats it by a wide margin.
  - The choice waits for the next word, which settles cases like της/τις; the last word is checked when you stop typing.
- **Guardrails.** Addresses, passwords, undo and your own list of words to leave alone are plain code.

The model never generates text freely. It only compares a few readings of what you actually typed, so it cannot invent words.

## The models: Epsilon

<img src="docs/images/epsilon.png" width="72" align="right" alt="The Epsilon mark">

**Epsilon** is the line of models made for Greek AI Flow: small enough to run on any CPU as you type.

| Model | In the app | Size | Mixed text | Spelling fixed | Keyboard fix, per word |
|---|---|---|---|---|---|
| **Epsilon 1.1** | built in (from v0.6.1) | 3.3M parameters, 13 MB | **80.8%** | 75.6% | 7.2 ms |
| Epsilon 1.1 Large | download in Models | 4.9M, 20 MB | 78.8% | **78.8%** | 12.1 ms |
| Epsilon 1.1 Small | download in Models | 1.9M, 8 MB | 77.0% | 75.2% | 4.2 ms |
| Epsilon 1 | download in Models (built in until v0.6.0) | 1.9M, 8 MB | 73.6% | 63.2% | 4.2 ms |
| Epsilon 1.1 Spellcheck | download on the Spelling page (from v0.6.5; Epsilon 1 Spellcheck in v0.6.3–0.6.4); used next to the model above, for spelling only | 3.7M, 15 MB | – | 79.2%, and 94.5% of words typed with no accents | about 24 ms (spelling, per word) |
| Epsilon 1 Big | not in the app (too slow); published on Kaggle Models | 19M, 77 MB | 81.4% | 80.6% | about 40 ms |

<sub>The same 500 held-out sentences per test for every model, in the app's own engine. Speed: average time per word on one core of a 2.1 GHz cloud CPU, with the same native build as the app.</sub>

- **Epsilon 1.1** learned from **Epsilon 1 Big**, a 19M-parameter teacher trained on Kaggle's free GPUs. A small model copies the big one's predictions as well as the text itself (this is called distillation), so it gets much of the big model's skill at a fraction of its cost.
- Three sizes learned this way, 1,500M characters each, on Kaggle's GPUs. The middle one (2 layers of 512) is the best on mixed text and stays fast, so it is the app's model. The others can be downloaded in the app to compare.
- All of them are character-level recurrent networks (GRU) with the same 184 characters (Greek with all accents, Latin, digits, punctuation).

### Epsilon 1

| | |
|---|---|
| Name | Epsilon 1 |
| Type | character-level recurrent network (2-layer GRU), Greek and English in one model |
| Size | 1,915,576 parameters; 7.7 MB as 32-bit floats |
| Characters | 184 (Greek with all accents, Latin, digits, punctuation) |
| Training text | 300M characters: Greek subtitles 30%, Greek Wikipedia 25%, English subtitles 25%, English Wikipedia 20% |
| Training | 100M characters seen, 114 minutes on 4 CPU cores, no GPU; then fine-tuned on 30M more characters with fewer unaccented lines (39 minutes) |
| Held-out score | 1.91 bits per character |

![Training progress](docs/images/training.png)

**Training data choices**

- 8% of the Greek training text had its accents removed and 2% was in capitals, so that casual typing does not surprise the model.
- The fine-tune lowered the unaccented share to 2%: the model had learned to accept missing accents too easily, and spelling fixes went from 60% to 63% with keyboard fixes unchanged.
- Training, tuning and test text are split by a hash of the source line, so no test sentence is ever seen in training.

## Build and run it yourself

**Requirements**
- .NET SDK 10.
- Python 3 with `torch`, `numpy`, `matplotlib` and `mwparserfromhell`.
- Disk space for about 2.5 GB of downloaded text.

1. Get the text. The downloads go to `data/raw/`:
   - `https://dumps.wikimedia.org/elwiki/latest/elwiki-latest-pages-articles.xml.bz2`
   - `https://dumps.wikimedia.org/enwiki/latest/enwiki-latest-pages-articles1.xml-p1p41242.bz2`
   - `https://object.pouta.csc.fi/OPUS-OpenSubtitles/v2018/moses/el-en.txt.zip`

   Then extract the text:
   ```bash
   python3 tools/extract_wiki.py data/raw/elwiki-latest-pages-articles.xml.bz2 data/text/wiki_el.txt
   ```
   ```bash
   python3 tools/extract_wiki.py data/raw/enwiki-latest-pages-articles1.xml-p1p41242.bz2 data/text/wiki_en.txt 250000000
   ```
   ```bash
   python3 tools/extract_subs.py data/raw/el-en.txt.zip OpenSubtitles.el-en.el data/text/subs_el.txt 150000000
   ```
   ```bash
   python3 tools/extract_subs.py data/raw/el-en.txt.zip OpenSubtitles.el-en.en data/text/subs_en.txt 150000000
   ```

2. Build the test sets and the training data:
   ```bash
   python3 -m gaf.data 2000
   ```
   ```bash
   python3 -m gaf.prepare 300
   ```

3. Train. This takes about 2 hours on 4 CPU cores. Add `--resume` to continue after an interruption.
   ```bash
   python3 -m gaf.train gru384 --hidden 384 --layers 2 --chars 100 --eval_every 500
   ```

4. Export the model for C# and run the C# engine on the tests:
   ```bash
   python3 -m gaf.export runs/gru384/model.pt data/gru384.gafm
   ```
   ```bash
   dotnet run -c Release --project bench/GreekAIFlowBench -- data/gru384.gafm data/sets/dev_mixed.jsonl > data/results/cs_mixed.jsonl
   ```
   ```bash
   python3 -m gaf.score dev data/results/cs_mixed.jsonl
   ```

5. Compare with GreekReFlow. This needs a checkout of GreekReFlow next to this repository; see `bench/GreekReFlowBench`.
   ```bash
   python3 -m gaf.compare dev --ai data/results/AI.jsonl --ref data/results/greekreflow_dev.jsonl --out results.png
   ```

6. Bigger models train on Kaggle's free GPUs. `tools/kaggle/` has the notebook scripts for Epsilon 1 Big and Epsilon 1.1, and `kg.py`, a small wrapper around the Kaggle command line.

To run the tests:

```bash
python3 -m pytest -q tests
```
```bash
dotnet test -c Release tests/GreekAIFlow.Tests
```

[docs/DEVELOPMENT.md](docs/DEVELOPMENT.md) has the full notes: every setting, every result so far, and known problems.

## Repository layout

| Path | What is there |
|---|---|
| `src/GreekAIFlow.Core/` | The C# engine: model inference, keyboard layouts, keyboard fix, spelling, guardrails, and the key handling the app uses |
| `src/GreekAIFlow.App/` | The Windows tray app, in plain Win32 compiled to native code: keyboard hook, sending fixes, switching the keyboard, tray menu |
| `models/` | The app's models as `.gafm` files for C#: `epsilon-1.1.gafm` (built into the app), `epsilon-1.1-large.gafm`, `epsilon-1.1-small.gafm`, and Epsilon 1 as `gru384.gafm` / `gru384.pt` (`gru384` is its training-run name). Also the models' licence |
| `.github/workflows/` | Builds and tests the Windows app on every push |
| `gaf/` | Python: data, training, the reference engine, evaluation, charts |
| `tools/` | Text extraction from Wikipedia and OpenSubtitles, the icon, and `kaggle/` for GPU training |
| `bench/` | Runners that put Greek AI Flow and GreekReFlow through the same tests |
| `tests/` | Python and C# tests, including a check that C# and Python give the same scores |
| `docs/` | Development notes and the charts in this README |

The downloaded text and training data are not in the repository; the steps above rebuild them.

## Roadmap

- [x] Test sets and the GreekReFlow baseline
- [x] Train Epsilon 1; beat GreekReFlow on keyboard fixes and mixed text
- [x] C# engine: keyboard fix, auto-switch, undo, swap, spelling, guardrails
- [x] Tune spelling fixes: a margin per kind of fix, extra care with names
- [x] Spelling fixes that wait for the next word
- [x] Fine-tune with fewer unaccented sentences
- [x] Windows tray app preview, built automatically on GitHub
- [x] Updates from inside the app
- [x] A time limit on spelling checks, so typing never waits
- [ ] Test the app on real Windows machines
- [ ] Smaller model file (16-bit or 8-bit weights)
- [x] Epsilon 1 Big: a 19M teacher model trained on Kaggle's GPUs
- [x] Epsilon 1.1: a small app model taught by Epsilon 1 Big, for better spelling and mixed text
- [x] Models page: switch, download and delete models in the app
- [x] Epsilon 1 Spellcheck: a separate model just for Greek spelling, downloadable in the app
- [x] Epsilon 1.1 Spellcheck: trained longer, replaces the first one by itself
- [ ] Final head-to-head on the held-out test split

## Design

<img src="docs/images/icon.png" width="64" align="right" alt="">

The look comes from Greek **red-figure pottery**: figures left in the colour of fired clay on a black glaze.

- **The mark** is a **ρ**, for **ροή** ("flow"), drawn from plain geometry: a ring and a stem whose tail sweeps left like a wave. It sits on a black-glaze disc with a clay rim. `tools/make_icon.py` draws it for the exe and the README, and the app draws the same shapes for the tray at the exact size Windows asks for.
- **Colours:** black glaze `#1F1A17`, clay `#E2703A`, cream `#F4E9DA`, stone `#8A817C` for "paused".
- **The tray ρ:** clay when on, stone grey when paused, dimmed in programs where you keep it off.

## License

- **Code:** [GNU General Public License v3.0](LICENSE). You may use, change and share it, and what you share stays open source under the same licence.
- **Models** (Epsilon 1 and the ones after it): [CC BY-SA 4.0](models/LICENSE.md). You may use them with credit, and share changes under the same licence.

## Credits

- The idea comes from [GreekFlow](https://github.com/Tsasa2002/GreekFlow) by Efstathios Tsasakos. Thank you.
- Text from [Wikipedia](https://dumps.wikimedia.org/) (CC BY-SA) and from [OpenSubtitles](https://www.opensubtitles.org/) through [OPUS](https://opus.nlpl.eu/) (P. Lison and J. Tiedemann, 2016, *OpenSubtitles2016: Extracting Large Parallel Corpora from Movie and TV Subtitles*).
