<p align="right">
  <b>English</b> | <a href="docs/README.el.md">Ελληνικά</a>
</p>

<p align="center">
  <img src="docs/images/logo.svg" width="88" alt="">
</p>

<h1 align="center">Greek AI Flow</h1>

<p align="center">
  <b>Type Greek and English without ever switching the keyboard.</b><br>
  <sub>A tiny AI model on your own PC fixes the wrong keyboard, accents, spelling and typos as you type, and can type what you say. Offline and free.</sub>
</p>

<p align="center">
  <b>New in 0.7.10:</b> after setup, a short walkthrough helps you set up spelling and dictation, and VoiceType is now called Dictation.
</p>

<p align="center">
  <a href="https://github.com/Joji228/GreekAIFlow/releases/latest/download/GreekAIFlow-Setup.exe"><img src="https://img.shields.io/github/v/release/Joji228/GreekAIFlow?style=for-the-badge&label=Download%20for%20Windows&logo=windows&logoColor=white&color=E2703A&labelColor=1F1A17" alt="Download Greek AI Flow for Windows"></a>
</p>

<p align="center">
  <img src="docs/images/hero.svg" width="900" alt="Greek AI Flow fixing three mixed Greek and English sentences as they are typed: wrong keyboard, missing accents and typos">
  <br><sub>Real output of the app's engine, key by key. Green words were fixed by themselves.</sub>
</p>

## What it does

- **Wrong keyboard.** `kalhm;era` → καλημέρα, `ηελλο` → hello.
- **Mixed text.** The English in *πάμε για coffee* stays English.
- **Accents, spelling and typos** *(optional)*. `θελω ενα καφε` → θέλω ένα καφέ, `το σπτι μου` → το σπίτι μου.
- **Private.** Runs on your CPU. Nothing you type or say leaves your PC.
- **Careful.** Skips web and e-mail addresses, tries to spot passwords, and leaves alone the apps and words you exclude.
- **Light.** 26 MB installed, about 35 to 75 MB of memory and next to no processor while you type.

## Dictation

Hold a key, talk, let go: your words are typed where the cursor is, in any program.

- **Greek and English**, also both in one sentence.
- **Your key.** Left Alt, another key, or a combination such as Ctrl+Win. Double-tap to talk without holding, **Esc** cancels.
- **Offline.** Download the speech models once (75 MB) in the **Dictation** tab and switch it on. While on, it uses about 150 MB of memory.

## Get started

1. [Download the setup](https://github.com/Joji228/GreekAIFlow/releases/latest/download/GreekAIFlow-Setup.exe) and run it. Windows 10 or 11, 64-bit, no administrator needed.
   Rather not install? The [zip](https://github.com/Joji228/GreekAIFlow/releases/latest/download/GreekAIFlow-win-x64.zip) runs as it is.
2. Add the **Greek** and **US English** keyboards in Windows.
3. Follow the short walkthrough, which also offers spelling and dictation. After that, just type: the app sits in the tray as **ρ**.

> [!NOTE]
> Windows SmartScreen may say **"Windows protected your PC"** because the app is not signed. To run it, click **More info → Run anyway**. Some antivirus programs may also hold a new version for a check the first time.

| Shortcut | What it does |
|---|---|
| **Double-click the ρ** | Settings, models, exceptions |
| **Ctrl+Alt+G** | Pause or resume |
| **Backspace twice** | Undo a fix |
| **Shift twice** | Swap the last word to the other language |

Greek spelling (accents, spelling and typos) is off until you turn it on, in the walkthrough or in **Models**; **Fix typos** comes on with it. Updates install from inside the app, which also offers newer models. Uninstall from **About**, or from Windows' list of apps if you used the setup.

## Models

| Model | For | Size |
|---|---|---|
| **Epsilon 1.1 Keyboard** | wrong keyboard, mixed text | 13 MB, built in |
| **Epsilon 2 Spellcheck** *(recommended)* | accents, spelling, typos | 16 MB download |
| **Epsilon 1.1 Spellcheck** | accents, spelling | 15 MB download |
| Epsilon 1 Keyboard | the previous keyboard model | 8 MB download |
| [TinyASR](https://huggingface.co/TelegramMessenger/TinyASR) *(not ours)* | speech, for Dictation | 75 MB download |

In tests Epsilon 2 Spellcheck fixes **43 of 100** real typos, or **67** with **Fix typos** on (1.1 Spellcheck: 14 and 58). Accents and spelling are about the same.

## Compared with GreekReFlow

<p align="center">
  <img src="docs/images/vs-greekreflow.png" width="780" alt="Sentences exactly right, Greek AI Flow against GreekReFlow: Greek typed on the English keyboard 99.8% and 98.7%, English typed on the Greek keyboard 99.7% and 95.6%, mixed sentences 79.1% and 55.1%, correct Greek left alone 99.9% and 99.4%, correct English left alone 99.9% and 99.7%">
</p>

<sub>2,000 sentences per test, typed key by key. [Method and all results](docs/DEVELOPMENT.md).</sub>

## License

Code [GPL-3.0](LICENSE) · models [CC BY-SA 4.0](models/LICENSE.md) · speech by [TinyASR](https://github.com/dkaraush/tinyasr) (GPL-3.0) and Silero VAD (MIT) · trained on Wikipedia, film subtitles and web text ([credits](docs/BUILD.md#data-credits)) · [build it yourself](docs/BUILD.md)

---

<sub>Inspired by [GreekReFlow](https://github.com/Joji228/GreekReFlow).</sub>
