# Greek AI Flow 0.6.5

**New: Epsilon 1.1 Spellcheck.** The spellcheck model was trained longer (95 more minutes on GPUs), and it is better at Greek spelling while being the same size (15 MB) and speed.

- **More spelling mistakes fixed:** 79% of sentences with a mistake (77% with the first spellcheck model, 74% without one).
- **Correct Greek changed less often:** 99.2% left as it is (98.6% before).
- **Long texts:** in 10 mixed texts of about 100 words, 19 words were left wrong (22 with the first spellcheck model, 43 without one).
- **It no longer puts an accent on ποιος, γιος and the like** in the cases the first model sometimes did.
- **If you already downloaded the first spellcheck model,** the app fetches the new one by itself and replaces it. The old one keeps working until then. If the download fails, the Spelling page shows an **Update** button.

**Small changes in the app**
- **Home** shows when the spellcheck model is in use.
- **Models** shows which spellcheck model you have, with a link to the Spelling page where it is managed.
- Shorter Greek model descriptions on the Models page, so they are no longer cut off.

![Epsilon 1.1 Spellcheck](https://raw.githubusercontent.com/Joji228/GreekAIFlow/main/docs/images/spellcheck-v2.png)

**Download `GreekAIFlow-win-x64.zip` below** and unzip it anywhere. Inside the folder `GreekAIFlow-0.6.5`, run `GreekAIFlow-0.6.5.exe`; `README.txt` has the short version of everything. One file, nothing to install; Windows 10 and 11, 64-bit. If you already have Greek AI Flow, About → **Update** installs it and keeps your settings.
