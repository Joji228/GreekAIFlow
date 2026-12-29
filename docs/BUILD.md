# Building Greek AI Flow

How to rebuild the data, train the models and run the tests. For every result so far and the known problems, see [DEVELOPMENT.md](DEVELOPMENT.md).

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

3. Train a small keyboard model (Epsilon 1's size). About 2 hours on 4 CPU cores; add `--resume` to continue after an interruption.
   ```bash
   python3 -m gaf.train gru384 --hidden 384 --layers 2 --chars 100 --eval_every 500
   ```

4. Export the model for C# and run the C# engine on the tests:
   ```bash
   python3 -m gaf.export runs/gru384/model.pt data/gru384.gafm
   ```
   ```bash
   dotnet run -c Release --project tests/GreekAIFlowBench -- data/gru384.gafm data/sets/dev_mixed.jsonl > data/results/cs_mixed.jsonl
   ```
   ```bash
   python3 -m gaf.score dev data/results/cs_mixed.jsonl
   ```

5. Compare with GreekReFlow. This needs a checkout of GreekReFlow next to this repository; see `tests/GreekReFlowBench`.
   ```bash
   python3 -m gaf.compare dev --ai data/results/AI.jsonl --ref data/results/greekreflow_dev.jsonl --out results.png
   ```

6. The shipped models train on Kaggle's free GPUs, with the notebook scripts in `tools/kaggle/` (`kg.py` there wraps the Kaggle command line):
   - `epsilon_1_big.py`, `epsilon_1_1.py`: the keyboard models.
   - `spell_train.py`, `epsilon_spell.py`: Epsilon 1.1 Spellcheck.
   - `greek_web_text.py`, `typo_hunt.py`, `epsilon_2_library.py`: the training text for Epsilon 2.
   - `big_fixer.py` (the teacher), `cc2_spell.py`: Epsilon 2 Spellcheck.

To run the tests:

```bash
python3 -m pytest -q tests
```
```bash
dotnet test -c Release tests/GreekAIFlow.Tests
```

To build the Windows app (on Windows, with the Visual Studio C++ tools, and Rust for the VoiceType tab):

```bash
native\build.cmd
```
```bash
native\voicetype.cmd
```
```bash
dotnet publish src/GreekAIFlow.App -c Release -r win-x64 -o publish
```

`native\build.cmd` compiles the model's two hottest loops for processors with AVX2; the app checks the processor when it starts and runs on older ones too. .NET cannot do this by itself in a build that also has to run without AVX2. Without this step the app still builds, about 1.7 times slower.

[DEVELOPMENT.md](DEVELOPMENT.md) has the full notes: every setting, every result so far, and known problems.

## Repository layout

| Path | What is there |
|---|---|
| `src/GreekAIFlow.Core/` | The C# engine: model inference, keyboard layouts, keyboard fix, spelling, guardrails, and the key handling the app uses |
| `src/GreekAIFlow.App/` | The Windows tray app, in plain Win32 compiled to native code: keyboard hook, sending fixes, switching the keyboard, tray menu |
| `native/` | The model's math for AVX2 processors, in C, linked into the app |
| `models/` | The app's models as `.gafm` files for C#: `epsilon-1.1.gafm` (built into the app), `epsilon-1.1-spellcheck.gafm`, `epsilon-2-spellcheck.gafm` (`gaf/spellnet2.py` runs it in PyTorch), and Epsilon 1 as `gru384.gafm` / `gru384.pt` (`gru384` is its training-run name). `greek-words.gafw`, the typo search's word list (built into the app). Also the models' licence |
| `.github/workflows/` | Builds and tests the Windows app on every push |
| `gaf/` | Python: data, training, the reference engine, evaluation, charts |
| `tools/` | Text extraction from Wikipedia and OpenSubtitles, the icon, and `kaggle/` for GPU training |
| `tests/` | Python and C# tests (including a check that C# and Python give the same scores), the Everyday Test sentences (`everyday.txt`), and the runners that put Greek AI Flow and GreekReFlow through the same tests (`GreekAIFlowBench`, `GreekReFlowBench`) |
| `docs/` | These notes, the development log, release notes and charts |

The downloaded text and training data are not in the repository; the steps above rebuild them.

## Design

<img src="images/icon.png" width="64" align="right" alt="">

The look comes from Greek **red-figure pottery**: figures left in the colour of fired clay on a black glaze.

- **The mark** is a **ρ**, for **ροή** ("flow"), drawn from plain geometry: a ring and a stem whose tail sweeps left like a wave. It sits on a black-glaze disc with a clay rim. `tools/make_icon.py` draws it for the exe and the README, and the app draws the same shapes for the tray at the exact size Windows asks for.
- **Colours:** black glaze `#1F1A17`, clay `#E2703A`, cream `#F4E9DA`, stone `#8A817C` for "paused".
- **The tray ρ:** clay when on, stone grey when paused, dimmed in programs where you keep it off.

## Data credits

- [Wikipedia](https://dumps.wikimedia.org/) text, CC BY-SA.
- [OpenSubtitles](https://www.opensubtitles.org/) through [OPUS](https://opus.nlpl.eu/): P. Lison and J. Tiedemann, 2016, *OpenSubtitles2016: Extracting Large Parallel Corpora from Movie and TV Subtitles*.
- Epsilon 2 Spellcheck also learned from [FineWeb-2](https://huggingface.co/datasets/HuggingFaceFW/fineweb-2) and [FineWeb](https://huggingface.co/datasets/HuggingFaceFW/fineweb) web text (ODC-By 1.0), Greek news ([kpittos/news-articles](https://huggingface.co/datasets/kpittos/news-articles), CC0), public collections of Greek tweets and reviews (minatzana/279k-greek-tweets, nikosfragkis/greek-movies-dataset, nikosfragkis/skroutz-shop-reviews-sentiment-analysis; used for training only) and typing mistakes people fixed on Greek Wikipedia.
