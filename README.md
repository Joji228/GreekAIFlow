# Developer test model

Test model for **developer mode** in Greek AI Flow. It is an experiment on the way to the next model, not a finished
model: the app's normal models are on the Models page and in the [releases](https://github.com/Joji228/GreekAIFlow/releases).

| File | What it is |
|---|---|
| `cc2-spellcheck.gafm` | CC2 Spellcheck: a spellcheck that also fixes typos (missing, extra or wrong letters), used in place of Epsilon 1.1 Spellcheck; the keyboard model stays (a 384 × 2 bidirectional GRU with keep, change and add-letter heads, 16 MB). SHA-256 `51eed6ba471649d9d2cf830f63ae383b52bdb330cc30509b7ef700ee8bb836e9` |

To try it (from 0.6.12): on the About page, click the version line 7 times. Then open the new Developer page, turn on the developer features and download it there.

The models are licensed under [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/).
