//! Greek and English in one sentence. Each model writes nothing for the other language (or, the Greek one, English
//! in poor spelling), so one model hears everything and the other one the stretches the first left out.
use crate::engine::{DOUBT, Engine};
use tinyasr::{Transcription, Word};

/// A stretch of sound without words this long (s) is given to the other model, if there is speech in it.
const GAP: f32 = 0.32;
const PAD: f32 = 0.08;

fn latin(w: &Word) -> bool {
    let mut l = w.text.chars().filter(|c| c.is_alphabetic()).peekable();
    l.peek().is_some() && l.all(|c| (c as u32) < 0x250)
}

/// Greek endings people put on English words ("laptopάκι"): such a word is one word.
const ENDINGS: [&str; 6] = ["άκι", "ακι", "άρ", "αρ", "ιά", "ια"];

fn greek(c: char) -> bool {
    matches!(c as u32, 0x370..=0x3FF | 0x1F00..=0x1FFF)
}

/// The Greek model now and then forgets the space after an English word ("linkμε"): two words again.
fn unglue(words: Vec<Word>) -> Vec<Word> {
    let mut out = Vec::with_capacity(words.len());
    for w in words {
        let c: Vec<char> = w.text.chars().collect();
        let cut = (2..c.len()).find(|&i| c[i - 1].is_ascii_alphabetic() && c[i - 2].is_ascii_alphabetic() && greek(c[i]));
        match cut {
            Some(i) if !ENDINGS.iter().any(|e| c[i..].iter().collect::<String>().starts_with(e)) => {
                let at = w.start + (w.end - w.start) * i as f32 / c.len() as f32;
                out.push(Word { text: c[..i].iter().collect(), end: at, ..w.clone() });
                out.push(Word { text: c[i..].iter().collect(), start: at, join: false, ..w });
            }
            _ => out.push(w),
        }
    }
    out
}

/// A stretch given to the other model ends where the next word begins, and from the first sound of that word the model
/// may guess one of its own ("my yellow γιαγιά"). Such a guess has far too little time (s) for its letters.
const LETTER: f32 = 0.036;

/// Drops those guesses from the end of `new`; `to`: where the next word begins.
fn unguess(new: &mut Vec<Word>, to: f32) {
    while new.last().is_some_and(|w| to - w.start < LETTER * w.text.chars().filter(|c| c.is_alphabetic()).count() as f32) {
        new.pop();
    }
}

impl Engine {
    pub fn words(&self, pcm: &[f32], lang: &str, beam: usize) -> Vec<Word> {
        let Ok(mut t) = Transcription::new(self.models(lang), lang, beam) else { return vec![] };
        t.push(pcm);
        t.finish();
        t.flatten().collect()
    }

    /// Which model hears everything: the Greek one unless this is plainly English.
    pub fn base(&self, pcm: &[f32]) -> Option<(&'static str, f32)> {
        let (l, p) = self.lid.detect(pcm, &crate::engine::LANGS)?;
        Some((if l == "en" && p >= DOUBT { "en" } else { "el" }, p))
    }

    /// `words`: what the `base` model wrote for `pcm` (times from its start). The rest comes from the other model.
    pub fn fill(&self, pcm: &[f32], words: Vec<Word>, base: &str) -> Vec<Word> {
        let words = unglue(words);
        let other = if base == "el" { "en" } else { "el" };
        let total = pcm.len() as f32 / 16e3;
        let redo = |w: &Word| base == "el" && latin(w);
        let kept: Vec<&Word> = words.iter().filter(|w| !redo(w)).collect();
        let mut out = Vec::new();
        let mut from = 0f32;
        for i in 0..=kept.len() {
            let to = kept.get(i).map_or(total, |w| w.start);
            if to - from >= GAP {
                let at = |s: f32| ((s.max(0.0) * 16e3) as usize).min(pcm.len()); // a word's time may pass the sound's
                let cut = &pcm[at(from - PAD)..at(to + PAD)];
                let own = words.iter().filter(|w| redo(w) && w.start >= from - 0.01 && w.start < to);
                let mut new = if self.lid.speech(cut).is_some_and(|s| s.len() >= 4000) { self.words(cut, other, self.beam) } else { vec![] };
                if other == "el" {
                    new.retain(|w| !latin(w));
                }
                if i < kept.len() {
                    unguess(&mut new, to - (from - PAD).max(0.0));
                }
                if new.is_empty() {
                    out.extend(own.cloned());
                } else {
                    for w in &mut new {
                        w.start += (from - PAD).max(0.0);
                        w.end += (from - PAD).max(0.0);
                    }
                    join(&mut out, new, i < kept.len());
                }
            } else {
                out.extend(words.iter().filter(|w| redo(w) && w.start >= from - 0.01 && w.start < to).cloned());
            }
            if let Some(w) = kept.get(i) {
                out.push((*w).clone());
                from = w.end.max(from);
            }
        }
        out
    }
}

/// Speech without any words for this long (s) is tried once more.
const LOST: f32 = 1.0;

impl Engine {
    /// Now and then a model writes nothing for a stretch of plain speech. Heard again on its own and in one piece, it
    /// mostly does. `words`: all that both models wrote for `pcm`. `level`: how loud the words so far were (0: none
    /// yet); a much quieter voice is somebody else's and was left out rightly.
    pub fn rescue(&self, pcm: &[f32], words: Vec<Word>, base: &str, forced: bool, level: f32) -> Vec<Word> {
        let total = pcm.len() as f32 / 16e3;
        let mut out: Vec<Word> = Vec::with_capacity(words.len());
        let mut from = 0f32;
        let mut words = words.into_iter().peekable();
        loop {
            let to = words.peek().map_or(total, |w| w.start);
            if to - from >= LOST {
                let new = self.again(pcm, from, to, base, forced, level);
                if !new.is_empty() {
                    join(&mut out, new, words.peek().is_some());
                }
            }
            let Some(w) = words.next() else { return out };
            from = end(&w).max(from);
            out.push(w);
        }
    }

    fn again(&self, pcm: &[f32], from: f32, to: f32, base: &str, forced: bool, level: f32) -> Vec<Word> {
        let at = |s: f32| ((s.max(0.0) * 16e3) as usize).min(pcm.len());
        let Some(speech) = self.lid.speech(&pcm[at(from)..at(to)]).filter(|s| s.len() >= 9600 && crate::rms(s) >= level * 0.6) else { return vec![] };
        let enough = (speech.len() as f32 / 16e3).max(1.0) as usize; // people say 2-3 words a second
        let other = if base == "el" { "en" } else { "el" };
        let (mut best, t0) = (vec![], std::time::Instant::now());
        // whether a model stays silent depends on where the sound begins: as it is, with a little of what came before,
        // and without its beginning
        for lang in [base, other].into_iter().take(if forced { 1 } else { 2 }) {
            for shift in [-PAD, -1.0, 0.2, 0.7, 1.5, 2.3] {
                if t0.elapsed().as_secs_f32() > 1.2 {
                    return best; // nobody waits longer for this
                }
                let start = (from + shift).max(0.0);
                if to - start < 0.6 || shift == -1.0 && from < 0.1 {
                    continue;
                }
                let mut new = self.words(&pcm[at(start)..at(to + PAD)], lang, self.beam);
                for w in &mut new {
                    w.start += start;
                    w.end += start;
                }
                new.retain(|w| { let m = (w.start + end(w)) / 2.0; m > from && m < to && (lang == base || base == "el" || !latin(w)) });
                if new.len() >= enough {
                    return new;
                }
                if new.len() > best.len() {
                    best = new;
                }
            }
        }
        best
    }
}

/// Where a word ends at the latest: the last word before a stretch the model is silent about is given all of it.
fn end(w: &Word) -> f32 {
    w.end.min(w.start + 0.5 + 0.1 * w.text.chars().count() as f32)
}

/// Adds a piece the other model wrote as a sentence of its own to the middle of a sentence.
fn join(out: &mut Vec<Word>, mut new: Vec<Word>, more: bool) {
    if let (true, Some(w)) = (more, new.last_mut()) {
        w.text = w.text.trim_end_matches(['.', '…']).into();
    }
    if let (Some(p), Some(w)) = (out.last_mut(), new.first_mut()) {
        if w.start - p.end < 0.6 {
            p.text = p.text.trim_end_matches(['.', '…']).into(); // spoken on without a pause
        }
        let sentence = p.text.ends_with(['.', '?', '!', ';']);
        let name = w.text == "I" || w.text.starts_with("I'") || w.text.chars().skip(1).any(|c| c.is_uppercase());
        if !sentence && !name {
            w.text = w.text.to_lowercase();
        }
    }
    out.extend(new);
}

/// The same for the live text, where both models already listen: `other`'s words where `words` has none.
/// `now`: seconds heard so far.
pub fn weave(words: Vec<Word>, mut other: Vec<Word>, base: &str, now: f32) -> Vec<Word> {
    let words = unglue(words);
    other = unglue(other);
    let redo = |w: &Word| base == "el" && latin(w);
    if base == "en" {
        other.retain(|w| !latin(w));
    }
    let kept: Vec<&Word> = words.iter().filter(|w| !redo(w)).collect();
    let mut out = Vec::new();
    let mut from = 0f32;
    for i in 0..=kept.len() {
        let to = kept.get(i).map_or(now, |w| w.start);
        let inside = |w: &&Word| { let m = (w.start + w.end) / 2.0; m >= from && m < to };
        // at the end the main model may only be a little late: its own words come first
        let ripe = |w: &&Word| i < kept.len() || now - w.start > 1.1;
        let new: Vec<Word> = if to - from >= GAP { other.iter().filter(inside).filter(ripe).cloned().collect() } else { vec![] };
        if new.is_empty() {
            out.extend(words.iter().filter(|w| redo(w)).filter(inside).cloned());
        } else {
            join(&mut out, new, i < kept.len());
        }
        if let Some(w) = kept.get(i) {
            out.push((*w).clone());
            from = w.end.max(from);
        }
    }
    out
}

#[cfg(test)]
mod tests {
    use super::*;

    fn word(text: &str, start: f32, end: f32) -> Word {
        Word { text: text.into(), start, end, join: false }
    }

    fn texts(w: &[Word]) -> Vec<&str> {
        w.iter().map(|w| w.text.as_str()).collect()
    }

    #[test]
    fn a_forgotten_space_comes_back() {
        let w = unglue(vec![word("το", 0.0, 0.2), word("linkμε", 0.2, 0.8), word("laptopάκι", 1.0, 1.6), word("γιαγιά.", 1.6, 2.0)]);
        assert_eq!(texts(&w), ["το", "link", "με", "laptopάκι", "γιαγιά."]);
        assert!(w[1].end == w[2].start && w[2].end == 0.8);
    }

    #[test]
    fn a_guess_from_the_next_word_goes() {
        let mut w = vec![word("to", 0.8, 1.0), word("my", 1.0, 1.2), word("yellow", 1.4, 1.44)];
        unguess(&mut w, 1.5);
        assert_eq!(texts(&w), ["to", "my"]);
        let mut w = vec![word("safety", 1.72, 2.0)];
        unguess(&mut w, 2.04);
        assert_eq!(texts(&w), ["safety"]);
    }
}
