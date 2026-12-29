# Licence of the models

The Epsilon models in this folder and on Kaggle (Epsilon 1, Epsilon 1 Big and the ones that follow) are released under the
**Creative Commons Attribution-ShareAlike 4.0 International** licence (CC BY-SA 4.0):
https://creativecommons.org/licenses/by-sa/4.0/

You may use, share and change them, also commercially, as long as you:

- **credit** Greek AI Flow (https://github.com/Joji228/GreekAIFlow), and
- **share** what you make from them under the same licence.

They learned from Greek and English text from Wikipedia (CC BY-SA) and from film and TV subtitles from OpenSubtitles,
through OPUS (P. Lison and J. Tiedemann, 2016, *OpenSubtitles2016: Extracting Large Parallel Corpora from Movie and TV
Subtitles*). Epsilon 2 Spellcheck also learned from FineWeb-2 and FineWeb web text (ODC-By 1.0,
https://huggingface.co/datasets/HuggingFaceFW), Greek news, tweets and reviews (see
[data credits](../docs/BUILD.md#data-credits)) and typing mistakes people fixed on Greek Wikipedia.
The models contain no copy of that text; the text is not redistributed.

`greek-words.gafw`, the list of words the typo search consults, was made from the text of the Greek Wikipedia
(https://el.wikipedia.org, CC BY-SA 4.0) by `tools/make_word_list.py` and is shared under the same licence.

The code of Greek AI Flow is under the GNU General Public License v3.0; see `LICENSE` in the repository root.
