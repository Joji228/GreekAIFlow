# Greek AI Flow: development notes

This file records the project's state, its decisions and how to rebuild everything from a clean machine.
Keep it current: update it whenever a result, setting or plan changes.

## 0. Current work and what to do after a machine restart

A machine restart kills running jobs, but files on disk survive: `data/`, `runs/` and the repository.

**Long jobs** are listed in `runs/jobs.txt`, one per line as `NAME|PATTERN|COMMAND`. Each one can continue where it stopped:
- `gaf.train --resume`
- `gaf.evaluate --resume`
- the C# bench with `--skip`

**Fresh machine.** If the session moves to a new cloud machine, only what is on GitHub comes back.
- The trained model is in the repo: `models/gru384.pt` (weights only) and `models/gru384.gafm` (for C# and the app). Since 2026-12-15 both are the **fine-tuned** gru384 (run `ft2`, see step 4 below); the original is in git history.
  - Copy it with `cp models/gru384.gafm data/gru384.gafm`, or export it again with `python3 -m gaf.export models/gru384.pt data/gru384.gafm`.
- To rebuild `data/`, follow section 4. The test sets come out the same if the Wikipedia dumps have not changed, but `latest` dumps do change over time.
- Results tables are kept in this file.

**After a restart, run:**

```bash
tools/resume_jobs.sh
```

It restarts every unfinished job that is not running, marks finished ones with `runs/jobs/NAME.done`, and sets the commit author.

**Then check:**
- `uptime` (time since the restart)
- `runs/jobs/*.log`
- the line counts of the result files

**State (2026-12-22, afternoon):** **CC2 is two models** (CC2 keyboard + CC2 Spellcheck), trainers written and uploaded to Kaggle, training starts Saturday 26 Dec by a scheduled task: read "CC2 is two models" in section 5.

**State (2026-12-22):** **The search is now in the C# engine and in the app's developer mode** (5d, "Search in the app's engine"): with today's models and no new training, Typo Test (dev) 15.2 → 60.6% fixed, 15.6 ms per word end on one core. It changes a few more correct words than the released app, so it is **not released**. The owner tries it from the Actions build (About → 7 clicks on the version line).

**State (2026-12-21, night Greek time):** **New plan for Epsilon 2** (5d, "Search" and "Plan for Epsilon 2"): a search with the language model fixes typos far better than any trained head so far (80% on the untouched Typo Test), so the CC2 word writer is dropped. Prototype in `gaf/search.py`; not in the app yet, speed in C# not measured. Kaggle GPU time is used up until Saturday 26 Dec 00:00 UTC; then three runs with the existing `cc1.py`.
- **State (2026-12-15, 22:30 Greek time):** **Epsilon 1 Big is training on Kaggle** (notebook version 4, a restart with lower learning rates; see 5b). It should finish by about 08:00 on 16 Dec. Then download the output, compare both candidates on the dev sets against Epsilon 1, and send the owner charts. App changes since v0.5.0 are committed locally and not pushed (ask before pushing; likely v0.6.0): the Exceptions page redesign with an app picker, the "Remember words you undo" switch (off by default), a single tray click now does nothing, and a real updater (below).
- **State (2026-12-17, about 12:30 Greek time):** **Preparing 1.0 (Epsilon 2)**, no GPU used. New training text from Kaggle (`tools/extract_kaggle.py`), Greek text with English words in Latin letters (`tools/make_codeswitch.py`), and a handwritten everyday test (`tests/everyday.txt`): Epsilon 1.1 gets only 78% of those sentences right (work messages 62%), against 99.7% on the official keyboard tests. Plan and numbers in 5d. About 35 minutes of this week's Kaggle GPU time are left, kept for a short check of the next training script.
- **State (2026-12-17, about 11:00 Greek time):** **v0.6.6**: only the About page's credit changes, to GreekFlow by @Tsasa2002 (the handle, as in the README). Same models and engine as v0.6.5. Next: planning for 1.0 (no work started).
- **State (2026-12-17, about 10:45 Greek time):** README rewritten short: a hero animation (`docs/images/hero.svg`, an animated SVG: GitHub puts a play button on GIFs for visitors who ask for less motion) and one chart, v0.6.5 against GreekReFlow (`docs/images/vs-greekreflow.png`, numbers in 6, "v0.6.5 against GreekReFlow"). Build steps, repository layout, design notes and data credits moved to `docs/BUILD.md`; the full results stay here. The README footer is the only credit: the idea from GreekReFlow (Joji228), a fork of GreekFlow (@Tsasa2002).
- **State (2026-12-17, about 10:30 Greek time):** **v0.6.5 released**: Epsilon 1.1 Spellcheck (Kaggle version 2, model A) as the Spelling page's model, file `epsilon-1.1-spellcheck.gafm` from the v0.6.5 release. The first model (`epsilon-1-spellcheck.gafm`, v0.6.3 release) is `Models.OldSpeller`: still loaded where it is the one downloaded, and the app downloads the new one by itself at start (`App.LoadSpeller`), then deletes the old file (`App.SpellerDownloaded`); if that fails the Spelling card shows Update. UI: Home's model tile says when the spellcheck model is in use; the Models page's In use card has a spellcheck line and a link to the Spelling page; Greek model rows shortened ("Μικτό 79% · … · 12 ms/λέξη") so they fit. Release text: `docs/release/WHATS-NEW-0.6.5.md`. Release run 49998642990: tests and the Windows self-test passed; the released `epsilon-1.1-spellcheck.gafm` matches the SHA-256 in `Models.cs`; under Wine, the released code with only the first model downloaded fetched the new one at start and deleted the old file. v0.6.4 (04:30): night-audit fixes.
- **State (2026-12-16, 22:00 Greek time):** **Epsilon 1 Spellcheck trained and tested** (section 5c). Recommended: the 384×2 model at sure 0.9: on every spelling test it beats v0.6.2 spelling mode (words given their accents 93.7% vs 80.9%), at 18 ms per word. Not in the app yet: next is a C# version and a switch in the app, after the owner agrees.
- **State (2026-12-16, evening):** **v0.6.2 released** (run 49825679641; the release text is the standard one: this session may not edit releases, so the owner can paste `docs/release/WHATS-NEW-0.6.2.md` into it). v0.6.2 = engine rule fixes (whole-sentence keyboard re-check, accents no longer stop after an unaccented word) and a layout audit (pages scroll; Home tiles, Models rows and About fit long Greek text). Same Epsilon 1.1 model, no retraining. See "Engine fixes for v0.6.2" in section 6. The model download links in `Models.cs` stay on the v0.6.1 release, which keeps the four `.gafm` files.
- **State (2026-12-16, afternoon):** Epsilon 1.1 = the 512×2 student, built into the app from v0.6.1. The app has a **Models page** (step 5, "Models"). v0.6.0 had a version bug (it called itself 0.5.0 and kept offering 0.6.0); fixed in 0.6.1 by reading the version from the project file. **v0.6.1 released on 16 Dec** (Epsilon 1.1 built in, Models page; the release also carries the four `.gafm` files, which the in-app downloads use, so keep that release).
- **Windows app:** v0.6.0 was released on 16 Dec 2026: updater, new Exceptions page, undo memory switch, no single-click pause, 60 ms spelling limit. Release it by running the workflow with the `release` input (tag pushes are refused from the cloud session). Before it, v0.5.0 (15 Dec): uninstall, versioned package and badge, Greek/English switch, custom pause shortcut, Epsilon 1 name (step 5 below). Before it: v0.4.0, the settings and welcome window. Push and release only when the owner says so. Earlier: a native 9.4 MB exe (`src/GreekAIFlow.App`, logic in `src/GreekAIFlow.Core/InputPipeline.cs`). GitHub Actions builds and self-tests it (`.github/workflows/windows.yml`) and publishes releases on `v*` tags. The owner tests it on Windows 10 next. Greeklish was dropped on 16 Dec (owner's choice); the app does keyboard fixes and spelling.
- **Fine-tuned model is the default** (step 4 below).

Earlier the same day:
- **C# check of decide-now spelling:** identical to Python on all 6,000 dev spelling sentences (spell_fix 57.25%, spell_ok 98.10%, el_ok 98.35%). That run used an older, unpruned build under full CPU load: 41 ms per word end, so ignore its speed.
- **"Spelling one word later" is the default** in both engines (`spell_later` / `SpellLater` on, `spell_letters` 9). `docs/images/results.png` and the README show its numbers. Use `--spell_now` in `gaf.evaluate` or the C# test runner for the old behaviour.
- **C# with the new default:** identical to Python on the first 100 spell_fix and 100 spell_ok sentences. 17 ms per word end on average, 165 ms at worst, with the CPU free. The 4 C# tests pass.

**On a new machine,** in order. Each step was checked on the old machine.

1. Install everything and check it:
   ```bash
   tools/setup.sh
   ```
   This installs .NET SDK 10, PyTorch and the other Python packages, sets the commit author, clones GreekReFlow into `../joji228/greekreflow` for the benchmark, and runs the tests.
2. Rebuild the data:
   ```bash
   tools/rebuild_data.sh
   ```
   - It downloads about 2.2 GB, extracts the text and builds the test sets and training data, then exports the model to `data/gru384.gafm`.
   - It takes 30–60 minutes and about 7 GB of disk. It is safe to run again if interrupted.
   - The cloud environment already allows `dumps.wikimedia.org` and `object.pouta.csc.fi`.
3. Run the GreekReFlow baseline again on the new test sets; the commands are in section 6. This takes about 2 minutes.
4. Optional: check the C# engine against Python with decide-now spelling (done on the old machine, identical on 6,000 sentences):
   ```bash
   dotnet build -c Release tests/GreekAIFlowBench
   ```
   ```bash
   dotnet tests/GreekAIFlowBench/bin/Release/net10.0/GreekAIFlowBench.dll data/gru384.gafm --spelling --spell_now --spell_letters 8 data/sets/dev_spell_fix.jsonl data/sets/dev_spell_ok.jsonl data/sets/dev_el_ok.jsonl > data/results/cs_tuned_spell.jsonl
   ```
   ```bash
   python3 -m gaf.score dev data/results/cs_tuned_spell.jsonl
   ```
   - It takes about 20 minutes with the batched spelling scorer.
   - The numbers should match Python's: spell_fix 57.25%, spell_ok 98.10%, el_ok 98.35%. If the test sets came out different, run the Python side again too:
     ```bash
     python3 -m gaf.evaluate models/gru384.pt dev --sets spell_fix,spell_ok,el_ok --spelling --spell_now --spell_letters 8 --out tuned_dev_spell_all
     ```

**Next steps,** in order:
1. **Done: speed up C# spelling.**
   - `CharModel.LogProbMany` reads all candidates as a prefix tree, stepping them together with `AdvanceBatch`. Big batches run on up to 4 cores (`CharModel.Threads`).
   - Candidates more than `SpellPrune` (12) nats behind the best partway through the word are dropped. The word as typed is never dropped.
   - Decisions were identical on 300 spell_fix sentences.
   - Speed went from about 88 to about 340 sentences per minute. Per word, it is now 10.2 ms on average and 101 ms at worst.
   - Python does not prune. If the engines ever disagree, compare with `--spell_prune 1000`.
2. **Done, now the default: decide spelling one word later.**
   - **Settings:** `spell_later` in Python and `SpellLater` in C#, on by default, with `spell_letters` 9, the value tuned for this mode. `--spell_now` turns it off in the test runners.
   - **How it works:** a Greek word kept as typed waits. When the next word ends, it is judged with that word as context. If it changes, both words are erased and typed again in one action.
   - **Flush:** `flush()` / `Flush()` judges the waiting word when typing stops. The app must call it on a pause, Enter or focus loss. The test runners call it at the end of each sentence.
   - **Parity:** C# and Python gave identical output on the first 150 sentences each of spell_fix and spell_ok, 300 in all.
   - **Full Python run on the dev spelling sets** (`data/results/later_dev_*.jsonl`, 2,000 each), against decide-now:

     | Set | Later | Now |
     |---|---|---|
     | spell_fix | **60.35%** | 57.25% |
     | spell_ok | **98.15%** | 98.10% |
     | el_ok | 98.20% | **98.35%** |

   - Of the el_ok sentences that differ, most "errors" are modern spellings of old or unaccented text (Ολα → Όλα, Πιό → Πιο, στή → στη). Real new mistakes are few, such as γένν. → γενν. and τις → της.
3. **Greeklish in C# (removed 16 Dec: the owner dropped Greeklish to focus on spelling and mixed Greek/English; the Python `gaf/greeklish.py` stays for its helpers and the old results).**
   - The port was `src/GreekAIFlow.Core/Greeklish.cs` (`GreeklishEngine.Convert(context, word, after)`, removed later with the Greeklish mode). It used the same tables, beam and tie-breaks as Python.
   - It steps the beam with `CharModel.ReadMany`.
   - Its output was identical to Python's on the first 200 dev Greeklish sentences.
   - Speed is about 69 ms per word with the CPU fully loaded by other jobs; measure it again when the CPU is free.
   - Run it with the test runner's `--greeklish` option.
   - To do: an incremental context state, which would avoid re-reading 200 characters per word, and a keystroke-level Greeklish mode for the app.
4. **Done: fine-tune with less unaccented Greek.**
   - Data: `python3 -m gaf.prepare 60 --unaccented 0.02 --caps 0.02 --out ft --keep_vocab --seed 8` (57M characters, `data/train_ft.bin`, `data/dev_ft.bin`).
   - Training: `python3 -m gaf.train ft2 --init models/gru384.pt --data ft --chars 30 --lr 5e-4` (1,831 steps, 39 minutes).
   - Check scores against the start: dev_ft 1.907 bpc (1.923), accent probe 97.00% (96.80%), layout 98.53% (98.33%).
   - Full dev test with the C# engine, `runs/ft_eval.sh`, results in `data/results/ft/` (old model: Python results, which C# matches, plus a C# keyboard re-run):

     | Set | Old | Fine-tuned |
     |---|---|---|
     | el_on_en | 99.60% | 99.60% |
     | en_on_el | 99.15% | 99.20% |
     | mixed | 74.20% | 73.90% |
     | el_ok | 99.90% | 99.85% |
     | en_ok | 99.60% | 99.75% |
     | greeklish | 53.52% | 53.92% |
     | spell_fix | 60.35% | **63.20%** |
     | spell_ok | 98.15% | 98.30% |
     | el_ok, spelling on | 98.20% | 97.80% |

   - Most of the el_ok-with-spelling losses are accents added to unaccented chat text (ηθελα → ήθελα, Εχω → Έχω); about 3 are real mistakes (a name, αγριόχοιρου → αγριόχειρου, Ελίζα-Αννα → Ελίζα-Anna).
   - The original model is kept as `data/gru384_base.gafm` on this machine and in git history.
5. **Windows tray app: preview done, needs real-Windows testing.** The owner chose a **new app shell** (not GreekReFlow's), so the license is the owner's choice; MIT was suggested and is not decided yet (there is no LICENSE file).
   - **Shell (v0.2.0):** plain Win32 through `LibraryImport` (no WinForms), published with Native AOT. It is one exe of 9.4 MB with the model built in as a resource. (Until v0.6.0 a `gru384.gafm` next to the exe overrode the built-in model; from v0.6.1 the Models page does this.)
     - Files: `Win32.cs` (interop; `INPUT` is 40 bytes and `NOTIFYICONDATAW` 976 on x64), `App.cs` (tray, menu, hooks, sending, and what the window reads and changes), `IconArt.cs` (the ρ mark drawn from shapes at any size), `Settings.cs` (`%AppData%\GreekAIFlow\settings.ini`), `Texts.cs` (all texts, Greek if the Windows UI language is Greek), `Program.cs` (single instance, `--open PAGE`, `--selftest REPORT`), and for the window `Gdip.cs` (GDI+ flat API), `Canvas.cs` (drawing in device-independent pixels), `Ui.cs` (window, messages, controls) and `Pages.cs` (the pages and welcome steps).
     - Menu: Open Greek AI Flow (bold: what a double click does), Pause/Turn on (Ctrl+Alt+G), Keep off in <last app typed in>, spelling, Options submenu (switch keyboard, Shift twice, hotkey, start with Windows), Exit. Dark menus via the undocumented uxtheme ordinals 135/136, guarded.
     - **Window (v0.4.0):** double-click the ρ (or start the exe again, or Enter on the tray icon) to open it; a single click still pauses, after the double-click time. Drawn by the app with GDI+ (no UI framework, so the exe stays small): one pass per frame into a back buffer; clickable parts are recorded while drawing (`Hotspot`) and hit-tested after; values ease over a few 15 ms frames (`Anim`). Frameless with its own minimise and close; dark, rounded corners on Windows 11; per-monitor DPI. Tab, Enter/Space and Esc work. The "Try it" box is a real EDIT control placed over a drawn frame; the keyboard hook leaves the window alone except in that box. Side bar numbered with Greek numerals αʹ–στʹ: Home (on/off, words fixed, speed per key, model size, try it), Typing (toggles, "How sure before fixing"), Spelling (toggle, examples checked with the engine; from v0.6.3 also the spellcheck model card; the "accents only" choice was removed in v0.6.3), Exceptions (apps kept off, recent apps, words left alone), The model (facts, how it decides, test bars), About (links, credits, the ρ, settings folder).
     - **New settings:** `sureness` 0/1/2 sets the layout `Margin` to 4.5 / 3.0 / 2.0 (dev split, el_on_en / en_on_el / mixed / el_ok / en_ok: 99.65/99.15/68.90/100.00/99.90; 99.60/99.20/73.90/99.85/99.75; 99.65/98.75/78.35/99.85/99.15). `accents_only` (removed in v0.6.3: the owner wants accents and spelling always) set `SpellLetters` to infinity (dev split, spelling on: spell_fix 28.05%, spell_ok 98.70%, el_ok 98.10%; with letters: 63.20 / 98.30 / 97.80). `fixes_total` counts fixes (an output with backspaces), saved every 25 and on exit.
     - **Uninstall (v0.5.0):** About → Uninstall… → a confirm dialog drawn over the dimmed page → deletes `%AppData%\GreekAIFlow` and the Run entry, sets `App.Uninstalled` (from then on `Settings.Save`, `AddKeptWord` and `Log` write nothing and fixes stay off), shows "removed", and closing the window quits the app. The exe stays; run again, it starts from the welcome. Tested end to end under Wine.
     - **Versioned package (v0.5.0):** the zip keeps the fixed name `GreekAIFlow-win-x64.zip` (so the README's `releases/latest/download/...` link always works) and holds a folder `GreekAIFlow-<version>` with `GreekAIFlow-<version>.exe` and `README.txt` (from `docs/release/README.txt`, `{VERSION}` filled in, UTF-8 with BOM and CRLF for Notepad). The workflow reads the version from the csproj and refuses a release tag that is not `v<version>`. The app compares process names with its own exe name, and on start moves the "start with Windows" entry to the running exe, so updates keep it. The README badge is shields.io's `github/v/release`, so it shows the latest version by itself.
     - **Language switch (v0.5.0):** Ελληνικά | English at the bottom of the side bar and of the welcome's left panel. `language` = `el`, `en`, or empty (follow Windows); `Texts.Use` sets `Texts.Greek`, and every text is a property, so the window, menu, tray tip and the try box's hint change at once.
     - **Pause shortcut (v0.5.0):** Typing → the shortcut row has a key chip left of its switch. Click it (or Enter) and press new keys: `Ui.Record` reads the held modifiers with `GetKeyState` (the state when that key went down; `GetAsyncKeyState` missed Ctrl under Wine), needs Ctrl, Alt or Win unless the key is F1–F24, Pause or Scroll Lock (`Shortcut.Allowed`), and `App.SetHotkey` tries `RegisterHotKey` first, so a combination another app holds is refused with a message and the old one kept. While recording, the old shortcut is unregistered (`HoldHotkey`) so it can be picked again; Esc, a click elsewhere, leaving the page or the window cancels. Saved as `hotkey_keys=<mods>,<vk>` (default `3,71` = Ctrl+Alt+G); the switch still turns it off entirely. Every text that names the keys (`Texts.Key`) follows the setting. Tested under Wine: Ctrl+Shift+K saved as `6,75` and then paused the app; a bare K was refused.
     - **Updater (after v0.5.0, `Updater.cs`):** checks `api.github.com/repos/Joji228/GreekAIFlow/releases/latest` at start (+60 s), on `WM_POWERBROADCAST` resume (+60 s) and daily at 10:00 local (a 30 s `UpdateTimer` compares against `_nextUpdateCheck`). It takes the `GreekAIFlow-win-x64.zip` asset and its `digest` (sha256), and only accepts URLs under `github.com/Joji228/GreekAIFlow/releases/download/`. An automatic check that finds a new version shows a balloon (clicking it opens About and installs); the menu gets "Update to X" and the side bar's version line turns clay. Install: download to `%LocalAppData%\GreekAIFlow\update`, check SHA-256, unzip, copy `GreekAIFlow*.exe` (and README.txt) next to the running exe (or `%LocalAppData%\GreekAIFlow\app` if that folder is not writable), start it with `--updated-from <old exe>`, quit. The new copy waits on the single-instance mutex (20 s, abandoned counts as free), deletes the old exe (only a `GreekAIFlow*.exe`, never itself), `MoveStartupHere` repoints Start with Windows, and a balloon says it updated. Background work returns to the UI thread through `App.OnMain` (a queue plus `WM_APP+3`). Testing: `--update-feed URL` points the check at any JSON (then any download URL is allowed). Tested end to end under Wine with a local feed: 0.5.0 → 0.6.0, old exe removed, README replaced, settings kept.
     - **Models page (v0.6.1, `Models.cs`):** replaces "The model". A drop-down ("In use") switches models while the app runs: the file loads on a worker thread, then `App.UseModel` builds a new `LayoutEngine` and `InputPipeline` on the UI thread and re-applies the settings (words left alone carry over; the speed figure restarts). The list below offers the catalog: **Epsilon 1.1** (built in, `models/epsilon-1.1.gafm` as the resource `epsilon-1.1.gafm`, cannot be deleted), **Epsilon 1.1 Large** (512×3), **Epsilon 1.1 Small** (384×2) and **Epsilon 1** (`gru384.gafm`, saved as `epsilon-1.gafm`). Downloads come from the v0.6.1 release assets (`releases/download/v0.6.1/<file>`), are checked against the SHA-256 written in `Models.Catalog`, test-loaded, then moved into `%LocalAppData%\GreekAIFlow\models`. Any other `.gafm` in that folder is listed as "Your file" (deleting it asks first). "Keep only the one in use" deletes every other downloaded or added model after a confirm. The choice is saved as `model=<file name>` (empty = built in); if the file is missing or broken at start, the built-in model loads. Uninstall also deletes the models folder. The old "a gru384.gafm next to the exe overrides the model" rule is gone. Each release attaches the four `.gafm` files (workflow `files:`). If a model file changes, update its size and SHA-256 in `Models.Catalog`, and keep the URLs pointing at a release that has the files. Tested under Wine: switching, start with a saved choice, typing after a switch, the confirm dialog, a failed download (no network) and the self-test with the new built-in model.
     - **Epsilon (v0.5.0):** the model line is called Epsilon; the shipped model (`gru384`, its training-run name) is **Epsilon 1**. The app's model page title, the home tile and the welcome name it; the README has "The model: Epsilon 1" and Epsilon 2 (bigger, GPU) on the roadmap. File names stay `gru384.*`.
     - **First run:** if `welcomed` is not set, the window opens on four welcome steps (welcome, keyboards found or missing with a link to the language settings, three choices, try it and where to find the ρ). Closing it at any step counts as welcomed.
     - **Screenshots without Windows:** a non-AOT build (`dotnet publish src/GreekAIFlow.App -c Release -r win-x64 --self-contained -p:PublishAot=false -o DIR`) runs under Wine 9 (`apt-get install wine64 xdotool`) in Xvfb. Wine crashes at start with this session's environment variables, so run it with `env -i HOME=/root PATH=/usr/bin:/bin WINEPREFIX=... DISPLAY=$DISPLAY XAUTHORITY=$XAUTHORITY`. Set `HKCU\Software\Wine\Fonts\Replacements` "Segoe UI" = "Noto Sans" and `HKCU\Control Panel\Desktop` LogPixels = 192 for 2x shots; `--open PAGE` opens a page; `xdotool` clicks and types (the hook fixes typing in the Try it box under Wine too). Wine has no Greek keyboard, so the welcome step shows it as missing. With `LANG=el_GR.UTF-8` Wine reports the Greek layout while X still sends Latin keys, so typing demos only make sense in the English run (in the Greek run "hello " counts as a fixed ηελλο, which shows the logic is right).
     - **Brand (v0.3.0), its own look, not GreekReFlow's blue α:** red-figure pottery. Black glaze `#1F1A17`, clay `#E2703A`, cream `#F4E9DA`, stone `#8A817C`. The mark is a geometric **ρ** (ροή, "flow") whose tail sweeps left, on a black disc with a clay rim. `tools/make_icon.py` draws `app.ico`, `docs/images/icon.png` and `docs/images/logo.svg`; `IconArt.cs` draws the same shapes for the tray (on: clay; paused: stone; off in this app: dimmed). Charts use clay for Greek AI Flow and stone grey for GreekReFlow.
     - **Releases:** the README's download button points to `releases/latest/download/GreekAIFlow-win-x64.zip`, so each release must be marked latest (not a pre-release). Publish one by running the workflow by hand with the `release` input (for example `gh workflow run windows.yml -f release=v0.3.0`) or by pushing a `v*` tag.
     - The GitHub build runs `GreekAIFlow.exe --selftest` on Windows: model, engine sentence, icon, keyboard hook and struct sizes. All passed on the first run (model load 27 ms).
     - This session cannot push tags (the git proxy answers 403) or download artifacts (blob storage host not allowed); releases are made by the workflow's `release` input instead.
   - **Design:** a low-level keyboard hook on the UI thread runs every key through `InputPipeline` → `LayoutEngine`.
     - Fixes are sent with `SendInput` (text as Unicode characters), marked with `dwExtraInfo` so the hook skips the app's own input.
     - Keys pressed while sent input is still on its way are swallowed and sent again after it, so a fast typist's next letters do not land inside a fix. If Windows drops sent input (for example, to an elevated window), this gives up after 300 ms.
     - A mouse click or a change of window resets the engine.
     - Shift tapped twice swaps the last word.
     - After a 1.2 s pause in typing, `Flush` judges the last word's spelling.
     - The keyboard is switched with `WM_INPUTLANGCHANGEREQUEST`. For 500 ms after asking, the asked-for language counts as current.
   - **Tests:** `tests/GreekAIFlow.Tests/InputPipelineTests.cs` covers key mapping, holding keys back, Shift twice, off mode, and a whole sentence typed key by key with the trained model.
   - **To do:**
     - Greeklish mode.
     - Testing on real Windows, especially Chrome, Word, Windows Terminal and elevated windows.
     - Whether spelling's worst case (about 165 ms) is safe inside the hook. Windows passes a key on if the hook takes too long.
     - An icon file and an installer, maybe.

## 1. Goal

Greek AI Flow is a rival to [GreekReFlow](https://github.com/Joji228/GreekReFlow). GreekReFlow is a Windows tray app built on dictionaries and rules, a GPLv3 fork of GreekFlow by Efstathios Tsasakos.

Greek AI Flow does the same jobs with a tiny language model that runs locally on the CPU:

1. **Keyboard-language fix.** Words typed with the wrong keyboard (Greek or English) are retyped. The keyboard then switches to the right language. Shift×2 swaps the last word. Backspace×2 undoes a fix.
2. **Greeklish → Greek**, with accents.
3. **Optional spelling and accent fixes** for Greek. These use the same model, so no extra model is needed.

**Rule:** feature parity with GreekReFlow comes first. GreekReFlow is the baseline every result is compared against.

## 2. How it works

**Noisy channel.** Rules propose candidate readings and the model scores each one in its context. A fix happens only when the best candidate beats what was typed by a margin, measured in nats.

**Model.** `CharLM` is a character-level GRU trained on Greek and English together.

| Setting | Value |
|---|---|
| Run name | `gru384` |
| Hidden size | 384 |
| Layers | 2 |
| Vocabulary | 184 characters |
| Parameters | 1,915,576 (about 1.92M) |
| Size as float32 | about 7.7 MB |
| Structure | Embedding → GRU → Linear |

**Keyboard fix**
- Each word has exactly two readings: the US layout and the Windows Greek layout, dead keys included.
- Earlier words in the same run (a "span", at most 4 words) can be fixed retroactively if the separators between them carry across layouts.
- After a fix, the window's keyboard is switched.

**Greeklish**
- A beam search (beam 12) runs over a Latin → Greek options table, guided by the model.
- At most one accent per word, and final σ becomes ς.
- An English word is left as typed if it beats the best Greek reading by `keep_margin` (2 nats).

**Spelling**
- Candidates are every accent placement plus one vowel-sound swap from these groups:
  - {ι, η, υ, ει, οι}
  - {ο, ω}
  - {ε, αι}
- The margin a fix needs depends on its kind; the values are in section 6, "Spelling mode, tuned".
- The decision is `choose` in `gaf/spelling.py` and `Spelling.Choose` in C#, and the two must stay identical.

**Windows Greek layout facts**
- Letters map from `abcdefghijklmnopqrstuvwxyz` to `αβψδεφγηιξκλμνοπ;ρστθωςχυζ`. Upper case is `ΑΒΨΔΕΦΓΗΙΞΚΛΜΝΟΠ:ΡΣΤΘΩ_ΧΥΖ`; on the `w` key, `_` means no character, because Shift+W is a dead key.
- Dead keys:
  - `;` gives tonos (΄).
  - Shift+`;` gives dialytika (¨).
  - Shift+W gives dialytika with tonos (΅).
- A dead key followed by Space shows the accent alone, and the Space types nothing.
- The Greek question mark (;) is on the Q key.

## 3. Repository map

| Path | What it is |
|---|---|
| `gaf/keyboard.py` | Layouts, dead keys, `type_english` / `type_greek`, `keys_for`, `swap`, `render(keys, layout) -> (text, eats_space)` |
| `gaf/greeklish.py` | `strip_accents`. `Person(rng).write(text)` writes realistic Greeklish with per-person habits (30% mixed). |
| `gaf/data.py` | Splits by md5 bucket of the source line (0–1 test, 2–3 dev, 4–99 train). Builds the test sets in `data/sets/`, including the spelling sets. |
| `gaf/score.py` | Per set: sentences exactly right, words right by position, and Greeklish words ignoring accents. Writes `.score.json` with up to 400 misses. |
| `gaf/prepare.py` | Packs the training text into `data/train.bin` and `data/dev.bin` (uint16 ids) and writes `gaf/vocab.json` (committed). |
| `gaf/model.py` | `CharLM`, `Vocab`, `load`, `score(model, vocab, context, candidates)` |
| `gaf/train.py` | Training loop. Writes `runs/NAME/{config.json, log.csv, eval.csv, model.pt, state.pt, stdout.txt}`. Can continue with `--resume`. |
| `gaf/plot.py` | Progress chart: two panels, with bits per character on one and the task checks on the other |
| `gaf/engine.py` | Python reference engine: `Scorer`, `LayoutEngine` (+ spelling), `GreeklishEngine` |
| `gaf/spelling.py` | Spelling candidates and the corrupter used for the spelling test sets |
| `gaf/writer.py` | CC2's word writer: backward reader, GRU decoder with attention and a copy switch, batched beam search |
| `gaf/cc2app.py` | CC2 for the app: `export` (format 2, kind `cc2`), `tiny` (random CC2 + parity data for `WriterHeadTests`), and the Python reference of the C# heads (`scores`, `tagger`, `agree`) |
| `tools/kaggle/cc2.py` | CC2 trainer: trunk + word writer + letter tagger, Big Reader teaches next letters; dev scores for every way of deciding |
| `gaf/cc1app.py` | CC1 for the app: `export` (format 2, 16-bit `.gafm`), `tiny` (random CC1 + parity data for `FixHeadTests`), and the Python reference of the C# fix head (`probs`, `judge`) |
| `gaf/search.py` | Typo and spelling fixes by search with any language model, no dictionary (Python prototype; the C# side is `TypoSearch.cs`) |
| `tools/eval_app.py`, `tools/train_picker.py` | One command each: a model on every test set against the released app; the picker retrained for a model |
| `gaf/picker.py` | Trains the picker that chooses among the search's candidates and writes `src/GreekAIFlow.Core/PickerWeights.cs` (from `GreekAIFlowBench --search_dump`) |
| `gaf/evaluate.py` | Text-box simulator. Runs the engine on a split and writes `data/results/NAME.jsonl` and `.score.json`. |
| `gaf/export.py` | Converts a `.pt` checkpoint to `.gafm` for C# and can write parity cases |
| `gaf/compare.py` | Head-to-head table and chart against GreekReFlow (`docs/images/results.png`) |
| `gaf/spelltune.py` | Offline tuning of spelling mode: record candidate scores once, then search the rules in seconds |
| `tools/resume_jobs.sh`, `tools/clean_jsonl.py` | Restart unfinished long jobs after a machine restart (see section 0) |
| `tools/extract_wiki.py`, `tools/extract_subs.py` | Corpus extraction |
| `src/GreekAIFlow.Core/` | C# engine (net10.0, System.Numerics.Tensors): `CharModel`, `Keyboard`, `Spelling`, `LayoutEngine`, `SpellModel`, `TrunkReader` (trunk states shared by CC1 and CC2), `LetterTagger` (CC1's letter head), `FixHead` (CC1), `WriterHead` (CC2), `TypoSearch` + `PickerWeights` (typo search, developer mode), `Gafm` (model files) |
| `tests/` | Python tests (pytest) and C# tests (xunit), including Python/C# parity on a small model in `tests/GreekAIFlow.Tests/data/`; the Everyday Test (`everyday.txt`); the benchmark runners `GreekAIFlowBench` and `GreekReFlowBench` (moved from `bench/` on 17 Dec) |
| `tests/GreekReFlowBench/` | Runs GreekReFlow on the same test sets. Needs a GreekReFlow checkout at `../joji228/greekreflow` relative to this repo's parent (see its `.csproj`). GPLv3. |
| `tests/GreekAIFlowBench/` | Runs the C# engine on the test sets and reports ms per word |

### The `.gafm` model file

Fields in order, little-endian:

1. The magic bytes `GAFM`.
2. Version, as int32 (1).
3. Header length, as int32.
4. A UTF-8 JSON header holding the config, the vocab and the list of tensors with their shapes and offsets.
5. The raw float32 data.

### C# engine notes

- **Input projection.** Layer 0's input projection is precomputed per character, because every input is a single character.
- **State.** A `State` holds the hidden vectors after reading all text so far. Scoring a candidate starts from a `Clone`.
- **Batching.** `AdvanceBatch` steps many states at once, for many spellings.
- **Key actions:** `Swallow`, `Backspaces`, `Text`, `PressEnter`, `ReplayKey`, `SwitchTo`, `SendKeyFirst`.
- **Guardrails, so nothing is changed:**
  - Addresses: separators `@ / \ _`, and `. :` inside a word.
  - Passwords: a fresh field ended by Enter or Tab, or a fresh field containing one of `@#$%^&*_+=|\/<>{}[]~`.
- **Parity.** The Python and C# engines match on 220 of 220 cases with the small model.

## 4. Data

Downloads go to `data/raw/`, which git ignores:

- `https://dumps.wikimedia.org/elwiki/latest/elwiki-latest-pages-articles.xml.bz2` (about 640 MB)
- `https://dumps.wikimedia.org/enwiki/latest/enwiki-latest-pages-articles1.xml-p1p41242.bz2` (about 300 MB)
- `https://object.pouta.csc.fi/OPUS-OpenSubtitles/v2018/moses/el-en.txt.zip` (about 1.4 GB)

Extraction to `data/text/`:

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

Notes on the extracted text:
- The Greek Wikipedia extraction was stopped by hand at 1.35 GB (2,252,021 lines) and its partial last line removed. Running it to the end does no harm.
- The `max_chars` limit in `extract_subs.py` counts characters, but the files are larger on disk because Greek letters take 2 bytes each in UTF-8.

Test sets, about 2,000 sentences per set for dev and test (Greeklish 2,500), plus the spelling sets:

```bash
python3 -m gaf.data 2000
```

Training data: 300M characters. Shares: Greek subtitles 30%, Greek Wikipedia 25%, English subtitles 25%, English Wikipedia 20%. Of the Greek text, 8% is written without accents and 2% in upper case.

```bash
python3 -m gaf.prepare 300
```

This gives `data/train.bin` (296.7M characters) and `data/dev.bin` (4.0M characters).

Test sets in `data/sets/{split}_{set}.jsonl`:

| Set | Content |
|---|---|
| `el_on_en` | Greek typed on the English keyboard |
| `en_on_el` | English typed on the Greek keyboard |
| `mixed` | Both languages in one sentence |
| `el_ok`, `en_ok` | Typed correctly: nothing may change |
| `greeklish` | Greeklish from simulated writers |
| `spell_fix` | Greek with one spelling or accent error per sentence (field `typed`) |
| `spell_ok` | Correct Greek Wikipedia text: nothing may change with spelling mode on |

## 5. Training

Settings:
- PyTorch on the CPU, 4 threads.
- AdamW: lr 2e-3, weight decay 0.01.
- Warmup 300 steps, then cosine decay down to 10%.
- Batch 64 × 256 characters, gradient clipping at 1.0.
- 6,103 steps, which is 100M characters.
- Evaluation every 500 steps:
  - dev bits per character;
  - layout probe: does the real word beat its swapped reading? (1,500 cases)
  - accent probe: does the accented word beat its unaccented form? (1,500 cases)
- `model.pt` keeps the best checkpoint by dev bits per character. `state.pt` holds the latest weights and optimizer state, for resuming.

```bash
setsid nohup python3 -m gaf.train gru384 --hidden 384 --layers 2 --chars 100 --eval_every 500 > runs/gru384/stdout.txt 2>&1 < /dev/null &
```
```bash
python3 -m gaf.plot gru384 runs/gru384/progress.png
```

Resume after an interruption. This reads the settings from `config.json` and uses `state.pt`, or `model.pt` if there is no `state.pt`:

```bash
setsid nohup python3 -m gaf.train gru384 --resume >> runs/gru384/stdout.txt 2>&1 < /dev/null &
```

**History**
- The first run stopped at step about 3,600 because the machine restarted. That version saved only the best weights.
- It was resumed from the step-3,500 weights with a fresh optimizer and a 100-step learning-rate ramp.
- `state.pt` has been saved at every evaluation since then.

Progress of `gru384`:

| Step | dev bits/char | Layout probe | Accent probe |
|---|---|---|---|
| 500 | 2.3923 | 97.73% | 90.87% |
| 1000 | 2.1913 | 98.00% | 94.67% |
| 1500 | 2.1185 | 98.27% | 94.93% |
| 2000 | 2.0766 | 98.07% | 95.00% |
| 2500 | 2.0433 | 98.40% | 95.27% |
| 3000 | 2.0195 | 98.33% | 96.07% |
| 3500 | 1.9923 | 98.60% | 95.33% |

### 5b. Training on Kaggle: Epsilon 1 Big (from 2026-12-15)

Names: **Epsilon** is the model line. **Epsilon 1** = `gru384`, the shipped app model. **Epsilon 1 Big** = the teacher trained on Kaggle's GPUs. Its student for the app is **Epsilon 1.1**, or **Epsilon 2** if it is a big jump (the owner's naming).

**Access**
- Cloud environment **GreekAIFlow** (personal, for this repository). Hosts: `www.kaggle.com`, `kaggle.com`, `www.kaggleusercontent.com` (notebook outputs), plus the data hosts.
- The Kaggle API token is a network secret on that environment, for `www.kaggle.com` and `api.kaggle.com` (Authorization: Bearer). Nothing is in files or variables. Never ask for the key in chat.
- `tools/kaggle/kg.py` runs the kaggle CLI (`pip install kaggle six`). The proxy fills in the token header, but the CLI first checks the token by sending it in a request body, which the proxy cannot fill. The wrapper skips that check and takes the account name from `KAGGLE_USER`.
  - The owner's Kaggle username is not written in this public repository. `kg.py datasets list --mine` shows it in the dataset refs.
- The account is phone-verified: 2× Tesla T4.

**On Kaggle (all private)**
- Dataset `greek-ai-flow-training-text` (**deleted 20 Dec**: unused since the Epsilon 2 Library; rebuild it from `greek-ai-flow-text` with the command below if ever needed): `train_big.bin` (1,090.5M characters, 2.2 GB) and `dev_big.bin`, plus an old copy of the code.
  - Built with `python3 -m gaf.prepare 1200 --unaccented 0.02 --caps 0.02 --out big --keep_vocab --extra`.
  - `--extra` adds `data/text/subs_{el,en}_b.txt`, made by `tools/extract_subs.py ... 12` (offset 12: other subtitle runs). Lines that hold a dev or test sentence are dropped: 17,604 Greek and 61,013 English.
  - It stays private: the subtitle text is not ours to republish. Wikipedia alone would be fine.
- Dataset `greek-ai-flow-code`: `code/gaf` and `code/data/sets/dev_*.jsonl`. Re-upload it with `kg.py datasets version -p DIR -m MSG --dir-mode zip` when `gaf/` changes, so the 2 GB never needs re-uploading.
- Notebook **Epsilon 1 Big** (`epsilon-1-big`), made from `tools/kaggle/epsilon_1_big.py`. Fill in `CHARS_1024` and `CHARS_768`, then add a `kernel-metadata.json` with:
  - `enable_gpu` true, `machine_shape` "NvidiaTeslaT4"
  - both datasets as `dataset_sources`
  - from the second session on, its own slug in `kernel_sources`, so a run resumes from the last output.
  - It trains one candidate per GPU, `eps1big-1024x3` (19.3M parameters) and `eps1big-768x3` (10.9M), batch 128 × 256, and stops itself after `MINUTES` (680).
- Commands:
  - `kg.py kernels push -p DIR`
  - `kg.py kernels status USER/epsilon-1-big`
  - `kg.py kernels output USER/epsilon-1-big -p OUT`: gives `runs/<name>/{log,eval}.csv`, `model.pt`, `state.pt` and `<name>.out`.

**Runs**
- Speed test 2 (8 minutes): 1024×3 ran at 108k characters a second (dev 1.976 bpc at step 1,498); 768×3 at 162k (dev 1.957 at step 2,212). These dev numbers are on `dev_big`, so they don't compare directly with Epsilon 1's 1.91.
- **Version 3, started 21:52 on 15 Dec (replaced):** 1024×3 on 3,600M characters (about 3.3 passes over the data, about 9.5 h) and 768×3 on 4,000M (about 3.7 passes, about 7 h). Both stop by `MINUTES` 680 at the latest.
  - It went wrong: at learning rate 2e-3, dev bpc bottomed out at about step 2,000–3,000 (768×3: 1.956) and then rose every eval (2.112 by step 9,000; 1024×3: 2.139 by step 5,000). For scale, Epsilon 1 scores 1.928 on `dev_big`, with layout 98.5% and accent 97.0% on the same probes.
- **Version 4, started 22:24 on 15 Dec:** the same, with lr 6e-4 (1024×3) and 8e-4 (768×3) and `--warmup 2000`. 768×3 should end about 05:30 and 1024×3 about 08:00; 680 minutes caps both at 09:45.
  - Updates to the owner only at 23:45, 02:00, 05:00 and 08:00 (the last one is a morning summary). After that, nothing until the owner is back.
  - **Standing permission from the owner:** if training goes wrong, restart or fix it without asking. If dev bpc rises again, halve that model's rate and restart.
  - Chart names: Big candidate 1 = 1024×3 (19M) and Big candidate 2 = 768×3 (11M). The better one becomes Epsilon 1 Big. Epsilon 1.1 is the small student trained from it afterwards.
- **After the run (the owner's request, 16 Dec): delete nothing on Kaggle.**
  - Keep both candidates. Each new notebook version replaces the notebook's output, so first copy the output into a private dataset (`eps1big-runs`).
  - Then publish:
    - the winner as a public Kaggle Model, "Epsilon 1 Big", with a model card: data sources with credit, scores, and how to load it;
    - the code dataset and the notebook.
  - Training text: Wikipedia is CC BY-SA, so a Wikipedia-only dataset can be public, with credit and the same licence. The subtitle text (OpenSubtitles via OPUS) is not ours to republish, so `greek-ai-flow-training-text` stays private. The dev/test sets hold subtitle sentences too.
  - Licences, chosen by the owner on 16 Dec: **GPL-3.0 for the code** (`LICENSE`) and **CC BY-SA 4.0 for the models** (`models/LICENSE.md`). Use these on Kaggle too: the model, the code dataset and the Wikipedia dataset are CC BY-SA 4.0 or GPL-3.0 to match.
  - Charts: `tools/kaggle/big_chart.py LOG OUT.png`. It reads the notebook's live log (`kg.py kernels logs -f`) and draws dev bpc, layout and accent against Epsilon 1.

**Lessons**
- Speed test 1 ran both models at the same 11k characters a second. Random reads from Kaggle's input drive were the limit, not the GPU. `train.py` now loads the whole training array into memory on a GPU.
- `train.py` on a GPU uses fp16 autocast with GradScaler, `--minutes` (stop and save), `--runs`, `--data_dir` and `--resume_from` (copies a read-only earlier run in before `--resume`).

**Results of Epsilon 1 Big (16 Dec)**
- Final dev: 1024×3 1.593 bpc (109,863 steps, 617 min), 768×3 1.620 (122,070 steps, 434 min). Winner and teacher: 1024×3. Local copy: `runs/kaggle_v4/` (git-ignored); private Kaggle dataset `eps1big-runs` keeps both runs.
- C# engine, first 500 dev sentences per set (sentences exactly right):

  | Set | Epsilon 1 | 768×3 | 1024×3 |
  |---|---|---|---|
  | el_on_en | 100.0% | 99.8% | 100.0% |
  | en_on_el | 99.4% | 99.8% | 99.6% |
  | mixed | 73.6% | **82.0%** | 81.4% |
  | el_ok | 99.8% | 100.0% | 99.8% |
  | en_ok | 99.6% | 99.8% | 99.8% |
  | spell_fix (spelling on) | 63.2% | 79.6% | **80.6%** |
  | spell_ok (spelling on) | 98.4% | 98.4% | 98.6% |

- Speed (JIT, three runs sharing the CPU, so rough): keyboard fix per word 4.0 ms (Epsilon 1), 22.6 ms (768×3), 41.3 ms (1024×3). Too slow for the app, hence the students.
- **Published:** public Kaggle Model "Epsilon 1 Big" (`epsilon-1-big`, instance PyTorch/1024x3, CC BY-SA 4.0) with `.pt`, `.gafm`, `config.json`, `eval.csv` and a model card. The training text stays private (subtitles).

**Epsilon 1.1 (students, from 16 Dec 08:50)**
- Notebook `epsilon-1-1` from `tools/kaggle/epsilon_1_1.py`: 512×3 on GPU 0, 512×2 and 384×2 sharing GPU 1; 1,500M characters each (45,776 steps), teacher 1024×3, `--kd 0.7 --kd_temp 1.0`, cap 400 min. Chart: `python3 tools/kaggle/big_chart.py LOG OUT.png` (student mode when the log names `eps11-*`).
- After 50 minutes all three beat Epsilon 1 on dev bpc; 512×3 was at 1.760.

**Epsilon mark (16 Dec):** the model family has its own sign, separate from the app's ρ: a black-glaze tile with a clay lunate ϵ whose bar points at a cream dot (the next character). `python3 tools/make_epsilon_icon.py` writes `docs/images/epsilon.svg`, `epsilon.png` and `epsilon-banner.png` (used at the top of the Kaggle model page).

**Public Kaggle Model "Epsilon 1.1" (slug `epsilon-1-1`, 16 Dec):** variations PyTorch `default` (512×2), `large` (512×3), `small` (384×2). Each has the `.pt`, the `.gafm`, `config.json` (paths removed), `eval.csv` and `tools/kaggle/epsilon.py`, a standalone PyTorch-only loader with `load`, `score`, `next_chars`, `fix_word` and the keyboard layouts. The card has a quick start with `kagglehub.model_download(".../epsilon-1-1/pyTorch/default")` (tested end to end), the results and the chart `docs/images/epsilon-models.png`. Kaggle refuses to make a public model private, so the public "Epsilon 1 Big" page stays unless the owner chooses to delete it. Notebooks and datasets are all private.

**Epsilon 1.1 chosen: the 512×2 student (16 Dec).** Full dev split (2,000 per set), C# engine, same settings as the Epsilon 1 numbers (`data/results/e11/`, run by `data/results/e11/run.sh`):

| Set | Epsilon 1.1 (512×2) | Epsilon 1 (ft2) | GreekReFlow |
|---|---|---|---|
| el_on_en | 99.50% | 99.60% | 98.70% |
| en_on_el | 99.50% | 99.20% | 95.60% |
| mixed | **79.05%** | 73.90% | 55.15% |
| el_ok | 99.90% | 99.85% | 99.40% |
| en_ok | 99.90% | 99.75% | 99.70% |
| spell_fix (spelling on) | **73.70%** | 63.20% | 0.00% |
| spell_ok (spelling on) | 98.65% | 98.30% | 98.55% |
| el_ok (spelling on) | 97.35% | 97.80% | 99.40% |

One core, AOT build as in the app (no AVX2), 500-sentence sets (`eval/` in the scratchpad), time per word end:

| Model | Keyboard fix: avg / 99% / worst | Spelling (60 ms limit): avg, checks skipped of 6,656 words | spell_fix with the limit |
|---|---|---|---|
| Epsilon 1 (gru384) | 4.17 / 13.9 / 33.5 ms | 19.8 ms, 321 | 60.4% (63.2% without) |
| Small (384×2) | 4.19 / 14.2 / 42.3 ms | 17.4 ms, 115 | 74.2% (75.2% without) |
| **Epsilon 1.1 (512×2)** | 7.16 / 25.0 / 60.3 ms | 30.3 ms, 818 | 66.0% (75.6% without) |
| Large (512×3) | 12.13 / 41.7 / 108.7 ms | 42.6 ms, 1,866 | 42.8% (78.8% without) |

- Even on one slow core with the limit, Epsilon 1.1 fixes more spelling than Epsilon 1. On a faster laptop core fewer checks are skipped. Raising `SpellBudgetMs` (now 60) would recover some, at the cost of short pauses; not changed without the owner.
- On that slow core Small fixes the most spelling with the limit (74.2%), because it is fast enough to skip almost nothing; on a faster core Epsilon 1.1 should catch up. Chart: `docs/charts/speed_one_core.png` (local, from `speed_chart.py` in the scratchpad).
- Small is the fallback for very slow PCs: as fast as Epsilon 1, better at mixed text and spelling, but leaves less correct Greek alone (97.2% spell_ok on 500).

### 5c. Epsilon 1 Spellcheck (from 2026-12-16)

A second, separate model only for Greek spelling. Epsilon 1.1 stays the keyboard model. Today's spelling mode guesses candidate spellings by rule and asks Epsilon 1.1 which one reads best. The spellcheck model reads the typed sentence and says, for each letter, what it should be.

**Design** (`gaf/spellnet.py`)
- A character model that reads the sentence in both directions (bidirectional GRU), so it sees the words after the one it fixes. In the app it would judge a word once the next word is typed, as spelling mode does now.
- For each typed letter it picks one of 46 labels: keep it, delete it, or replace it with a vowel (plain or accented, ϊ ϋ ΐ ΰ) or with ει/οι/αι (also accented and capitalised). Only vowels change, so it fixes accents and the sound-alike vowels (ι η υ ει οι, ο ω, ε αι) and cannot invent other letters.
- `apply(typed, labels)` rebuilds the text; `fix_sentence` and `gaf/spelleval.py` run it word by word as the app would.

**Training data.** The same text as Epsilon 1 Big (`train_big.bin`), but only well-written lines: at least 4 Greek words, at least 70% Greek, and no word that lacks its accent. Each line is spoiled on the fly in one of four ways, and the model learns to undo it:

| Way | Share | What happens to each Greek word |
|---|---|---|
| none | 35% | all accents removed (the usual way people type); 4% get a sound-alike swap |
| some | 20% | accents removed from 20–80% of words; a few swaps and moved accents |
| clean | 20% | left as it is: the model must learn to leave good text alone |
| slips | 25% | accents typed, with a few mistakes: 6% removed, 10% swapped, 4% moved |

- 40% of lines are cut after a random word, because in the app the model sees only one word ahead.
- Checks before the GPU run: spoiling is exactly reversible on 66,501 real lines; the loader gives 176k letters/s with 2 workers; an 8-minute CPU test of a tiny 128×2 model learned (39% of spoiled letters fixed after 545 steps); a full dry run of the notebook passed.

**Kaggle run** (`tools/kaggle/epsilon_spell.py` launches `tools/kaggle/spell_train.py`; notebook `epsilon-1-spellcheck` under `$KAGGLE_USER`, private, 2× T4)
- Two sizes side by side, one per GPU, 215 minutes each: **384×2** (3.74M weights, learning rate 2e-3) and **512×2** (6.56M, 1.5e-3). Batch 256 lines of up to 192 letters, fp16, warmup 1,000 steps, then a cosine down to 10%. A checkpoint and a dev check every 15 minutes.
- Build the notebook file by putting `spellnet.py` and `spell_train.py` into the launcher's `SOURCE`:
  ```bash
  python3 - <<'EOF'
  from pathlib import Path
  launcher = Path("tools/kaggle/epsilon_spell.py").read_text()
  src = Path("gaf/spellnet.py").read_text() + "\n\n# ---------------- tools/kaggle/spell_train.py\n" + Path("tools/kaggle/spell_train.py").read_text()
  Path("kspell").mkdir(exist_ok=True)
  Path("kspell/run.py").write_text(launcher.replace("SOURCE = None", "SOURCE = r'''" + src + "'''"))
  EOF
  ```
  Then add a `kernel-metadata.json` (code_file `run.py`, GPU, machine shape `NvidiaTeslaT4`, dataset `greek-ai-flow-training-text`, no internet) and run `kernels push -p kspell`.
- Dry run anywhere: `SPELL_ROOT=/some/folder` with `input/` and `working/` inside it.
- Started 16 Dec at 15:28 UTC (version 1). **Lesson:** the first 200 steps took 15 minutes, because the first random reads from Kaggle's input disk are slow; once the file sat in memory it ran 10 times faster (about 4 steps per second per GPU). The launcher now reads the whole file once before training.
- Quota: about 3h40m of the 5h55m left that week.

**Evaluation:** `python3 -m gaf.spelleval MODEL.pt [--sure 0.9] [--lookahead 1] [--context 160] SETS... > OUT.jsonl`, then `gaf.score` as usual (and `$S/wordacc.py` for the no-accents set). The trained models are kept out of git in `data/spell/spell-384x2.pt` and `spell-512x2.pt` (Kaggle output of version 1).

**Results (16 Dec, dev split, 2,000 sentences per set, 500 for no accents; each word judged when the next word ends).** Chart: `docs/images/spellcheck-results.png`; training curves: `docs/images/spellcheck-training.png`.

| | Epsilon 1 | Epsilon 1.1, v0.6.2 | Spellcheck 384×2, sure 0.9 | Spellcheck 512×2, sure 0.85 |
|---|---|---|---|---|
| Spelling mistakes fixed (spell_fix) | 63.2% | 73.95% | 77.35% | **79.70%** |
| Correct Greek left alone (spell_ok) | 98.3% | 98.65% | 98.85% | **98.95%** |
| Words given their accents (no_accents) | 12.0% | 80.9% | 93.7% | **94.5%** |
| Everyday Greek left alone (el_ok, spelling on) | 97.8% | **95.90%** | **95.90%** | 95.60% |
| Time per word, one core | 19.8 ms | 30.3 ms | **18.4 ms** | 39.6 ms |

- Final practice-test scores (spoiled dev lines): 384×2 97.89% of wrong letters fixed, 0.095% of right letters changed, 88.8% of lines exactly right; 512×2 97.78%, 0.088%, 89.3%. Both trained 215 minutes (50,493 and 38,598 steps).
- **Recommended: 384×2 at sure 0.9.** It beats today's spelling mode on every test, ties on el_ok, and is faster than both Epsilon models. 512×2 gains about 2 points of spell_fix for twice the time.
- Speed: Python and PyTorch, one thread, one word at a time with 160 letters of context (`$S/spell_speed.py`). 99% of words under 45 ms (384×2) and 91 ms (512×2). Context 64 instead of 160 barely changes it. The spelling-mode times are the C# engine's from section 5b.
- Most el_ok "misses" add accents that subtitle lines lacked (ξερω → ξέρω), which the test counts as changes. Of the other changes, today's spelling mode makes 18 and 384×2 at 0.9 makes 5. Many spell_ok "misses" are real fixes of mistakes in the Wikipedia sentences (απο → από, κατι → κάτι).
- Rules on top of the model (`fix_span`):
  - A capitalised word in mid-sentence needs 0.98 to change letters or move its accent; adding a missing accent uses the normal setting. Without this, names got "fixed" (Στώντον → Στόντον).
  - A word cut short with a period (ending in a consonant other than ς or ν) is an abbreviation and is left alone (επιμ., απογρ.).
  - Never two accents in one word.
  - `NO_ACCENT_NEEDED` now also lists ποιος, ποια, ποιο…, γιος, γιου…, πιω, πιει. **Training bug found:** the well-written filter used the short list, so it threw away correct lines with ποιος and kept the old spelling ποιός, and the model learned to accent them. The rule blocks it now; the next training run uses the full list.
- **Not waiting for the next word** (lookahead 0, 512×2 at 0.85, before the rules): accents almost the same (94.1% vs 94.5% of words), spelling fixes lower (77.05% vs 82.10%). So for the app: accent-only fixes could be made at once, and other changes wait for the next word.
- Settings tried (first 300 per set, 512×2, before the rules): sure 0.5 / 0.7 / 0.85 / 0.95 / 0.99 gave spell_fix 88.7 / 85.3 / 81.0 / 73.3 / 57.7% and spell_ok 95.0 / 96.7 / 98.3 / 98.7 / 98.7%.
- **In the app (v0.6.3):** see "Epsilon 1 Spellcheck in the app" below.

#### Epsilon 1 Spellcheck in the app (v0.6.3)

- **Export:** `python3 -m gaf.spellexport data/spell/spell-384x2.pt models/epsilon-1-spellcheck.gafm [--parity OUT.json]` (GAFM version 1 with `"kind":"spell"` and the label names). The file is in `models/` and attached to the v0.6.3 release; `Models.Speller` downloads it from there and checks its SHA-256.
- **C#:** `src/GreekAIFlow.Core/SpellModel.cs`: `SpellModel` (the bidirectional GRU; the two directions run on two cores when there are two; matches PyTorch to about 1e-6, test `ProbabilitiesMatchThePythonModel`) and `SpellRules` (the same rules as `fix_span`).
- **Engine (`LayoutEngine`, `Speller` set):** when a Greek word ends, a missing accent on a word of two syllables or more is added at once (`AccentNow`, text before the word only); when the next word ends the word is judged again with that word after it (`SpellWithModel`), and the last word when typing pauses (`Flush`). Settings: `SpellSure` 0.9, `SpellNameSure` 0.98, `SpellContextChars` 24 (24 to 160 letters gave the same results; 24 is 15% faster than 32). The "now" check of a word and the later check of the word before it read the same text, so the model runs about once per word end (`SpellModel` keeps the last result).
- **Not spelled:** parts of web and e-mail addresses, words on the "left alone" list, perhaps-passwords (`Word.NoSpell`; before v0.6.3 these were only kept from keyboard fixes, and the spelling fixes could still add accents to them).
- **Bug found and fixed before release:** the engine keeps only the last 8 words; when a word ends and the oldest is dropped, every index moves by one, and the later check read its left text after that move, so from the 9th word of a text on the model saw the word it judged twice ("τις τις οικονομικής") and left it. Fixed by reading the left text first; test `SpellcheckModelKeepsWorkingInLongSentences` (fails on the old code).
- **Keyboard part with the spellcheck model:** before a Greek word is retyped as English, it is also read as the spellcheck model would spell it (`SpellerSpelling`); when that reads better than the English by `RespelledMargin` (3 nats), the word stays Greek, so a misspelled Greek word ("δαιν") is not taken for English ("dain"). Misspelled sentences turned into English: 21 of 500 → 1. First 250 dev sentences: spell_fix 190 → 194, mixed 184 → 184 (margin 0: mixed fell to 181; reading it as a plain max of the two fell to 174, mostly English names such as Nolan, Ferrari read as Greek), en_on_el and el_ok unchanged.
- **App:** the Spelling page has a card for the model: Download (15 MB), then a switch and Delete; setting `spellcheck_model` (on by default, so it is used once downloaded). `App.LoadSpeller` loads it in the background; it is used only with spelling on. The keyboard hook is set again once typing pauses, after a key that took over 200 ms and every minute (`RenewHookWhenIdle`): Windows silently removes a low-level hook that is too slow once.
- **Results in the app's engine (first 500 dev sentences per set, the same for both; chart `docs/images/spellcheck-app.png`):** v0.6.2 → v0.6.3 with the spellcheck model: words typed with no accents fixed 80.9% → 94.1%; spelling mistakes fixed 74.4% → 76.8% (the same as the model alone in Python on these sentences); correct Greek left alone 98.2% → 98.6%; everyday Greek left alone 97.8% → 98.0%.
- **Speed (app build, AOT, no AVX2, one core of a 2.1 GHz server CPU, no-accents text):** 30.7 ms per word end on average at context 24 (99% under 88 ms, worst 141 ms); two cores at context 32: 25.4 ms. v0.6.2 spelling mode: 25.6 ms, but it skips checks over 60 ms (a third of the no-accents words left unfixed on that core).
- **Typing speed (audit; chart `docs/images/typing-speed.png`):** per-key engine times from the native build (`bench --key_times`, 300 sentences, about 29,500 keys) replayed with keys arriving at 40/60/80/100 words per minute, log-normal spread 0.5 (`$S/audit/speed_sim.py`). One core: 4.4 ms average delay per key, 99% under 48 ms, worst 81 ms at every speed; two cores: 3.1 / 36 / 72 ms; v0.6.2: 4.6 / 70 / 94 ms (it skips slow checks). Under 0.25% of keys ever wait for the one before them, even at 100 words per minute. The engine is deterministic, so the fixes are the same at any speed.
- **Hand-made scenarios (audit, `$S/audit/scen.jsonl`):** 15 cases (long text with no accents, an English slip at the start, English on the Greek keyboard, brand names in Greek, times and numbers, gibberish, names, capitals, addresses, short words, mixed work talk, misspellings, already-correct text, Greeklish): 11 of 15 right with the spellcheck model, 5 of 15 with v0.6.2; the same typed one after another as one text. The rest: gibberish typed on the Greek keyboard is read as English, an address typed on the Greek keyboard stays as typed (by design), τις φιλους → τους φίλους is beyond the model's labels, and Greeklish typed on the Greek keyboard stays Greek ("κάνεισ": a kept Greek word is not given a final ς).
- **Long texts (audit):** 250 sentences per set typed as texts of 25 sentences (about 350 words) without starting over gave the same results as one sentence at a time (spell_fix 75.6 vs 76.0%, spell_ok 98.8 vs 98.4%, el_ok 97.2 vs 97.2%, no_accents sentences 64.8 vs 64.4%); words given their accents stay at 92–96% from the 1st to the 25th sentence of a text.

#### Night audit (2026-12-17, v0.6.4)

- **Keyboard tests with spelling on** (first 500 dev sentences per set; Epsilon 1 / v0.6.2 / v0.6.3 / v0.6.4): Greek on the English keyboard 485 / 482 / 482 / 482; English on the Greek keyboard 498 / 499 / 499 / 499; mixed 353 / 385 / 383 / 385; English typed correctly 498 / 499 / 499 / 499. Chart `docs/images/night-audit.png`.
- **The two mixed sentences v0.6.3 lost** were words cut short with an apostrophe ('κουσε, 'φησε for άκουσε, άφησε) given an accent. New rule `SpellRules.Elided` (and `elided` in `gaf/spellnet.py`): a word right after an apostrophe that starts a word gets no spelling fix; σ'αγαπω (apostrophe inside) is still fixed.
- **Final ς:** with spelling on, a Greek word typed on the Greek keyboard and left as Greek now gets ς for a final σ when it ends (`LayoutEngine.FinalSigma`, shared with `Retype`); not before a full stop (σελ.) or an apostrophe (δώσ' μου, which v0.6.3 never touched but the first try at this rule turned into δώς'). Test `FinalSigmaWithSpellingOn`.
- **Spelling sets unchanged:** spell_fix 384, spell_ok 493, no_accents 319 sentences (94.1% of words) as in v0.6.3; el_ok 490 → 491.
- **Hand-made scenarios 2** (`$S/night/scen2.jsonl`, 8 cases): v0.6.4 5 of 8, v0.6.2 0 of 8. Still wrong: "δισ. ευρώ" at the start becomes "dis." (keyboard part), Κιουρι gets no accent (name), ό,τι vs ότι.
- Bench: `--keep w1,w2` puts words on the "left alone" list.
- Most other mixed-set differences between versions are sentences whose reference text itself has spelling mistakes or English names typed in Greek; neither version is right on those.

#### 100-word mixed texts (2026-12-17)

- **Test:** 10 texts of 98–116 words (`$S/t100/make.py`, seed 17): test sentences drawn in turn from dev no_accents, spell_fix, mixed and el_ok (spell_fix, mixed and el_ok from sentence 500 on, so not those of the earlier checks; only sentences starting on the Greek keyboard), each text typed in one go by the bench with the Greek keyboard on and never switched by hand. Scored word by word (`$S/t100/score.py`); 15 words where the test sentence itself lacks an accent are not counted. Not limited in time (`SpellBudgetMs` 0), so the old spelling mode gets its best chance. The texts are not in the repository (the sets include subtitle lines).
- **Results** (Epsilon 1 with spelling on / Epsilon 1.1 with spelling on, no spellcheck model / with Epsilon 1 Spellcheck, v0.6.4 code): words wrong 56 / 43 / **22** of 1,056; words that needed a fix fixed 78.1 / 85.0 / **93.6%** of 233; words already right left alone 99.4 / 99.0 / 99.1% of 823. By sentence kind: no accents 88.4 / 92.2 / **97.8%**, spelling mistake 96.0 / 96.6 / **97.4%**, with English 98.0 / 97.6 / 97.6%, correct everyday Greek 100% for all. Spelling off: 77.5% of words right. Chart `docs/images/hundred-word-texts.png`.
- **Left wrong with the model:** rare names (Αβορίγινες, Λύκαιον, Νάιτ), English words typed while the Greek keyboard was on (Falk, TSS, Tareytons, e-mail), mistakes outside the model's labels (Γροσωμανίδης, Απόλλον, Βρετανη for Βρετανοί). Without the model, two misspelled Greek words also became English (Λυκαιον → Lykaion, Αλβανια → Albania).

#### Kaggle version 2: more training for Epsilon 1 Spellcheck (2026-12-17)

- Both T4s go on training the 384×2 model of version 1 (the app's model) for 95 minutes, at learning rates 5e-4 and 1e-3 (warmup 300 steps, then cosine to 10%), with the corrected `NO_ACCENT_NEEDED` list, so lines with ποιος, γιος... are no longer thrown away. New in `spell_train.py`: `SPELL_INIT` (start from a model's weights) and `SPELL_WARMUP`. Starting model uploaded as the private dataset `$KAGGLE_USER/epsilon-1-spellcheck-start`.
- Pushed 17 Dec at 05:02 UTC; about 4 steps per second per GPU; 23,579 and 23,556 steps; the whole run took 96 minutes of GPU time (about 35 minutes of this week's quota left). Models in `data/spell/spell-384x2-v2-lr5e-4.pt` (A) and `spell-384x2-v2-lr1e-3.pt` (B), kept out of git. Training chart `docs/images/spellcheck-v2-training.png`.
- **Practice check** (3,000 spoiled dev lines; start → A / B): lines fully right 86.6 → 89.3 / 89.5%; right letters changed 0.132 → 0.088 / 0.093%; wrong letters fixed 97.70 → 97.94 / 97.97%.
- **In the app's engine** (first 500 per set, `$S/v2eval/eval.sh`, `compare.py`; today's model → A / B): spell_fix 76.8 → **79.2** / 80.2%; spell_ok 98.6 → **99.2** / 98.2%; el_ok 98.2 → 97.8 / 98.2%; no-accent words 94.1 → 94.5 / 94.4%; mixed 77.0 → 76.6 / 76.6%; 100-word texts, words wrong 22 → 19 / 19. Chart `docs/images/spellcheck-v2.png`.
- A's two el_ok losses are old spellings it modernises (βοηθήση → βοηθήσει, Δώσέ → Δώσε); in mixed it loses μυστικώς → μυστικός and the abbreviation λατιν. → λάτιν. (the abbreviation rule lets words ending in ν through) and gains FIFA. Several of A's spell_ok "gains" are sentences whose reference has a mistake it now leaves alone (τις δεκαετίας).
- **Recommended: A** (the best on correct Greek, 2.4 points more spelling fixes, the same size and speed). Shipped in v0.6.5 as **Epsilon 1.1 Spellcheck** (`models/epsilon-1.1-spellcheck.gafm`, SHA-256 c3fa07bd…); a new file name, because the app counts a model as installed when its file exists.
- **Checks before v0.6.5:** unit tests 16 of 16; hand-made scenarios 11 of 15 (same as before; one more word fixed, σχόλιο) and 5 of 8 (Κιουρί now right); one core, 150 no-accents sentences: 22.7 ms per word end (the first model 22.3); screenshots of every page in both languages with the first model, the new one and none (`$S/ui65/`).

### 5d. Preparing 1.0: Epsilon 2 (from 2026-12-17)

**Goal (owner):** a big step up, not an incremental one, in one model that does keyboard and spelling, fast on a basic laptop CPU. A new big teacher is fine if needed.

**Names for 1.0 (owner's request: every model, run, data set and test has a name).** Use these names everywhere: notebooks, charts, logs, release notes.

| Name | What it is |
|---|---|
| **Epsilon 2 Big** | The new teachers, trained on Kaggle GPUs, never shipped in the app. Two of them: |
| · Epsilon 2 Big Reader | reads text and predicts the next letter (knows which keyboard you meant) |
| · Epsilon 2 Big Fixer | reads the whole sentence and fixes typos (can add, remove and swap letters) |
| **Epsilon 2** | The app model: one small model for keyboard and spelling, taught by Epsilon 2 Big |
| **Epsilon 2 Preview** | The best Epsilon 2 candidate so far, in the 0.9 beta the owner uses every day |
| **Epsilon 1.2** | Safety net: if Epsilon 2 misses its targets, 1.0 ships improved separate models instead |

| Run name | What it is |
|---|---|
| **Dry Run** | A short GPU test of the training script before the weekly quota resets; its model is thrown away |
| **Pilot A1 / Pilot A2** | Dropped (20 Dec): the owner chose one model |
| **Big Reader C1, C2…** / **Big Fixer C1, C2…** | Each Epsilon 2 Big training run (C = candidate) |
| **CC1, CC2…** | Each candidate for Epsilon 2, the one model that does everything (keyboard switching, spellcheck, real typos), so the app runs a single model; the winner becomes Epsilon 2 Preview, then Epsilon 2 |

| Data name | What it is |
|---|---|
| **Agora** | Greek web text from FineWeb-2 (`web_el.txt.gz`) |
| **Kafeneio** | Casual Greek: forum pages, tweets, reviews (`web_forum_el.txt.gz`, `tweets_el.txt`, `reviews_el.txt`) |
| **Mixtape** | Greek sentences with English words in Latin letters (`codeswitch_el.txt`) |
| **Typo Machine** | The code that makes realistic typos for training (missing, extra, swapped and neighbouring-key letters) |
| **Typo Hunt** | Real typos people fixed on Greek Wikipedia (edit history, 1 to 6 January) |
| **Library** | The finished training files every Epsilon 2 run reads (notebook `epsilon-2-library`, see below) |

| Test name | What it is |
|---|---|
| **Keyboard Tests** | The five dev sets: el_on_en, en_on_el, mixed, el_ok, en_ok |
| **Everyday Test** | `tests/everyday.txt`: 145 handwritten sentences, typed from both keyboards |
| **Typo Test** | spell_fix, no_accents, and real typos from Typo Hunt kept out of training |
| **Hands-Off Test** | Correct text must stay untouched (el_ok, en_ok, spell_ok, everyday sentences typed right) |
| **Stopwatch** | Milliseconds per word on one core of a basic laptop CPU |

| Checkpoint | Question |
|---|---|
| **A: One or Two** | Does one model do both jobs as well as two separate ones? (Pilot A1 against Pilot A2) |
| **B: Teacher Check** | Is Epsilon 2 Big clearly better than Epsilon 1 Big and Epsilon 1.1 Spellcheck? |
| **C: Finish Line** | Does Epsilon 2 reach every target? If not, ship Epsilon 1.2 |

**CC1 size test (21 Dec, 05:31 Greek time, two dry runs of 15 + 5 minutes on 2×T4, both teachers on, both resumed fine).** 768×3 (12.10M weights): 82k letters/s; after the run dev mix 2.114 bits per letter, Typo Test 9.5%, spell_fix 41.6%, no accents 88.0% (sure 0.5). 1024×2 (14.45M weights): **98k letters/s**; mix **1.986**, Typo Test 13.1%, spell_fix 51.2%, no accents 91.4%, spell_ok sentences 96.9%. 1024×2 is faster and better at the same time, so it is CC1. **Full run** started 06:04 Greek time as the private notebook `epsilon-2-cc1` (`--hidden 1024 --layers 2 --minutes 470`), about 2.8 billion letters, ending about 14:10. Epsilon 1.1 on the same dev text: mix 1.766.

**Big Reader C1 result (21 Dec, 550 min on 2×T4, compiled, 69,066 steps, 69k letters/s).** Library dev, bits per letter (lower is better), Big Reader C1 / Epsilon 1 Big: all (weighted) **1.281 / 1.630**; Greek Wikipedia 1.168 / 1.451, news 1.090 / 1.542, web 1.175 / 1.614, forums 1.285 / 1.726, subtitles 1.450 / 1.599, tweets 1.515 / 2.083, reviews 1.405 / 1.979, Greek + English words 1.265 / 1.60; English Wikipedia 1.374 / 1.577, subtitles 1.501 / 1.603, web 1.514 / 1.874. Better on every source. Epsilon 1 Big never read web, forum, tweet or review text, which flatters those gaps; Wikipedia and subtitles, which both read, improved too. Still improving slowly at the end (1.285 → 1.281 in the last 4,000 steps). It is CC1's next-letter teacher.

**Big Fixer C1 result (21 Dec, 470 min on 2×T4, 38,247 steps).** Dev, sure 0.5: Typo Test **62.8%** fixed (v0.6.5: 15.2%), 11.9% changed into another wrong word, **0.11%** of correct words changed; spell_fix 78.6% of words (71.2% of sentences); no accents 97.3%; spell_ok sentences 96.3%. At sure 0.9: Typo Test 49.5%, correct words changed 0.04%. **Gate missed** (77.5%): the Typo Test curve was flat for the last two hours (61.9 → 62.8%), partly because the learning rate falls to 10% at the end of the clock schedule. **Correction (same morning):** a training loss of 0.006 does not mean the lessons were learned: it is averaged over every character, and almost all of them are KEEP. Check on the same 650 dev sentences, clean version with one Typo Machine slip of the same kind as the real one (`$S/fixer_synth.py`): **70.5% fixed, against 62.8% for the real typos.** So the lessons explain only about 8 points; the Fixer has not learned the slips well even when they are made the way it was taught. By kind, made-up / real: missing letter 73 / 71%, sound-alike vowel 81 / 68%, accent 81 / 75%, extra letter 77 / 56%, key next to it 62 / 53%, other wrong letter 38 / 26%, two or more slips 31 / 14%, doubled letter 81 / 86%, swapped 74 / 86%. Real misses (`$S/fixer_misses.py`): 25% of typos left as typed, 12% changed into another wrong word; some are fair readings (ατην → στην, ήτα → ήταν, εισήχθε). The Typo Machine already takes its kinds, letters and positions from the Typo Hunt profile (`gaf/typo_profile.json`). Likely causes, to test next: too little fixing signal (typos in 45% of lessons at 3–15% of words, so only a few percent of characters carry a fix), and training time. Decision: it stays CC1's teacher (half of CC1's fix signal is the true label anyway); CC1 goes ahead. For the next round: more fixing signal per lesson (more typo lessons, more typos per line, more real Typo Hunt fixes) and a longer run, tried first by resuming this Fixer for about an hour and comparing its curve. On spell_fix it is below Epsilon 1.1 Spellcheck's 88%, so CC1 must be checked against v0.6.5 set by set before any decision.

**Big Fixer trials A and B (21 Dec, 60 min each on 2×T4, resumed from C1 at step 38,247 with a fresh learning-rate clock: lr 2.5e-4, warmup 300).** A = same lessons as C1 (control); B = more fixing practice (`--shares 0.15,0.60,0.125,0.125 --real_share 0.25 --typo_rate 0.08,0.25`). Dev, sure 0.5, end of run, C1 / A / B: Typo Test 62.8 / 62.9 / **63.2%**, spell_fix 78.6 / 78.6 / 79.7%, no accents 97.3 / 97.4 / 97.3%, spell_ok sentences 96.3 / 96.7 / 95.8%, correct words changed (Typo Test) 0.11 / 0.08 / 0.15%. Both dipped after the learning-rate restart (A 56.2%, B 58.2% at step 39,000) and climbed back to where C1 ended. All gaps are about 1 point, inside the test's noise (650 real typos, about ±2 points). **Verdict:** neither an extra hour nor much more typo practice moves this Fixer; it has hit its ceiling with this recipe (size, inputs and targets), so the next round needs a bigger change, not more of the same. Ideas for Big Fixer C2: the old Epsilon 1.1 Spellcheck as an extra teacher for accents and vowels, many more real Typo Hunt fixes, a loss that weighs fix characters more than KEEP, and a check on the made-up/real gap first. C1 stays CC1's teacher. Chart: `$S/fixer_trials.png`.

**Two passes and Big Fixer C2 options (21 Dec).** Running the Fixer again over its own output (trial B model, dev, sure 0.5): Typo Test 63.1% → **66.2%** fixed, wrong fixes 12.2 → 9.1%, correct words changed 0.15 → 0.18%; a third pass adds 0.2. spell_ok sentences unchanged (95.8%). Lowering sure instead is worse (0.3: 66.0% fixed but 0.58% of correct words changed on spell_ok). So the Fixer's eval now also reports `@0.5x2` (two passes). New options in `tools/kaggle/big_fixer.py`: `--fix_weight W` (characters that need a fix count W times in the loss; 1 = as before) and a fifth lesson share in `--shares` for **spelling slips** made by Epsilon 1.1 Spellcheck's lesson maker (`gaf/spellnet.spoil_word`: sound-alike vowels, accents moved or missing), the kind of slip the spell_fix test has; `Lessons.spelling` in `gaf/lessons.py`. Using the old Spellcheck as a live teacher was dropped: every lesson already has its exact answer, and the Spellcheck is weaker than that answer; what it adds is its kind of lessons. Checked on CPU: 2,000 mixed lessons all turn back into the right line, and a tiny model trains, resumes and evaluates with the new options.

**Big Fixer trial C (21 Dec, 42 min on 2×T4, resumed from C1 like A and B, `--shares 0.15,0.40,0.10,0.10,0.25 --real_share 0.20 --typo_rate 0.05,0.20 --fix_weight 3`, 41,562 steps).** End of run, sure 0.5 / sure 0.7 (trial A at sure 0.5 in brackets): Typo Test 64.8 / 62.5% (62.9), two passes 67.9% at 0.5; spell_fix **88.5 / 86.0%** (78.6), two passes 89.2%; no accents 96.5 / 97.1% (97.4); spell_ok sentences 93.8 / 96.3% (96.7), correct words changed 0.49 / 0.29% (0.26%). At sure 0.7 trial C leaves correct text alone about as well as A does at 0.5, so that is the fair comparison: **spelling slips +7.4 points**, now above v0.6.6 (83.2%) and the 88% plan bar at sure 0.5; typos the same within noise; no accents −0.3. So the spelling-slip lessons work; the extra weight on fixes only makes the Fixer bolder (more fixes and more wrong changes), it does not teach it more about real typos. Still rising when it stopped (Typo Test 61.1 → 64.2 → 64.8%, spell_fix 83.6 → 86.5 → 88.5%). For Big Fixer C2: keep the spelling-slip share, fix weight back to about 1.5, a full 8-hour run from scratch or from C1; the real-typo wall needs something else (to try: many more real Typo Hunt fixes, a bigger model). Chart: `$S/fixer_trial_c.png`.

**CC1 result (21 Dec, 470 min on 2×T4, 27,984 steps, 93k letters/s, 1024×2 GRU trunk + backward fix head).** Library dev mix **1.5505** bits per letter (Epsilon 1.1: 1.766; Big Reader C1: 1.281), still falling slowly at the end. Keyboard tests, dev, 2,000 sentences each, exact sentences, CC1 (Python engine, trunk only) / v0.6.6 (C# engine, Epsilon 1.1): el_on_en 99.40 / 99.65, en_on_el 99.45 / 99.65, **mixed 80.45 / 79.05**, el_ok 99.90 / 99.90, en_ok 99.90 / 99.90 (`data/results/cc1/`). Fixing, dev, sure 0.5, each word decided as it is typed, CC1 / v0.6.6 (Epsilon 1.1 + Spellcheck, `$S/b9` bench, same sentences, scored with `big_fixer.score`, `$S/v066_score.py`): Typo Test **53.5 / 15.2%**, spell_fix 75.4 / 83.2% of words, no accents **96.7 / 94.5%**, spell_ok sentences 96.8 / 99.3% (correct words changed 0.27 / 0.05%). At sure 0.9 CC1 leaves 99.6% of spell_ok sentences alone but fixes only 59.3% on spell_fix and 31.7% of typos, so no single threshold clears both. Waiting for the next word or two ("later") adds under 1 point. The CC1 bar of 88% for spell_fix in the plan came from another way of scoring; v0.6.6 scores 83.2% on this one. **Verdict:** CC1 does **not** pass the owner's rule. Better on typos (×3.5), mixed sentences (+1.4), no accents (+2.2) and next-letter guessing; worse on spelling slips (−7.8), on leaving correct sentences alone (−2.5) and, slightly, on whole-sentence wrong keyboard (−0.25 and −0.2 points, 5 and 4 sentences of 2,000). Its typo score is 85% of its teacher's (Big Fixer C1 62.8%), so the teacher is the limit there. For CC2: a better Big Fixer (trial C first, see above), spelling-slip lessons in CC1's own fix head, more weight on leaving correct words alone, and a longer run, since every curve was still rising. Not measured yet: CPU time per word (needs a C# fix head). Chart: `$S/cc1_vs_v066.png`.

**CC1 in the app: developer mode (owner, 21 Dec; v0.6.7).** The owner asked to try CC1 in real typing. `gaf/cc1app.py export model.pt cc1.gafm` writes a `.gafm` **format 2** file (16-bit weights, config `"kind": "cc1"`, 28.9 MB); `Gafm.cs` reads formats 1 and 2. `FixHead.cs` is CC1's fix head in C#: the trunk is an ordinary `CharModel` (so the file is also a keyboard model), the head reads the word window backwards exactly as `gaf/cc1app.py` does, and it implements `ISpeller`, the interface `SpellModel` now shares, so `LayoutEngine.Speller` takes either. It keeps the trunk states of the last text read and reuses the longest end piece found again (at least 12 letters), so it reads about 6 new letters per word end. Parity: `FixHeadTests` (a tiny random CC1, `python3 -m gaf.cc1app tiny`) matches PyTorch within 1e-4, fresh or reused; the 8-bit trunk stays within 0.02. Its own thresholds replace the engine's: `Sure` (default 0.7; the app maps careful/balanced/eager to 0.9/0.7/0.5) and `NameSure` 0.9 for capitalised words. App: click the version line on About **7 times** to switch developer mode on or off (`developer=1` in settings.ini; the cursor does not change over it). In developer mode the Models page lists **CC1** (tag "Developer test"), downloaded from the orphan branch **`dev-models`** (`raw.githubusercontent.com/Joji228/GreekAIFlow/dev-models/cc1.gafm`, SHA-256 checked; kept out of the releases on purpose). While CC1 is in use it is loaded with an **8-bit trunk** and does the keyboard, accents, spelling and typos alone: the Epsilon spellcheck model is unloaded and spelling is forced on. Switching developer mode off while CC1 is in use goes back to the built-in model. Speed, bench (`GreekAIFlowBench cc1.gafm --spelling [--int8]`): 32-bit on one free cloud core, 44.6 ms per word end on average (99% under 124 ms), over the 27 ms budget; on a shared core 8-bit took 32.1 ms against 32-bit's 73.6 ms on the same 40 sentences, with identical output, so about **19 ms** is expected on a free core. **Engine results** (21 Dec, the app's own engine typing word by word, CC1 8-bit, sure 0.7, accent-only 0.35, CC1 / v0.6.6, `$S/final/score.json`, chart `$S/cc1_app_vs_v066.png`): Typo Test fixed **45.7 / 15.2%** (wrong word 12.0 / 4.9%), spell_fix 71.6 / 83.2% (wrong word **12.5 / 0.9%**), no accents **95.2 / 94.5%**, one accent missing in a correct sentence (new `dev_one_accent`: 500 dev_spell_ok sentences with one accented word stripped, built by `big_fixer.load_dev`) **94.2 / 92.6%**, spell_ok sentences 98.4 / 99.3%. Speed on a busy cloud core: 22–25 ms per word end (45 ms on whole sentences without accents), v0.6.6 27 ms on the same machine. **What the engine test found:** CC1 is far less sure of one missing accent among accented words than in a sentence with none ("απο" after "Το βιβλίο ήρθε": 0.63; after "Το βιβλιο ηρθε": 1.0), because its "some accents missing" lessons stripped half the words. The Python dev numbers (all words unaccented) hid this. Hence `FixHead.AccentSure` (accent-only fixes at 0.35: no accents 92.9 → 95.6%, one accent 92.0 → 95.5% on subsets, correct sentences unchanged) and, for C2/CC2, lessons that strip 8–50% of words (mostly few) and a 0.20 share for them. The left context the engine gives (24 characters, cut mid-word) and reusing trunk states made no difference (±1 point). CC1's real weakness in the app is spelling slips: it changes 12.5% of them into another wrong word. **Doubled letters in real use (owner, 21 Dec, v0.6.8):** "δεν πππάει το εέέργο". The engine itself gives "πάει", "έργο"; the app runs the engine inside the low-level keyboard hook, and when a key takes longer than Windows' hook time-out, Windows passes the key on without waiting, so the backspaces of the retyped word then erase the wrong letters. Fix (v0.6.9): `FixHead.BudgetMs` 50 per question and `KeyBudgetMs` 80 per key (`ISpeller.NewKey`, called by `LayoutEngine.Process`/`Flush`); out of time, the word stays as typed and what the trunk read is kept for the next question. And in `App.OnKey`, any key that took over `TooSlowMs` = 150 ms is let through untouched (outputs dropped, pipeline reset). Bench on subsets: worst key 287 → 123–207 ms, about 1 point fewer fixes. The rest of a slow key is the keyboard decision on the 1024×2 trunk, which is 4× the work of Epsilon 1.1's. **Owner's verdict after real typing with v0.6.9 (21 Dec): "pretty much useless"; testing stopped.** CC1 stays available in developer mode for later candidates.

**CC2 design (21 Dec, after the owner's verdict on CC1 and their request for "a huge leap", with reading of the research).**
*Why CC1 failed in real typing.* Its fix head labels every letter on its own (keep, delete, replace, add one after), so a fix of several letters can come out half made ("σπιτια" → "σποίτια"), and it is not sure of a whole word even when it is sure of each letter. Its typo signal was limited by its teacher (Big Fixer C1, 62.8% on the Typo Test), and the trial runs showed that more of the same does not move that teacher.
*What the research says (sources).* Tagging (labels per letter or word, as CC1) is fast and needs less data; writing the word again (sequence to sequence) handles context and several edits in one word better ([survey](https://arxiv.org/pdf/2211.05166), [ACL 2024 Findings](https://aclanthology.org/2024.findings-acl.413.pdf), [LaserTagger](https://arxiv.org/pdf/1909.01187)). Tagging systems gain precision from a bias toward keeping and from a minimum confidence per word ([GECToR](https://arxiv.org/pdf/2005.12592)). Realistic made-up errors matter more than model size ([NeuSpell](https://arxiv.org/pdf/2010.11085): 69.1 → 79.2 from noise made like real errors), and good error makers copy real error statistics ([Correcting the Autocorrect](https://arxiv.org/pdf/2005.01158), [MULTYPO](https://arxiv.org/pdf/2510.09536), [denoising spelling incl. Greek](https://arxiv.org/pdf/2105.05977)). Character-level writers with attention and beam search handle unseen words ([char attention](https://arxiv.org/pdf/1603.09727)), and a copy switch (pointer-generator) keeps rare letters and digits as typed. Greek writers' own mistakes are mostly endings (λύση/λύσει, της/τις, -ται/-τε), stress and stem vowels ([Korre & Pavlopoulos, LREC 2022](https://aclanthology.org/2022.lrec-1.532/), [Greek spelling](https://ejournals.epublishing.ekt.gr/index.php/psychology/article/view/23696)). On-device grammar correction runs an encoder plus a small decoder in about 20 ms ([Gboard](https://research.google/blog/grammar-correction-as-you-type-on-pixel-6/)).
*The model.* Still one model and no word list. **Trunk:** CC1's 1024×2 GRU, continued (it is also the keyboard model). **Word writer** (`gaf/writer.py`, new): when a word ends, a backward GRU (1024 → 256) reads the trunk's states over the character before the word, the word and the character after it; a GRU decoder (256) then writes the word letter by letter with attention over those places and a **copy switch** that can copy a typed letter instead of writing one from the alphabet (without it the writer turned "1998" into "1919"); beam search of 4 words. The writer scores whole words, so a fix is a whole word or nothing. **Letter tagger:** CC1's head (backward GRU 256 + keep/delete/replace/add labels), continued from CC1's weights and taught the true labels. **Deciding:** the word is changed when the tagger's word is the writer's best other word and the writer finds it at least e^-2 as likely as the typed word ("agree m-2"), or when the tagger alone is at least 90% sure of the whole word. Two judges that work differently rarely make the same mistake.
*The lessons* (`gaf/lessons.py`): as CC1's, plus `make_words` (each typed word with its true right word, so the writer learns whole words; several missing letters included) and `more_slips` in the spelling lessons: an ending swapped for a sound-alike (`ending_slip`: λύση→λύσει, της→τις, γράφω→γράφο, έρχεται→έρχετε, και→κε) in 4–15% of Greek words, and a double consonant made single in 10–40% of the words that have one. Big Fixer is no longer a teacher (it was the typo ceiling); Big Reader still teaches the next letters. Loss: next letters (30% true text, 70% Big Reader), the writer's words (words that need a fix count twice), and the tagger's labels.
*CPU trial (21 Dec, frozen CC1 trunk, both heads trained 200 minutes on this computer's CPU, 200 dev sentences per set, `$S/ww/`).* With the same short training a fresh tagger and the writer were about level (Typo Test 19–21%; the writer more willing, the tagger more careful), and the agree rule cut wrong fixes to a third. CC1's own tagger (8 GPU hours) with the trial's writer, words fixed / changed into another wrong word: tagger alone, whole word, sure 0.7: Typo Test 32.0 / 1.5%, spell_fix 64.6 / 0.8%, no accents 94.3 / 0.8%; agree m-2: 26.0 / 2.5%, 57.3 / 2.4%, 92.0 / 1.2%, one accent missing 90.0%, spell_ok sentences 99.5%; agree m-2 or tagger alone at 0.9: **28.5 / 3.0%, 62.6 / 2.4%, 94.7 / 1.3%, 92.0%, 99.5%**. These are a frozen trunk and a 3-hour writer: the point was to choose the design and to check the code, not the final scores. **End of the trial** (3,983 steps, 300 dev sentences per set, same sentences for every system, chart `$S/cc2chart/cc2_start.png`), words fixed / changed into another wrong word, v0.6.6 · CC1 as tested in the app · CC2 starting point (agree m-2 or tagger alone at 0.9): Typo Test 17.7 / 3.3 · 48.7 / 11.7 · **30.0 / 3.7**; spell_fix 82.2 / 0.8 · 69.3 / 11.8 · **61.9 / 3.4**; no accents 94.7 · 95.2 · **94.8**; one accent missing 94.7 · 95.0 · **90.7**; correct sentences left alone 98.7 · 98.0 · **99.3%**. The writer alone at margin 2 is poor (Typo Test 14.3 / 6.3%, correct sentences 91.7%): it only works as the second judge. So CC2 starts far more careful than CC1 but still well below v0.6.6 on spelling slips; Saturday's training of trunk, writer and tagger together has to close that gap. The writer from the trial's end is `tools/kaggle/ww_heads.pt` in the code dataset.
*GPU dry runs (21 Dec, notebook `epsilon-2-cc2-dry`, 2×T4).* Writer only: 123k letters/s, so about 3.5 billion letters per 470 minutes; saves and resumes; next-letter mix 1.56. With both heads (version 2, 6 + 3 minutes, writer from the CPU trial's step 2000): **117k letters/s, peak GPU memory 4.7 GiB** of 15, resumes fine; after 6 minutes, 150 dev sentences per set, agree m-2 or tagger alone at 0.9: Typo Test 28.7% (wrong 4.7%), spell_fix 78.5% (3.2%), no accents 94.7%, one accent 93.3%, spell_ok sentences 99.3%. With the memory to spare, the real runs use `--fix_batch 64` (48 before): a third more fixing lessons per step.
*In the app* (`WriterHead.cs`, `LetterTagger.cs`, `TrunkReader.cs`; `gaf/cc2app.py export` writes config `"kind": "cc2"` with the tagger, `agree` and `alone`): the tagger is read first (cheap); the writer runs only for the few words the tagger wants to change. CC2 learnt words as the pieces between spaces, punctuation included ("κόρη,"), so the app asks about the whole piece and takes the answer only if the punctuation around the letters stays as typed: without that, commas were written twice ("κόρη,,"), which changed 6% of correct words. Parity: `WriterHeadTests` (tiny random CC2: typed-word score and beam words within 1e-3, tagger words identical, agree words identical; 8-bit within 0.05 per letter). Engine bench, CC1 trunk + CC1 tagger + trial writer, 60 sentences per set, 8-bit: spell_fix 63.7% fixed / 2.5% wrong, spell_ok sentences 100%, 18–23 ms per word end on a busy core (CC1: 71.2 / 7.5%, 96.7%).
**Old Saturday plan, superseded by "Search" below (it replaced the Big Fixer C2 + CC2-on-cc1.py plan).** After the quota reset (00:00 UTC = 02:00 Greek time): **CC2 run 1**, notebook `epsilon-2-cc2`, `tools/kaggle/cc2.py --init_trunk auto --writer_init auto --minutes 470 --total_minutes 940 --lr 5e-4 --warmup 1000 --fix_batch 64 --eval_every 10000 --dev_limit 600` (inputs: code and typos datasets, kernels `epsilon-2-library`, `epsilon-2-big-reader`, `epsilon-2-cc1`; the writer starts from the CPU trial's, `tools/kaggle/ww_heads.pt` in the code dataset). When it ends (about 8 hours later), **CC2 run 2**, notebook `epsilon-2-cc2b`, the same with `--resume_from auto` and the input kernel `epsilon-2-cc2`: one learning-rate schedule over both runs (940 minutes, about 7 billion letters). Big Fixer C2 is dropped. Then the full comparison with v0.6.6 in the app's engine, set by set.

**Search: fixing typos without training for it (21 Dec, evening).** Instead of a head that writes the correction, the language model spells out the words that may have been meant, at most one slip from what was typed (missing, extra, swapped or wrong-key letter, ο/ω and ι/η/ει, accents), and keeps the one that reads best with the rest of the sentence; capitalised words inside a sentence are left alone and a word changes only past a margin (`gaf/search.py`, Python prototype, slip costs set by hand). With CC1's trunk, dev sets, words fixed: Typo Test **77.5%** (v0.6.6 15.2, CC1 as tested in the app 45.7), spelling slips 78.0% (v0.6.6 82.2), and **86.9%** with v0.6.6's speller used where the search stays quiet; correct words changed 0.57% (v0.6.6 0.05, CC1 0.14). Right word first for 85% of typos and among the first three for 90% (before margin and names rule). Untouched test sets, settings fixed beforehand: typos **79.6%**, spelling slips 77.2%, correct words changed **0.73%**. Epsilon 1.1 (3.3M) as the search model: 71% / 74%. A small picker fitted on half the dev set and judged on the other half: typos 76% at 0.2% correct words changed; with the Big Reader and Big Fixer as extra judges 83% at 0.07% (too slow for the app, typos only). Only the next word instead of the rest of the sentence costs 5-10 points. Searching only the 10% most surprising words keeps 96% of the fixes. **Not known yet:** speed in C#, and how the app applies a fix that arrives after the next word (the keyboard hook passes any key that takes over 150 ms).

**Search in the app's engine (22 Dec).** `TypoSearch.cs`, asked at each word judgement before the spellcheck model, which still runs where the search leaves the word. Keyboard model Epsilon 1.1 (int8). A picker (`PickerWeights.cs`, a 19-input network trained by `gaf/picker.py` on 24,640 words searched in training sentences) replaces the hand-set margin. Settings in the app: only words that surprise the model are searched (gate 11 nats, about one in six), width 24, 12 letters, 10 candidates read with the next word, picker margin 1.0, 80 ms time limit (a key taking over 150 ms passes untouched). Width 24 against 64 loses about 1.5 points and halves the 99th percentile. Dev sets, released app → with the search:

| Set | Words fixed | Correct words changed | Sentences right |
|---|---|---|---|
| Typo Test | 15.2 → 60.6 | 0.09 → 0.11 | 14.9 → 59.1 |
| spell_fix | 82.2 → 85.0 | 0.03 → 0.06 | 78.7 → 82.3 |
| no_accents | 94.7 → 94.7 | 0.14 → 0.21 | 65.3 → 64.7 |
| one_accent | 94.7 → 94.0 | 0.11 → 0.14 | 93.3 → 92.3 |
| spell_ok | | 0.05 → 0.12 | 99.3 → 98.4 |
| el_ok | | 0.63 → 0.90 | 97.0 → 95.0 |
| el_on_en | | 1.48 → 1.65 | 95.3 → 94.3 |
| mixed | | 2.59 → 2.80 | 75.7 → 74.7 |

en_ok and en_on_el are not touched. Speed, one 2.1 GHz core, Typo Test: 15.6 ms per word end on average, 99% under 71 ms, 4 of 1,844 searches given up at the limit (four jobs at once on the same machine are much slower, so time it alone). **The owner's rule is not met yet:** correct words change a little more, one_accent and no_accents are slightly behind. Next: protect rare words and names, train the picker on cleaner sentences (its "correct" words come from Wikipedia, mistakes included), then the Saturday runs' better language model.

**Search with CC1's trunk in C# (22 Dec).** The 1024×2 trunk is fast enough at a narrow setting: width 16, 10 letters, 8 candidates, gate 11, picker margin 0.5 (picker still the one trained on Epsilon 1.1). Typo Test 64.5% fixed (correct words 0.09%), spell_fix 85.6, spell_ok correct words changed 0.16% (released app 0.05), el_ok 0.98% (0.63). Typo Test: 26 ms per word end on average, 99% under 122 ms (four jobs at once). Width 64 gives 99% near 340 ms: too slow. Open: the gap to the prototype's 77.5% (retrain the picker on this trunk's scores, then look at the gate, the width and the names rule).

**Checks before the Saturday runs (22 Dec).** Dry run `epsilon-2-cc1-dry` (run 1's arguments, 3 minutes of training): resumed at step 27984 with a fresh clock, both teachers loaded, 177 steps on 2 GPUs at 92k characters a second (as CC1's run), all dev scores, saved; no errors. Lesson maker on 2,682 lines from the Library's dev samples: every lesson's labels rebuild the right sentence. Library samples (300 lines a source): no repeats, few junk lines; some machine-translated and spam text in the web and forum sources. Real typo pairs: only 16,063 of the 36,906 training pairs have a sentence, and only those are used in lessons; 82% are 1-2 letters, 15% accent or capital only. Possible gain: put the other 20,843 pairs into Library lines.

**Closing the gap before the GPU reset (22 Dec, dev sets, CPU only).**
- *Two rules were too strict.* A word with two accents is now left alone only when the second accent may be right (on the last syllable, with an enclitic or nothing after it); capitalised words mid-sentence are searched with 2.0 more margin instead of skipped.
- *Two pickers, one per model size* (`PickerWeights` under 768 wide, `PickerWeightsBig` from there): scores differ with size, and the big model's picker made Epsilon 1.1 change three times as many correct words. The big one learned from 40,047 searched words (6,000 real Wikipedia typos and 4,000 clean news and subtitle lines with made typos).
- *Results, Typo Test fixed:* Epsilon 1.1 60.6 → **63.8**; CC1 trunk (width 16, picker margin 0.5) 64.5 → **72.0**, spell_fix 87.9. Width 32 alone gave +2 points but is too slow (99% 216 ms). Correct words changed are still above the released app (CC1: spell_ok 0.21% against 0.05, one_accent 0.30 against 0.11), so the owner's rule is not met.
- *Unseen test split* (the rules were chosen looking at dev errors): typos fixed, released app 14.2 → Epsilon 1.1 **64.4**, CC1 **71.2**; correct words changed on clean text 0.08% → 0.17% and 0.19%. The gain holds.
- *CC1 in the app uses the search too (developer mode), with its own fix head, nothing else.* Dev sets: typos fixed 45.7 (CC1 mode before) → 69.7 at picker margin 1.0 (chosen); 0.5 gives 72.3 and changes more correct words (no_accents 0.34% against 0.21%), 2.0 gives 58.8. It still changes more correct words than the released app. A key's searches share 100 ms (`KeyBudgetMs`), so two searches on one key cannot stall typing.
- *Where the other misses went* (CC1, before the two rules): picker kept the typed word 10.6% of all typos, right word never guessed 9.1%, capitalised and skipped 5.8%, changed to a wrong word 5.1%, not searched 4.6%.
- *Lessons use every real typo pair:* those without a sentence are put back into a clean line holding the same word (96% of everyday lines have one).
- *Tools:* `python3 tools/eval_app.py MODEL.gafm` tests a model on every set through the app's engine against the released app; `python3 tools/train_picker.py MODEL.gafm [--big]` retrains the picker for a new model.

**CC2 is two models (owner, 22 Dec, evening; this is the current plan and replaces every single-model plan and run list below).** One model for everything lost on accents and spelling (CC1: spell_fix 71.6 in the app engine with 12.5% turned into another wrong word, today's pair 83.2 and 0.9), so the family stays a pair, each the successor of a part that already works, and each costing about what that part costs today (keyboard ~3.6 ms per word, spellcheck ~5.6, one core here). The bar: at least as good as today's app on every test set.
- **CC2** (keyboard): Epsilon 1.1's shape (512×2), warm start from it, next letters only, distilled from Big Reader C1. `tools/kaggle/cc1.py --lm_only`.
- **CC2 Spellcheck** (accents, spelling, typos): Epsilon 1.1 Spellcheck's shape (2 × 384 both directions), warm start from it, but the answers are the lesson labels (keep / delete / replace, plus add a letter), so it can fix typos; distilled from Big Fixer trial C. `tools/kaggle/cc2_spell.py`.
- **Expected, not measured:** typos 45–55 (today 15; the ~30M-weight Big Fixer got 65), not 75. The search stays out: it does not fit the time budget.
- **Checked on CPU only:** both trainers run. After 600 steps (5 min) the spellcheck already had spell_fix 76, no accents 95 (first 100 sentences of each dev set); multi-GPU and fp16 paths are not tested for these two.
- **Saturday's runs** (inputs: code and typos datasets, `epsilon-2-library`, plus): `epsilon-2-cc2-run1` (with `epsilon-2-big-reader`) `--lm_only --hidden 512 --layers 2 --head 8 --init_trunk auto --minutes 470 --total_minutes 470 --lr 8e-4 --warmup 2000`; `epsilon-2-cc2-spell-run1` (with `epsilon-2-fixer-trial-c`) `--init auto --minutes 470 --total_minutes 470 --lr 1.5e-3 --warmup 1000 --more_slips`; `epsilon-2-cc2-spell-run2` (plus run 1) the same with `--resume_from auto --fresh_clock --lr 5e-4` instead of `--init auto --lr 1.5e-3`. About 6 h stay spare.
- **The app loads the new spellcheck (26 Dec).** `gaf/spellexport.py` exports a `cc2_spell.py` checkpoint (`"edits": true`, two heads); `SpellModel.cs` reads both kinds, frames the text as the trainer does, and keeps the same rules (plus: the result must be Greek letters only). Parity tests with a tiny random model. With a 5-minute CPU practice model the app and `cc2_spell.fix_sentences` agree closely at the same certainty; **`SpellSure` (0.9) must be tuned for the trained model** (`--spell_sure`). The bigger output layer costs about 0.8 ms more per word. Still to do for release: a Models-page entry.
- **26 Dec launch:** both first runs stopped after a minute (starting weights on the CPU copied into the model on the GPU); fixed and restarted about 00:30 UTC.
- **Round one results (26 Dec, in the app's engine, 8-bit).** Kaggle refused output downloads all day (429), so both models came out through a CPU notebook printing them into its log (16-bit weights, checked by SHA-256). **Keyboard** (512×2, `--lm_only`, 74,146 steps, dev mix 1.641 bits per letter vs 1.766): dev, 2,000 sentences each, new / Epsilon 1.1: el_on_en 99.75 / 99.75, en_on_el 99.60 / 99.65, mixed 78.85 / 79.10, el_ok 99.90 / 99.90, en_ok 99.95 / 99.90; same speed. A tie: better next-letter guessing does not show up in switching. **Spellcheck** (70,315 steps), full dev sets, letters at 0.85 and accent-only fixes at 0.5 (`SpellModel.AccentSure`, bench `--spell_accent_sure`), new / v0.6.6: Typo Test 42.8 / 15.2%, spell_fix 83.1 / 83.2%, no accents 95.8 / 94.6%, one accent 94.8 / 92.6%; wrong fixes: typos 2.9 / 4.9%, spelling slips 2.2 / 1.0%; spell_ok sentences changed 15 / 7 of 1,000; about 1 ms more per word. Stricter letters (0.9–0.97) lower the wrong changes little and cost spelling slips. Today's spellcheck plus the new one where it leaves a word alone (bench `--speller2`): spell_fix 83.7%, typos 35.3%, but 18 ms per word (+7.5 ms), over budget. Verdict: does not pass yet (correct sentences changed twice as often). Round two (`--fix_weight 1.0`) targets exactly that.
- **CC2 Spellcheck in developer mode (v0.6.11).** The round-one spellcheck is on the `dev-models` branch as `cc2-spellcheck.gafm` (SHA-256 in `Models.Cc2Speller`). With developer mode on, the Spelling page shows a CC2 Spellcheck card under the spellcheck model: download, a switch, Delete. Switched on (setting `cc2_spell`), it is loaded in place of the spellcheck model (`Models.ActiveSpeller`) with its tested settings: letters at 0.85 (`LayoutSettings.SpellSure`, set when it loads) and accent-only fixes at 0.5 (`SpellModel.AccentSure`). The developer-mode typo search is off while it is on (it was tested without it). The keyboard model does not change. Turning developer mode off goes back to the normal spellcheck.
- **Settings cleanup (0.6.12).** The Spelling page is gone: the Models page now has the keyboard models (one list, with Use / Download / Delete) and Greek spelling (the switch and the spellcheck model). Developer mode has its own page, listed only once unlocked (7 clicks on the About version line, which now flashes and counts the last clicks): a "Developer features" switch (`developer_features`; missing in settings from 0.6.11 or older, it takes the value of `developer`), the test models, the typo search as its own switch (`typo_search`) and a Try it box. A test model in use greys out what it replaces on the Models page, with a note (`BlockedNote`, `GreyOut`): CC2 Spellcheck the spellcheck model, CC1 both sections. A downloaded test model is no longer switched on by itself. Checked under Wine with xdotool (screenshots, video): idle CPU 0.0–0.1% and 130–140 MB, the same as 0.6.11; the engine code did not change.

**Model times in 8-bit (22 Dec, for the Kaggle model page).** 500 dev sentences (100 each of the five keyboard sets), one core of the cloud machine, AOT build, average ms per word end, two rounds: Epsilon 1 2.7, 1.1 Small 2.8, 1.1 4.6, 1.1 Large 8.0, 1 Big 27.5; 1.1 with the spellcheck 9.9 (so the spellcheck adds about 5.3). `docs/images/epsilon-models.png` (shown on the model page) has these.

**Kaggle clean-up (22 Dec, owner-approved).** Deleted: datasets `eps1big-runs`, `eps11-runs`; notebooks `epsilon-1-big`, `epsilon-1-1`, `epsilon-1-spellcheck`, `epsilon-2-big-fixer`, `epsilon-2-cc1`, `epsilon-2-cc1-dry`, `epsilon-2-cc2-dry`, `epsilon-2-cc1-1024x2`, `epsilon-2-cc1-768x3`, `epsilon-2-fixer-trial-a`, `epsilon-2-fixer-trial-b`, `greek-web-text`, `typo-hunt`, and later the same day `epsilon-quick-start` (the public example; owner did not want it). Where older text here names them, they no longer exist. Their score and settings files are in `docs/training-logs/`. Rebuilding the Library now needs `tools/kaggle/greek_web_text.py` run again first. Left: model page `epsilon`, notebooks `epsilon-2-library`, `epsilon-2-big-reader`, `epsilon-2-fixer-trial-c`, datasets `greek-ai-flow-code`, `-typos`, `-text` (the text can go once Epsilon 2 is finished) and the owner's own search-engines dataset.

**Plan for Epsilon 2 (replaces the CC2 word writer and Big Fixer C2).** Parts: (1) one forward GRU language model for wrong-keyboard switching and the search; (2) CC1's small backward tagger for accents and spelling as you type; (3) the search; (4) a tiny picker. Goals on the untouched test sets: typos 80%, spelling slips 87%, correct words changed 0.1% at most, accents and wrong keyboard not below v0.6.6, average under 27 ms per word. These are goals, not results.

Before the reset (CPU only, no quota): (a) the search in the C# engine, timed on one core: this picks the model size (1024×2 or 768×2); (b) slip costs learned from the real typo pairs in `data/typo/`; (c) the picker, trained on many searched examples; (d) wrong-keyboard thresholds for the new model (CC1 was 4-5 sentences in 2,000 behind); (e) the whole thing through the app's engine on every test set, with CC1's trunk.

GPU, from Saturday 26 Dec 00:00 UTC (30 h), no new trainer code, one after another: **run 1** `epsilon-2-cc1-more` = `tools/kaggle/cc1.py --resume_from auto --fresh_clock --minutes 470 --total_minutes 470 --hidden 1024 --layers 2 --lr 5e-4 --warmup 1000 --shares 0.20,0.20,0.15,0.20,0.25 --real_share 0.15 --more_slips` from `epsilon-2-cc1` (its language model was still improving when it stopped); **run 2** `epsilon-2-cc1-more2`, the same from run 1; **run 3** `epsilon-2-small`, a fresh 768×2 with the same lessons (`--minutes 470 --total_minutes 470 --hidden 768 --layers 2`), the faster choice if 1024×2 is too slow. Inputs for all: code and typos datasets, kernels `epsilon-2-library`, `epsilon-2-big-reader`, `epsilon-2-big-fixer`. The lessons lean on accents and spelling, since typos are now the search's job.

**CC1 is too big for the owner's PC (22 Dec, v0.6.10).** The owner's Try it box kept the text exactly as typed with CC1 (speed tile: 32 ms per key, at least twice this cloud core). The app throws away the whole answer of a key over 150 ms (`TooSlowMs`); the bench now does the same with `--too_slow MS`. A k-times slower PC is simulated by dividing every time limit by k. At k=2.2 the owner's sentence comes out almost exactly as in their screenshot. CC1's keyboard decision alone takes up to 82 ms here on 2 cores (about 180 ms there), so no time limit inside the engine can fix it; a shared per-key limit was tried and dropped (it fixed fewer words). On 100 dev sentences at k=2.2, wrong words fixed: Epsilon 1.1 83.2%, CC1 without the search 72.0%, CC1 with it (0.6.10) 61.8%, so the search makes CC1 worse on a slow PC. With Epsilon 1.1 the developer-mode search still helps (250 sentences: 88.4% against 83.4%). **For Epsilon 2:** a 1024×2 trunk does not fit inside the key press on this PC (runs 1 and 2 below are that size); either train 768×2 or smaller, or move the model's work out of the keyboard hook.

**Publishing (owner, 20 Dec).** Candidates (CC1, CC2…, Big Reader/Big Fixer C1…) are never published (exception: CC1 for developer mode, above, on the owner's request, kept off the releases and pages). Only the final Epsilon 2 gets a public page, then one unified Epsilon page (Kaggle Models, maybe also Hugging Face) covering Epsilon 1 and Epsilon 2. Hugging Face (owner, 20 Dec): wait for Epsilon 2, then launch everything there at once: one Epsilon collection with a repo per model and a free CPU Space demo, set up through the `huggingface_hub` library with a write token. Public now on Kaggle Models: one page, **Epsilon** (slug `epsilon`; Ε for ευφυΐα, intelligence), with the variations `epsilon-1-1`, `epsilon-1-1-large`, `epsilon-1-1-small`, `epsilon-1-1-spellcheck` and `epsilon-1-big` (each: `.pt`, `.gafm`, loader). It replaced three separate pages on 20 Dec. Epsilon 2 is added as a new variation when final. Page settings: the sources text (Wikipedia, OpenSubtitles via OPUS, Kaggle GPUs, this repository); `epsilon-1-big` is the base model and the three 1.1 keyboard variations are marked as its variants (they were distilled from it); the spellcheck one is not, since it was trained on its own. One public notebook, **Epsilon quick start** (CPU, no internet, uses `epsilon-1-1` and `epsilon-1-1-spellcheck`): wrong-keyboard words and sentences, accents, both together, next-letter guesses and the time per word. Tags can only be set on the page itself. Other notebooks and the text datasets stay private.

**CC1 budget (owner, 20 Dec).** CC1 replaces both of today's models, so it may cost what they cost together, not 8 MB / 8 ms: about **27 ms per word on one core** (8 ms keyboard model + 19 ms spellcheck, measured on one 2.1 GHz server core, slower than the owner's i7-4770 and Ryzen 5 5500U, both with AVX2) and about **28 MB** of model files (13.4 MB + 15.0 MB). Speed is the real limit, not size: one model that reads each letter once (today's spellcheck reads its window again at every check) can spend that time on a much bigger network. Sizes are picked with the Stopwatch before any training.

**CC1 strategy (20 Dec, after the audit below).** One model, no word list in the app: everything it knows about Greek and English it learns from the Library. Checkpoint A is settled by the owner (one model), so Pilot A1/A2 is dropped; whether sharing costs anything is checked inside the CC runs instead.

*The model.*
- **Trunk:** a streaming GRU in 8-bit that reads every typed character once, as today's keyboard model does. Stopwatch (`$S/plan/stopwatch.png`, random weights, one 2.1 GHz core, keyboard work only, ms per word): 512×2 4.8 (today's size), 640×2 7.2, 768×2 9.8, **768×3 15.5, 1024×2 16.4**, 1024×3 26.7, 1280×2 29.3, 1536×2 36.2. About 1.3 ms per million weights. The two bold sizes leave about 11 ms of the 27 ms budget for spelling; CC1 trains one of them (picked by a 1-hour head-to-head after Big Reader C1), with 768×2 as the fallback if the owner's computers are slower than this core.
- **Keyboard head:** next-character prediction, used as today to compare the Greek and English readings of each word (99.7 to 99.9% on the Keyboard Tests; not changed).
- **Spelling and typo head:** at each word end a small backward layer (about 256 wide) reads the trunk's output for the last two words, so it sees the next word, and gives each letter one of: keep, delete, replace with a letter (accents included), plus a second label: insert a letter after it. That covers missing, extra, doubled and swapped letters, neighbouring keys, sound-alike vowels and accents; today's spellcheck cannot add a letter (0% on missing letters). The trunk then checks the fix: it is applied only when the head is sure and the fixed words read better than the typed ones, as the engine does today. The big trunk runs once per letter; only the small layer looks back, so this costs far less than today's spellcheck, which reads its whole window again at every check.
- **Why a GRU and not a transformer:** the 8-bit GRU path in the C# engine exists and is measured; a small transformer on the CPU would need a new engine and a cache of past letters. A transformer student is the CC2 idea if CC1 falls short.

*How it learns.*
1. **Dry Run** (about 0.5 GPU hours): the training code on real Library files: it saves and resumes, the loss falls, and the speed tells the true hours of each run.
2. **Big Reader C1** (about 10 h): a causal transformer of about 50M weights reading 2 to 3 billion characters of the Library (Greek and English, tidy and rest, no accents and capitals mixed in during training). **Gate:** clearly better dev bits per character than Epsilon 1 Big, else stop and rethink.
3. **Big Fixer C1** (about 8 h): a transformer of about 30M weights that reads the whole spoiled sentence both ways and writes the edit labels. Inputs (`gaf/lessons.py`, made fresh at every step): tidy Library lines left clean (20%), spoiled by the Typo Machine (45%, a quarter of those also without accents), without accents (20%) or with some accents missing (15%), one lesson in ten a real Typo Hunt fix, plus clean English lines that must be left alone; targets are tidy lines only. Wrong-keyboard words are not in its lessons: the keyboard job stays with the next-letter part, which compares the Greek and English readings as today, and the fixer then works on the reading chosen. **Gate:** beats 77.5% on the Typo Test (dev) while changing at most 0.5% of correct words; a teacher that sees the whole sentence must clear the bar easily, or CC1 cannot.
4. **CC1** (about 8 h): the student learns next characters from the Big Reader's predictions and the real text, and edits from the Big Fixer's labels and the true labels (half each), with the same lessons.

*The code (20 Dec, all tested on a tiny model on a CPU: trains, stops, resumes, scores):*
- `tools/kaggle/big_reader.py`: Big Reader; `--dry_run` trains, stops, resumes and compares with Epsilon 1 Big on the same dev text.
- `tools/kaggle/big_fixer.py`: Big Fixer; dev scores on the Typo Test, spell_fix, no-accent and spell_ok (Hands-Off) sets at three "sure" levels (50%, 70%, 90%): typos fixed, typos turned into another wrong word, correct words changed, whole sentences right.
- `tools/kaggle/cc1.py`: CC1. The trunk is saved on its own as `trunk.pt` in the same shape as Epsilon 1.1, so the app's engine can already run its keyboard part. The fixer is scored twice: **now** (the fix made when the space after the word is typed) and **later** (the next word may change the word before it).
- `gaf/lessons.py`: the lessons and their labels (keep / delete / replace by X, add X after); `tests/test_lessons.py` checks that labels always rebuild the right sentence.
5. **Into the app:** 8-bit export, the new head in the C# engine, all tests, then the Stopwatch on the owner's two computers.
- About 3.5 GPU hours are kept in reserve this week. Each run stays under 9 hours (Kaggle stops at 12) and saves every half hour.

*The bar CC1 must clear (dev sets, then test once at the end).* **The owner's rule (20 Dec): CC1 must be at least as good as today's two models (v0.6.5) on every test, set by set, with no exception; then better on the new jobs.** On top of that: Typo Test **above 77.5%** (today 15.2%) with **at most 0.7% of correct words changed** (Hands-Off); Keyboard Tests at least today's; Everyday Test 95%; spell_fix 88%; no-accent 97%; at most 27 ms per word on one core.
The 77.5% comes from a one-off measurement, not from the design: a word list plus Epsilon 1.1 choosing among close real words fixed 77.5% of the Typo Test's judge half (tuned on the other half; 65% with the word list alone), but also changed 1.5% of correct words, mostly names. It shows how much room there is; CC1 has to get there with no word list.

*Audit: what could go wrong, and what guards it.*
- **One model, two jobs:** spelling could pull the trunk away from good next-letter prediction and hurt keyboard switching. Guard: the Keyboard Tests and dev bits per character after every CC run; the loss weights move toward the keyboard head if they slip.
- **No word list:** rare correct words and names could be "fixed". Guard: most training words are correct words labelled keep; the Hands-Off Test gates every candidate; the sure threshold is tuned on dev for at most 0.7% changes.
- **Typos that are not like Wikipedia's:** the Typo Machine learned from careful editors. Guard: whole sentences without accents and Kafeneio-style casual text in the mix; the Everyday Test.
- **Teacher sees more than the student:** the Big Fixer reads the whole sentence, CC1 only up to the next word. Guard: half the edit signal is the true label, so CC1 is never pushed to guess what it cannot see.
- **The owner's computers:** both have AVX2 but small caches (8 MB on the i7-4770, 4 MB per core group on the Ryzen 5 5500U), so a 13 MB model may run slower than on the test core. Guard: a Windows Stopwatch build run on both before the size is final; 768×2 (7 MB) as the fallback.
- **Test leaks:** the Library removed every dev and test phrase of 25+ characters; teachers label training text only.
- **GPU time:** 30 h a week. Each stage has a gate, so a bad run stops before the next one is paid for.

**Run log (every training run gets a line):**

| Run | Date | Where | Result |
|---|---|---|---|
| (none yet) | | | |

**What the current models get wrong (v0.6.5, full dev split):**
- Mixed set, 462 wrong words: names 162, one or two letters 141, ordinary English words 62, acronyms 60, Greek words made English 37. Names, single letters and acronyms are mostly guesses no model can win (Sam typed on the Greek keyboard is just as likely Σαμ), so this test tops out around 85%.
- Spelling set, 435 wrong words: 387 mistakes left as typed, 29 right words changed, 19 fixed to the wrong word. Many are rare names or words with two mistakes (Λαροισα → Λάρισα).
- Time per word with spelling on, one core: 8 ms keyboard model + 19 ms spellcheck model (the spellcheck model reads its window again, in both directions, at every check).

**Everyday test (`tests/everyday.txt`, written for this project, 145 sentences: work 40, friends 40, shopping 20, games/TV/music 15, plain Greek 30).** Each sentence typed from both keyboards without switching, spelling off; `bench --frames` not needed. Sentences fully right:

| | All | Work | Friends | Shopping | Games/TV | Plain Greek |
|---|---|---|---|---|---|---|
| Epsilon 1 | 74.5% | 56.2% | 77.5% | 70.0% | 70.0% | 100% |
| Epsilon 1.1 | 78.3% | 62.5% | 85.0% | 65.0% | 76.7% | 100% |
| Epsilon 1.1 Large | 76.9% | 62.5% | 77.5% | 67.5% | 80.0% | 100% |

English words right 88.8%, Greek words 98.4% (Epsilon 1.1). Typed with no accents and spelling on (with Epsilon 1.1 Spellcheck): 70.7% of sentences. Typical misses: English words written in Greek letters (λινκ, λαπτοπ, ρεσταρτ, σπριντ, φιλε), and the Greek article Το left as English "To" before an English word. The larger model is no better, so the limit is the training text (Wikipedia and subtitles, where English words are written in Greek letters), not the size.

**New training text (git-ignored, in `data/text/`):**
- `tweets_el.txt` 31.8M chars from minatzana/279k-greek-tweets (licence "other": training only). Casual Greek, often without accents, with English in Latin letters.
- `news_el.txt` 204.8M chars from kpittos/news-articles (CC0).
- `reviews_el.txt` 45.0M chars from nikosfragkis/greek-movies-dataset and nikosfragkis/skroutz-shop-reviews-sentiment-analysis (licence "other": training only).
- `codeswitch_el.txt`: training lines whose English loanwords are written in Greek letters (λινκ, πάρτι, λάπτοπ), with the loanword written in Latin letters 70% of the time; names and capitalised words in mid-sentence left alone; at most 3,000 uses per word. Result: 6.8M chars, 34k lines. Many of the words that matter most for everyday typing (restart, report, deadline, password, file, settings, backup, browser) are not in the current text at all, not even in Greek letters: only new text, such as web text, can teach them.
- All drop any line holding a dev or test sentence. Casual sources have real spelling mistakes: use them for the keyboard part, and as spelling targets only lines that pass an accent check.

**Owner's decisions (17 Dec):**
- Epsilon 2 is one model for keyboard and spelling, and it must be a big step, not an incremental one. A new big teacher is fine.
- **Epsilon 2 fixes real typos too**: missing, extra, swapped and neighbouring-key letters, not only accents and sound-alike vowels. So the spelling part needs edit labels that can add and remove letters (the current 46 labels only replace one character); the noise used in training must copy real typing mistakes; and a test of real typos (from Greek Wikipedia's edit history) and of wrong fixes on correct text decides the confidence thresholds.
- Greek web text comes through a Kaggle CPU notebook (no GPU time, no change to this environment).

**Greek web text (FineWeb-2, ODC-By 1.0).** Probe notebook `greek-web-text-probe` (CPU, internet on): `data/ell_Grek` has 21 parquet files, 78.6 GB (about 130 billion characters; 191M characters per 112 MB); downloads ran at 53 MB/s; the HPLT 2.0 Greek folder was not found. Notebook `greek-web-text` from `tools/kaggle/greek_web_text.py` (CPU, internet on, dataset `greek-ai-flow-heldout`: MD5 fingerprints of every dev and test sentence and of `tests/everyday.txt`, no text) writes `web_el.txt.gz` (a spread sample of about 5 billion characters) and `web_forum_el.txt.gz` (every page from a forum or discussion site), cleaned like the other sources, repeats kept once, held-out sentences dropped. Its output is the input of the training notebooks (`kernel_sources`).

**App window audit (22 Dec).** Screens checked under Wine (English, Greek, welcome, developer mode, 150% scale on 1366×768). Fixed: the window never scales past the screen's work area (`Ui.Fit`; it used to hang off a small laptop at 150%); Tab leaves the text boxes and Shift+Tab returns; Tab scrolls the page to the focused control; animations are timed, not per frame; the count of fixes is saved when typing pauses, not inside the keyboard hook. Drawing takes 9–16 ms a frame under Wine (no real Windows measurement). Open: no screen-reader support, no way to cancel a model download.

**8-bit weights (17 Dec, `src/GreekAIFlow.Core/Matrix.cs`).** Weights become 8-bit numbers with one scale per row when the model loads (`CharModel.Load(path, int8: true)`, bench `--int8`); hidden states become 16-bit numbers with a fixed scale (they are always between -1 and 1). AVX2 when the CPU has it, SSE4.1 otherwise, plain code as a last resort. The file format is unchanged for now, so any `.gafm` can be tested. Epsilon 1.1, first 500 dev sentences per set plus the everyday test, spelling off, one core each:

| Test | 32-bit | 8-bit |
|---|---|---|
| el_on_en / en_on_el | 99.8 / 99.8% | 99.8 / 99.8% |
| mixed | 80.8% | 80.8% (4 outputs differ) |
| el_ok / en_ok | 99.8 / 99.8% | 99.8 / 99.8% |
| everyday (290) | 78.3% | 78.3% |
| ms per word end (mixed) | 8.75 | 6.17 |

Epsilon 1.1 Spellcheck in 8-bit too (`SpellModel.Load(path, int8: true)`; bench `--speller` follows `--int8`). Spelling on, with Epsilon 1.1, first 500 dev sentences per set plus the everyday test typed with no accents, one core each:

| Test | 32-bit | 8-bit | Outputs that differ | ms per word end, 32-bit → 8-bit |
|---|---|---|---|---|
| spell_fix | 79.2% | 79.2% | 1 of 500 | 27.9 → 18.8 |
| spell_ok | 99.2% | 99.2% | 0 | 25.2 → 17.9 |
| no_accents (words needing an accent) | 94.5% | 94.6% | 1 of 500 | 26.9 → 19.0 |
| everyday, no accents (290) | 70.7% | 70.7% | 0 | 22.6 → 15.8 |

Same results, about a third faster. Not yet: 8-bit model files (a quarter of the download), no allocations in the hot loop. The app loads 8-bit too since 22 Dec (every test above and since used it): on 700 dev sentences with the spellcheck model, one core, 16.3 → 9.0 ms per word end (99% under 36 → 19 ms), identical output.

**Typo Hunt (17 Dec).** The main Wikimedia server answers 404 for the history file outside days 1 to 6 of the month, but the `wiki-typo-probe` notebook found it on the dumps.wikimedia.your.org mirror (December, 2.46 GB) and November's on two more mirrors. Notebook `typo-hunt` (`tools/kaggle/typo_hunt.py`, CPU, internet on, private dataset `greek-ai-flow-words`: Greek word counts from the Wikipedia and news training text) reads every article edit in Greek Wikipedia's history and keeps those that changed one word into a close spelling of it (an accent, or one or two letters added, removed, swapped or replaced), where the new word is common (at least 20 uses) and the old one rare (under 1/50 of that). Edits that were undone later, and the undoing edits, are dropped. Output: `typo_hunt.jsonl.gz` (wrong, right, kind, the sentence and the sentence as typed when it is plain text), `stats.json`, `sample.txt`. Part of it, split by article, becomes the Typo Test; the rest is training.

**Results (17 Dec, both notebooks finished in under 1.5 hours):**
- **Agora** (`web_el.txt.gz`): 5.39 billion characters, 11.9M paragraphs, 433k repeats dropped. **Kafeneio** (`web_forum_el.txt.gz`): 1.04 billion characters, 2.3M paragraphs, 228k repeats dropped. 20 FineWeb-2 files of about 2.9M pages each, about 27 minutes per file; 760 paragraphs holding a held-out sentence dropped. In the samples, 28% of Agora paragraphs and 45% of Kafeneio paragraphs hold Latin-letter words, and 12% of Kafeneio paragraphs have no accents at all (casual typing). Together with the earlier text, Epsilon 2 has about 7.8 billion Greek characters to read; Epsilon 1.1 read about 1.1 billion (Wikipedia 0.77, subtitles 0.32).
- **Typo Hunt** (December dump): 11.2M revisions of 389k articles read in 79 minutes; 478k reverts seen; **70,662 fixes kept** (52,376 letters wrong, 18,286 accents), 41,816 with their whole sentence. In a random 45, about four in five are real typos (εκλγολές → εκλογές, δημικουργήθηκαν → δημιουργήθηκαν, ατο → στο, Ρωσσία → Ρωσία); the rest are name fixes (Βακογιάννης → Μπακογιάννης), spelling variants (χαρτοπαίκτρα → χαρτοπαίχτρα) or grammar (Καρέζης → Καρέζη). A cleaning pass should drop capitalised words and accepted variants before the Typo Test is drawn.

**Typo Test (17 Dec, `tools/clean_typo_hunt.py`).** Cleaning: a fix of a name (a word written with a capital letter more than half the time mid-sentence in the Wikipedia and news text) is kept only when it is a finger slip (missing, extra or swapped letter, or the key next to it), and only for training; all-capital words and accepted variants (κτ/χτ, φθ/φτ, σθ/στ, σχ/σκ, χθ/χτ) are dropped; at most 3 copies of the same fix. Left: 43,937 fixes, labelled by what went wrong: missing letter 12,416, accent 6,941, sound-alike vowel 5,946 (αι/ε, ει/οι/υι/η/υ/ι, ω/ο), extra letter 5,695, key next to it 4,208, other single letter 2,535, swapped letters 2,480, doubled letter 1,834, two or more slips 1,882. Articles split by a hash of the title: 10% test, 10% dev, 80% training (36,906 fixes, `data/typo/typo_train.jsonl`). Dev and test keep one sentence per fix, all Greek (no Latin letters: English belongs to the keyboard tests), typable, every other Greek word common (20+ uses) and written the usual way (see the fix below), so each sentence has exactly one mistake: **`data/sets/dev_typo.jsonl` 650 sentences, `test_typo.jsonl` 643** (516 and 503 before the 20 Dec fix). Their fingerprints are in `data/typo/heldout_typo_md5.txt`; the training text for Epsilon 2 must drop them (Epsilon 1.1 read their corrected versions in Wikipedia, which flatters it slightly). Backed up as the private Kaggle dataset `greek-ai-flow-typos`; `data/typo/` is git-ignored.

**v0.6.5 on the Typo Test (dev, Epsilon 1.1 + Epsilon 1.1 Spellcheck, spelling on): 15.5% of typos fixed**, 4.7% changed into another wrong word, 0.6% of sentences with another word changed. By kind: accent 45.7%, sound-alike vowel 37.6%, other single letter 4.4%, and 0% for missing, extra, doubled and swapped letters, the key next to it, and two or more slips. Today's spellcheck was trained on accent and vowel mistakes only and has no label that adds a letter. Chart: `$S/plan/typo_test.png` (local).

**Typo Test fix (20 Dec).** The accent rule that kept dev and test sentences clean asked every word of two or more vowel sounds to carry an accent, so it threw out every sentence with «για», «μια», «πιο» or «δυο», which are written without one: only 4 of 516 dev sentences and 0 of 503 test sentences had them, against about 1 in 10 in normal text. The rule now asks instead that a word be written the usual way: at least 5% as common as the most common way of writing it (accent on any letter, or none), in the Wikipedia and news word counts. «από», «για», «όποιος» pass; «απο», «γιά» do not. **Now 650 dev and 643 test sentences**, about 1 in 5 with those words; the training fixes (`typo_train.jsonl`) are unchanged. v0.6.5 on the new dev set: **15.2% fixed**, 4.9% changed into another wrong word, 1.7% of sentences with another word changed (mostly «δια» → «διά», and Greek acronyms read as English: ΦΙΦΑ → FIFA). The private dataset `greek-ai-flow-typos` has the new version.

**The Library (20 Dec, `tools/kaggle/epsilon_2_library.py`, Kaggle CPU notebook `epsilon-2-library`).** Turns every text source into the training files that the Epsilon 2 Big teachers and the CC candidates read, so no training run ever cleans text again:
- Sources: Wikipedia, news, Mixtape, tweets, reviews, subtitles, Kafeneio forums, Agora (Greek); Wikipedia, subtitles and about 1.5 billion characters of English web text (FineWeb sample, ODC-By), because the old English (0.55 billion characters of Wikipedia and subtitles) has almost no everyday web English.
- One byte per character: the alphabet is `gaf/vocab.json` plus Ύ Ϊ Ϋ ΰ, which the first alphabet missed (old ids unchanged). Lines longer than 600 characters are cut at sentence ends rather than truncated (15% of Wikipedia paragraphs lost their end before). Letters written with polytonic code points that mean the same monotonic letter (ί as U+1F77) are turned into the normal one instead of losing their accent; lines that are really polytonic are dropped.
- **Tidy and rest:** each Greek line goes to `SOURCE.tidy.u8` when every word is correctly written: in the Greek Hunspell dictionary (el_GR, 829k word forms, used only inside the private build) and not a rare way of writing a common word, or, for words the dictionary lacks, common in the word counts; with at most a quarter of words in capitals and nothing glued («είναι5», «ομάδα,εμείς»). Everything else goes to `SOURCE.rest.u8`. The Big Fixer learns to write only tidy text; the Big Reader reads both. Tidy share in a trial: subtitles 72%, news 66%, Wikipedia 60%, Agora 61%, tweets 46%, Kafeneio forums 38%, reviews 25%.
- Kept out of training: dev and test bucket lines (the same MD5 split as `gaf/data.py`, kept as `dev/` and `test/` files of up to 3M characters per source); any line holding a phrase of 25+ characters from any dev or test set, the Typo Test or the Everyday Test (searched anywhere in the line, before and after the character clean-up); repeated line starts (first copy kept, dev and test first). Short phrases («Τι κάνεις;», "I don't know.") are left in: removing them took 1.9% of English subtitles and only removed everyday phrases.
- `meta.json` holds the alphabet, id maps for "no accents" and "capitals" (applied during training, so the share can be tuned per run), and every count.
- Checked on a local trial of all sources before the run, by reading the files back: every sampled line found again in its source, no held-out phrase or dev/test repeat in training, every tidy line passes again.

**Typo Machine (17 Dec, `gaf/typos.py`, profile `gaf/typo_profile.json`).** `learn(rows)` counts how the 36,906 Typo Hunt training typos happen: the kind (missing letter 29%, accent 15%, sound-alike vowel 13%, extra letter 13%, key next to it 10%, swapped 6%, other letter 6%, two slips 4%, doubled 4%), where in the word (a missing letter is in the middle 84% of the time), which letter is dropped or added, which keys are hit instead (ι↔ο, α↔σ, τ↔ρ, ν↔μ most often), which vowel spellings are swapped (ο↔ω, η↔ι, αι→ε, ει↔ι), how accents go wrong (moved 53%, dropped 43%, added 5%), and how often a letter slip also loses the accent. `TypoMachine(seed).word(w)` spoils a Greek word the same way (keeps a capital first letter; leaves Latin words and all-capital acronyms alone) and `.sentence(text, rate)` spoils about `rate` of the words of a sentence. `what(wrong, right)` names the kind of a typo; `tools/clean_typo_hunt.py` now uses it (outputs unchanged). Realism check: the Machine spoiling the correct words of 6,000 real typos gives every kind within 1.6 points of the real share; 5.5% of its typos land on another real word, against 8.1% of real ones. Tests: `tests/test_typos.py`. Chart: `$S/plan/typo_machine.png` (local).

Casual typing is not in this profile: Wikipedia editors move an accent more often than they leave it out, and type carefully. The training mix adds whole sentences without accents (as in `dev_no_accents`) on top of the Machine.

## 6. Evaluation

Python engine on a split, with the dev split for tuning and the test split once at the end:

```bash
python3 -m gaf.evaluate runs/gru384/model.pt dev --limit 300 --out ai_dev
```
```bash
python3 -m gaf.evaluate runs/gru384/model.pt dev --limit 300 --sets spell_fix,spell_ok,el_ok --spelling --out ai_dev_spell
```

GreekReFlow on the same sets:

```bash
dotnet build -c Release tests/GreekReFlowBench
```
```bash
dotnet tests/GreekReFlowBench/bin/Release/net10.0/GreekReFlowBench.dll data/sets/dev_*.jsonl > data/results/greekreflow_dev.jsonl
```
```bash
python3 -m gaf.score dev data/results/greekreflow_dev.jsonl greekreflow_dev
```

C# engine:

```bash
python3 -m gaf.export runs/gru384/model.pt data/gru384.gafm
```
```bash
dotnet build -c Release tests/GreekAIFlowBench
```
```bash
dotnet tests/GreekAIFlowBench/bin/Release/net10.0/GreekAIFlowBench.dll data/gru384.gafm data/sets/dev_el_on_en.jsonl
```

Add `--spelling` or `--margin x` to the C# bench to change its settings. Greeklish cases are skipped in C# until Greeklish is ported.

Tests:

```bash
python3 -m pytest -q tests
```
```bash
dotnet test -c Release tests/GreekAIFlow.Tests
```

### GreekReFlow baseline: full dev split

| Set | Sentences right | Words right |
|---|---|---|
| el_on_en | 98.70% | 99.82% |
| en_on_el | 95.60% | 99.34% |
| mixed | 55.15% | 94.77% |
| el_ok | 99.40% | 99.92% |
| en_ok | 99.70% | 99.94% |
| greeklish | 43.48% | 87.29% (92.01% ignoring accents) |
| spell_fix | 0% | 90.03% |
| spell_ok | 98.55% | 99.88% |

GreekReFlow takes about 0.015–0.03 ms per word.

### Spelling mode, tuned (dev split)

**Tuning method.** I recorded every candidate's score once (`gaf/spelltune.py dump`, with 4 shards running in parallel), then searched the rules offline (`gaf/spelltune.py sweep --grid`).
- Rules were chosen on even-numbered sentences, under the condition that at least 98% of correct sentences stay untouched.
- They were then checked on odd-numbered sentences.

**Chosen rule.** A fix must beat the word as typed by a margin that depends on the kind of fix:

| Kind of fix | Margin (nats) |
|---|---|
| Add an accent | 3.5 |
| Move the accent | 9 |
| Respell a vowel sound | 8 |
| A capitalised word in mid-sentence | +3 extra |
| Add an accent to a one-syllable word | never |

Results on the check half (sentences right):

| Rule | spell_fix | spell_ok | el_ok |
|---|---|---|---|
| Old: 5 nats for every fix | 59.4% | 91.4% | 95.1% |
| Tuned | 58.6% | 98.7% | 98.5% |
| Tuned, deciding one word later (the next word as context) | 61.5% | 98.6% | 98.4% |

**Full end-to-end run (Python, all 2,000 per set):**

| Set | Sentences right | Words right |
|---|---|---|
| spell_fix | 57.25% | 96.41% |
| spell_ok | 98.10% | 99.85% |
| el_ok with spelling on | 98.35% | 99.73% |

**Tried and dropped:**

| Idea | Fixed on the check half (best rule) | Why dropped |
|---|---|---|
| Accent placement: unaccented polysyllables always get an accent once its place is clear | 47–53% | Fixes fewer mistakes than the plain margins |
| Never "fix" to an unaccented polysyllable | 56.2% | Fixes fewer mistakes than the plain margins (58.6%), because για, μια, πιο and similar words have no accent |

**Not yet in the engines:** deciding one word later would add 3 points.

**Main remaining misses:** unaccented common words that the model is only mildly sure about (ανθρωπο, ηταν, Μετα), and τις/της, τον/των.
- The likely cause is the 8% of Greek training text with accents removed.
- Next steps: retrain with less of it, or none, and decide one word later.

### Final `gru384` model, full dev split (2,000 per set, Greeklish 2,500), same sentences for both

Python engine; the C# engine scores within 0.4 points of it on the keyboard sets
(el_on_en 99.60%, en_on_el 99.15%, mixed 74.20%, el_ok 99.90%, en_ok 99.60%) at 3.14 ms per word end on average, worst 35.9 ms.

| Set | Greek AI Flow sentences | GreekReFlow sentences | Greek AI Flow words | GreekReFlow words |
|---|---|---|---|---|
| el_on_en | **99.60%** | 98.70% | **99.93%** | 99.82% |
| en_on_el | **99.20%** | 95.60% | **99.80%** | 99.34% |
| mixed | **74.25%** | 55.15% | **97.22%** | 94.77% |
| el_ok | **99.90%** | 99.40% | **99.99%** | 99.92% |
| en_ok | 99.60% | **99.70%** | 99.94% | 99.94% |
| greeklish | **53.52%** | 43.48% | **90.76%** (95.20% ignoring accents) | 87.29% (92.01%) |
| spell_fix (spelling on) | **57.35%** | 0.00% | **96.07%** | 90.03% |
| spell_ok (spelling on) | 90.65% | **98.55%** | 99.24% | **99.88%** |
| el_ok (spelling on) | 94.55% | **99.40%** | 99.26% | **99.92%** |

Findings from checking examples by hand:
- Accent-only spelling fixes gain only about 2.7–2.9 nats (Πρεπει → Πρέπει, ομαδα → ομάδα), under the 5-nat margin, so most
  missing accents are not fixed. The 8% unaccented training text makes bare words look plausible. A separate, lower accent margin
  plus a name filter is the next thing to try.
- α ↔ ε is not a candidate swap (υπόθαση is not fixed).
- Greeklish drops accents on some words (θα σε δω αυριο στο γραφειο).

Charts: `python3 -m gaf.compare dev --ai data/results/final_dev_a.jsonl data/results/final_dev_b.jsonl data/results/final_dev_gl.jsonl
--ai_spell data/results/later_dev_spell_all.jsonl --ref data/results/greekreflow_dev.jsonl --out docs/images/results.png` and
`python3 -m gaf.plot gru384 docs/images/training.png`.

### Greek AI Flow so far: first 300 dev sentences per set

| Set | Step 2500 (older engine) | Step 3500 (current engine) | GreekReFlow, same 300 |
|---|---|---|---|
| el_on_en | 98.33% | **100.00%** | 99.00% |
| en_on_el | 98.67% | **99.33%** | 95.33% |
| mixed | 62.33% | **65.67%** | 54.67% |
| el_ok | 100.00% | 99.67% | 99.67% |
| en_ok | 99.67% | 99.33% | 99.67% |
| greeklish | 55.00% | **59.67%** (90.38% words) | 46.67% |
| spell_fix (spelling on) | — | **51.00%** | 0% |
| spell_ok (spelling on) | — | 91.67% | **98.33%** |

With spelling on, el_ok was 96.00%.

**Speed**
- The Python engine takes about 9.7 ms per word.
- The C# engine scored both readings of a word in 7.6 ms with the 384 model, measured while training was using the CPU.
- On the small model, the C# bench averaged 0.7–0.8 ms per word end, with a worst case of about 37 ms.
- A clean speed measurement, with no training running, is still to do.

### Engine fixes for v0.6.2 (rules only, Epsilon 1.1 unchanged)

Two problems the owner hit while typing, both in the engine's rules, not the model:

1. **"to be or not to be my or what to be" typed on the Greek keyboard** came out as "το βε ορ νοτ το βε μυ or what to be". Each word was judged alone with a 3-nat margin; "be" won by only 2.1 and "μυ" was marked settled (Greek won by 3.8), which blocked the 4-word reach-back when "or" was finally retyped. The whole phrase reads 54 nats better in English.
   - **Fix:** when a word is retyped, `ChooseSpan` also tries retyping every earlier word of the same sentence typed in the same layout, settled or not (it stops at `. ! ? ;`, a line end, a word kept on purpose, or a separator that is not portable). It is taken when the sentence then reads better than the best near span by `SentenceMargin` (4) + `SentencePerWord` (1) × words.
   - **Speed gate:** the sentence is not tried when the words' own leads (`Word.Lead`, other layout minus typed, saved when each word was decided) add up to less than −`SentenceGate` (20). Without the gate the slowest 1% of words took twice as long on one core.
   - Bench flags: `--sentence_margin` (negative turns it off), `--sentence_per_word`, `--sentence_gate`.
2. **Accents stopped being added after 10–15 words of text typed without accents.** One word left unaccented (the model liked "έτσι" over "ετσι" by only 1.4 of the 3.5 needed) made the model expect unaccented text, so the next words' accents won by less and less: a chain reaction. English words reset it.
   - **Fix A:** a word left as typed is still read by the model with the spelling it likes best (`SpellContextMargin` 0: any lead), so the context looks normally accented. The screen keeps what was typed.
   - **Fix B:** spelling one word later uses the next word as context only when that word is not itself typed without accents (`Spelling.LacksAccent`: a Greek word of 2+ syllables with no accent, except μια, δυο, για, πια, πιο, γεια, τια).
   - Bench flag: `--spell_context` (negative turns Fix A off).
   - The Python engine (`gaf/engine.py`) does not have these three rules yet; the C# engine is the reference.

**New test set `dev_no_accents`** (500 sentences): Greek sentences from `dev_spell_ok` with 5+ words and at least one accent, every accent (tonos) removed. Scored by words given back their right accents (`$S/wordacc.py`-style: by position, over the words that differ). It is the realistic case the old spelling sets missed: they have one or two mistakes in otherwise correct text.

Full dev results (2,000 sentences a set; no-accents 500), Epsilon 1.1:

| Set | v0.6.1 | v0.6.2 |
|---|---|---|
| el_on_en | 99.50 | 99.65 |
| en_on_el | 99.50 | 99.65 |
| mixed | 79.05 | 79.05 |
| el_ok / en_ok | 99.90 / 99.90 | 99.90 / 99.90 |
| spell_fix | 73.70 | 73.95 |
| spell_ok | 98.65 | 98.65 |
| no accents, words fixed | 19.1% | 80.9% (Epsilon 1: 12.0%) |

- `el_ok` with spelling on went 97.35 → 95.90, but that set holds 138 subtitle lines typed without accents: the drop is the app now adding their accents (65 lines instead of 37). On the 1,862 properly written lines it is 99.25 → 99.19, one line, and that line had a wrong accent ("νά") that the app now fixes.
- Files: `data/results/e11f/` (final engine), `data/results/e11s/` (sentence re-check only, keyboard sets).
- Speed, one core, AOT, 500 sentences each of el_on_en, en_on_el, mixed, el_ok, nothing else running: v0.6.1 engine 7.93 ms a word on average, 99% under 29.2 ms; v0.6.2 7.76 ms, 99% under 29.6 ms (Epsilon 1 with the v0.6.0 engine: 4.86 / 18.4). Without the sentence gate the slowest 1% took 53 ms.
- Chart: `docs/images/v0.6.2-changes.png` (script `$S/v062_chart.py`).

**Layout audit for v0.6.2.** The owner's Windows (Segoe UI) showed the Spelling page running past the bottom and the Home model tile spilling out. Wine replaces Segoe UI with Noto Sans, which is slightly smaller, so these passed under Wine.
- Audit method: screenshot every page and welcome step in both languages with Segoe UI replaced by **DejaVu Sans**, which is wider and taller than Segoe UI (`FONT="DejaVu Sans"` in `$S/shot2.sh`). What fits with it fits on Windows.
- Pages now scroll with the mouse wheel when taller than the window (`Ui.DrawScrolledPage`; a thin bar shows on the right). `Canvas.Bottom` records how far a page drew; hotspots and the text box move with the scroll. Backdrops of menus use `Canvas.Backdrop`, which does not count as content.
- Home tiles share one height that fits the longest description; a value too wide for the big font is drawn smaller.
- Models rows: the description stops before the buttons.
- About: the three buttons go on two rows when one does not fit; long values wrap and their rows grow; the uninstall text wraps.
- Settings rows leave 16 px more before the switch.

### v0.6.5 against GreekReFlow (2026-12-17, for the README)

Full dev split, 2,000 sentences per set (no accents: 500), C# engine, same sentences and same simulated text box for both. Keyboard sets with spelling fixes off; spelling sets with spelling fixes on and Epsilon 1.1 Spellcheck, one core. GreekReFlow from `data/results/greekreflow_dev.jsonl`; on the no-accents set it has no mode, so its output is the typed text.

| Test (sentences exactly right) | v0.6.5 | GreekReFlow |
|---|---|---|
| Greek typed on the English keyboard | **99.8%** | 98.7% |
| English typed on the Greek keyboard | **99.7%** | 95.6% |
| Greek and English in one sentence | **79.0%** | 55.1% |
| Correct Greek left alone | **99.9%** | 99.4% |
| Correct English left alone | **99.9%** | 99.7% |
| Greek spelling mistake fixed | **79.4%** | 0.0% |
| Correct Greek left alone (spelling on) | **98.7%** | 98.5% |
| No accents: words that needed an accent, given it | **94.5%** | 0.0% |

Speed in this run (one core, all sets running at once): 8–9 ms per word end with spelling off, 26–28 ms with the spellcheck model.

**Hero GIF.** `tests/GreekAIFlowBench --frames FILE` writes the text box and the active keyboard after every key; the GIF is drawn from those frames (three sentences, each right in the engine with the spellcheck model: `Χρειαζομε βοιθεια με το Excel, ...` from the English keyboard, `Ειδα το νεο episode του Breaking Bad χθες, ηταν τελιο!` from the Greek one, `Θα σε παρω τηλεφωνο μετα το meeting, okay;` from the English one). Sentences the engine got wrong were not used, for example `report` and `restart` written in Greek letters (ρεπόρτ, ρεσταρτ), `link` → λινκ, `Kolonaki` → Κολονάκι, and `ξεκινα` left without its accent.

## 7. Known problems

- **Spelling mode is too eager.**
  - It changes names (Μερλιέ → Μέρλιε).
  - It mangles χρηματοοικονομικά, because the vowel grouping splits οο+ι badly.
  - Fix: a higher margin, skip capitalised words in mid-sentence, and repair the grouping.
- **en_ok misses** are names at the start of a sentence: Apostolof → Αποστολοφ, "O heavens".
- **mixed misses** are English names typed while Greek is active: Saber → Σαβερ, H.Q. → Η.:.
- **Greeklish misses** are mostly accent placement and rare words.
- **Benchmarks** must run in Release and with nothing else using the CPU.

## 8. Next steps

1. Done: `gru384` finished and the full dev comparison is in section 6 and the README.
2. Tune these on dev: layout `margin`, `span_margin`, `spell_margin`, `keep_margin`, `beam`. Then score the test split once.
3. Port Greeklish to C#, keeping the Python reference in step with it.
   - Idea: beam over unaccented spellings, then rescore accents.
   - Use `AdvanceBatch` to reach about 50 ms per word or less.
4. Make spelling mode safer (see Known problems).
5. Measure C# latency with nothing else running.
6. Ship the model: maybe an fp16 or int8 export, committed to the repo.
7. Build a Windows tray app with GitHub Actions. **Open decision:** reuse GreekReFlow's GPLv3 app shell (this project then becomes GPLv3) or write a new one.
8. Write a final head-to-head report against GreekReFlow.
9. Maybe a larger final model trained on a free GPU, such as Kaggle through its official API. Keys go through the environment's secure credential form, never into chat or files.

## 9. Working conventions

- **Commits:** author `Joji228 <Joji228@users.noreply.github.com>`. Commit messages are plain, with no extra trailers. Set it per clone:
  ```bash
  git config user.name Joji228
  ```
  ```bash
  git config user.email Joji228@users.noreply.github.com
  ```
- **Not committed:** `data/raw`, `data/text`, `data/sets`, `data/results`, `data/*.bin`, `runs/` and `*.gafm`. The exceptions are the small test model in `tests/` and the shipped models in `models/` (`gru384.gafm` = Epsilon 1, `epsilon-1.1*.gafm`).
- **Charts:**
  - Two panels, one measure each, never a dual axis.
  - Series colours: `#257de0` and `#f47230`.
  - Text: `#191919` and `#666666`. Grid: `#e6e6e6`.
- **Machine setup:** `tools/setup.sh`. That is .NET SDK 10 from apt, plus Python 3 with `torch`, `numpy`, `matplotlib`, `mwparserfromhell` and `pytest`.
  - Install PyTorch from PyPI. The CPU index at download.pytorch.org redirects to a host the cloud machine cannot reach.
- **Cloud sessions have a time limit.** Push often, and keep this file current, so a new session can continue from it alone.
- **Long jobs:** run them with `setsid nohup … &` so they outlive the shell. A machine restart still kills them, so check `runs/NAME/stdout.txt` and resume with `--resume`.

## 10. Working with the owner

- **No AI mentions in the repository.** Do not name the assistant or any AI tool as author or co-author, and do not mention them in files, commit messages or the README. Product wording such as "AI model" is fine.
- **Commits** are authored as `Joji228 <Joji228@users.noreply.github.com>`, with no trailers. Never use the owner's personal e-mail.
- **Pushing:** do not push after every small change. Push at a milestone (a finished result, a new default, a feature) or at most every 15 minutes or so. Commit locally in between.
- **No secrets in chat.** If a GPU service such as Kaggle is used later, keys go through the environment's secure credential form, never into chat or files.
- **GPU training:** if a bigger model or longer run is needed, the owner chose **Kaggle** (driven from the session with the Kaggle CLI; the owner makes a phone-verified account and API token, the session asks to allow www.kaggle.com and takes the token through the secure credential form). Not Colab (needs manual clicks) and not the owner's RX 5700 XT (no official ROCm support). Small fine-tunes stay on the cloud VM.
- **Progress updates.** For long jobs the owner likes updates every 10–15 minutes: progress, percentage done, time left, and a chart when there is one.
  - **Times in Greek time** (Europe/Athens, EET in winter = UTC+2, EEST in summer = UTC+3), not UTC.
  - **Charts must be easy to read,** with no overlapping text. Put labels directly on the lines or bars instead of in legends, and use plain-language titles.
- **Always show results as graphs** (the owner asked for this explicitly, 16 Dec): every comparison or progress report gets a chart the owner can read at a glance, with "higher/lower is better" on each panel, the current app model (Epsilon 1) as the reference, the value printed on each bar or line end, and a note when an axis is zoomed. A table can go with it, never instead of it.
- **Comparisons:** always against GreekReFlow, on the same sentences, with honest notes on where it is behind.
- **Explanations:** plain and short; the owner asks "what are you doing now" often.
- **Repositories:**
  - The owner's repos are `Joji228/GreekAIFlow` (this one) and `Joji228/GreekReFlow` (the baseline).
  - GitHub access works through the GitHub App installed on the account.
