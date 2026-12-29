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
        let other = if base == "el" { "en" } else { "el" };
        let total = pcm.len() as f32 / 16e3;
        let redo = |w: &Word| base == "el" && latin(w);
        let kept: Vec<&Word> = words.iter().filter(|w| !redo(w)).collect();
        let mut out = Vec::new();
        let mut from = 0f32;
        for i in 0..=kept.len() {
            let to = kept.get(i).map_or(total, |w| w.start);
            if to - from >= GAP {
                let cut = &pcm[((from - PAD).max(0.0) * 16e3) as usize..(((to + PAD) * 16e3) as usize).min(pcm.len())];
                let own = words.iter().filter(|w| redo(w) && w.start >= from - 0.01 && w.start < to);
                let mut new = if self.lid.speech(cut).is_some_and(|s| s.len() >= 4000) { self.words(cut, other, self.beam) } else { vec![] };
                if other == "el" {
                    new.retain(|w| !latin(w));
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
