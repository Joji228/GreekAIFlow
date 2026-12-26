<p align="center">
  <img src="docs/images/logo.svg" width="88" alt="">
</p>

<h1 align="center">Greek AI Flow</h1>

<p align="center">
  <b>Type Greek and English without ever switching the keyboard.</b><br>
  <sub>A tiny AI model on your own PC · fixes the wrong keyboard, accents and spelling as you type · offline · free</sub>
</p>

<p align="center">
  <a href="https://github.com/Joji228/GreekAIFlow/releases/latest/download/GreekAIFlow-win-x64.zip"><img src="https://img.shields.io/github/v/release/Joji228/GreekAIFlow?style=for-the-badge&label=Download%20for%20Windows&logo=windows&logoColor=white&color=E2703A&labelColor=1F1A17" alt="Download Greek AI Flow for Windows"></a>
</p>

<p align="center">
  <img src="docs/images/hero.svg" width="900" alt="Greek AI Flow fixing three mixed Greek and English sentences as they are typed: wrong keyboard, missing accents and typos">
  <br><sub>Real output of the app's engine, key by key. Green words were fixed by themselves.</sub>
</p>

## What it does

- **Wrong keyboard, fixed.** `kalhm;era` → καλημέρα, `ηελλο` → hello. The keyboard switches for you.
- **Mixed text stays mixed.** It reads the whole sentence, so the English in *πάμε για coffee* stays English.
- **Accents and spelling** *(optional)*. `βοιθεια` → βοήθεια, `τυποι` → τύποι.
- **Private.** Runs on your CPU, even a basic laptop. Nothing you type leaves your PC.
- **Never touches** passwords, web or e-mail addresses, or the words and apps you exclude.

## vs GreekReFlow

![Greek AI Flow v0.6.5 vs GreekReFlow on the same test sentences](docs/images/vs-greekreflow.png)

<sub>Same 2,000 held-out sentences per test (500 for no accents), typed key by key into the same simulated text box. Full numbers in [DEVELOPMENT.md](docs/DEVELOPMENT.md).</sub>

## Get started

1. [Download the zip](https://github.com/Joji228/GreekAIFlow/releases/latest/download/GreekAIFlow-win-x64.zip), unzip it, run `GreekAIFlow-<version>.exe`. Nothing to install; Windows 10/11, 64-bit.
   If Windows warns about an unknown publisher: **More info → Run anyway**.
2. Have the **Greek** and **US English** keyboards added in Windows.
3. The **ρ** sits in the tray. Just type.

| | |
|---|---|
| **Double-click the ρ** | Settings, models, exceptions, a box to try it |
| **Ctrl+Alt+G** | Pause / resume |
| **Backspace twice** after a fix | Undo it |
| **Shift twice** | Swap the last word to the other language |
| **Models page** | Turn on accent, spelling and typo fixes; pick the spelling model (15–16 MB download) |

Updates install from inside the app. Uninstall from **About**.

## The models

| Model | | Size |
|---|---|---|
| **Epsilon 1.1** | built in · keyboard and mixed text | 13 MB |
| **Epsilon 1.1 Spellcheck** | optional download · accents and spelling | 15 MB |
| **Epsilon 2 Spellcheck** | optional download · accents, spelling and many typos | 16 MB |
| Epsilon 1 | optional download · the previous keyboard model | 8 MB |

Small character-level networks trained for this job only. The keyboard model never writes text of its own: it just picks the most likely reading of the keys you pressed.
How it was built and tested: [docs/BUILD.md](docs/BUILD.md) · [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

## License

Code [GPL-3.0](LICENSE) · models [CC BY-SA 4.0](models/LICENSE.md) · training text from Wikipedia and OpenSubtitles ([credits](docs/BUILD.md#data-credits)).

---

<sub>The idea for Greek AI Flow comes from [GreekReFlow](https://github.com/Joji228/GreekReFlow) by [Joji228](https://github.com/Joji228), a fork of [GreekFlow](https://github.com/Tsasa2002/GreekFlow) that it was inspired by. Thanks to [@Tsasa2002](https://github.com/Tsasa2002).</sub>
