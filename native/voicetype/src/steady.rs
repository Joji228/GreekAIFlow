//! Keeps the live text calm. The quick models change their minds about the newest words several times a second; typing
//! every guess means deleting and typing again all the time.
use crate::engine::append;
use tinyasr::Word;

/// A new word is written once a second guess has it too and it has stood this long (s): a guess is mostly wrong in its
/// newest words only, and the next one comes after about 0.65 s.
const SURE: f32 = 0.5;
/// ... or once nothing has changed about it for this long.
const STILL: f32 = 1.0;
/// ... or at once if this much sound (s) was already heard after it.
const PAST: f32 = 1.2;
/// Written words that turn out wrong are corrected at once if that erases no more letters than this.
const LITTLE: usize = 24;
/// Further back, only if most of what follows is wrong too, for this long (s): then it was the wrong language. A single
/// wrong word is left to the final text.
const WRONG: f32 = 1.2;

struct Guess {
    w: Word,
    /// When this word first came up, and in how many different guesses it has been.
    since: f32,
    times: u32,
}

#[derive(Default)]
pub struct Steady {
    shown: Vec<Word>,
    guess: Vec<Guess>,
    wrong_since: Option<f32>,
}

/// The word itself: capitals and punctuation come and go in the guesses and are left to the final text.
fn bare(w: &Word) -> String {
    w.text.chars().filter(|c| c.is_alphanumeric()).flat_map(char::to_lowercase).collect()
}

fn same(a: &Word, b: &Word) -> bool {
    (a.start - b.start).abs() < 0.6 && bare(a) == bare(b)
}

fn letters(w: &[Word]) -> usize {
    w.iter().map(|w| w.text.chars().count() + 1).sum()
}

fn unended(s: &str) -> &str {
    s.trim_end_matches(['.', ',', '…', '?', '!', ';', ':'])
}

impl Steady {
    /// The text to have on screen `now` seconds into the recording, given the newest guess.
    pub fn next(&mut self, guess: Vec<Word>, now: f32) -> String {
        if !guess.iter().eq(self.guess.iter().map(|g| &g.w)) {
            let old = std::mem::take(&mut self.guess);
            self.guess = guess.into_iter().map(|w| match old.iter().find(|o| same(&o.w, &w)) {
                Some(o) => Guess { w, since: o.since, times: o.times + 1 },
                None => Guess { w, since: now, times: 1 },
            }).collect();
        }
        let ready = |g: &&Guess| { let age = now - g.since; age >= STILL || g.since - g.w.end >= PAST || g.times > 1 && age >= SURE };
        let sure: Vec<Word> = self.guess.iter().take_while(ready).map(|g| g.w.clone()).collect();
        let agree = self.shown.iter().zip(&self.guess).take_while(|(s, g)| same(s, &g.w)).count();
        if agree == self.shown.len() {
            self.wrong_since = None;
            self.add(&sure, agree);
        } else if agree < self.guess.len() {
            let since = *self.wrong_since.get_or_insert(now);
            let end = self.shown.last().map_or(0.0, |w| w.end);
            let wrong = &self.shown[agree..];
            let right = wrong.iter().filter(|s| self.guess.iter().any(|g| same(s, &g.w))).count();
            let worth = letters(wrong) <= LITTLE || right * 2 < wrong.len() && now - since >= WRONG;
            // and only for text that reaches as far as what it replaces
            if worth && sure.len() > agree && sure.last().is_some_and(|w| w.end > end - 0.3) {
                self.shown.truncate(agree);
                self.wrong_since = None;
                self.add(&sure, agree);
                return self.text();
            }
            // the last word both have: what stands after it is replaced if it is little, whatever is wrong further back
            let both = (agree..self.shown.len()).rev().find_map(|k| Some((k + 1, sure.iter().rposition(|g| same(&self.shown[k], g))? + 1)));
            match both {
                Some((k, g)) if letters(&self.shown[k..]) <= LITTLE => {
                    if k == self.shown.len() || sure.len() > g && sure.last().is_some_and(|w| w.end > end - 0.3) {
                        self.shown.truncate(k);
                        self.add(&sure, g);
                    }
                }
                _ => {
                    let at = sure.iter().position(|w| w.start >= end - 0.05).unwrap_or(sure.len());
                    self.shown.extend_from_slice(&sure[at..]);
                }
            }
        }
        self.text()
    }

    fn text(&self) -> String {
        let mut out = String::new();
        append(&mut out, &self.shown);
        unended(&out).to_string()
    }

    /// Writes the words of `sure` from `at` on; the one before is the last one written.
    fn add(&mut self, sure: &[Word], at: usize) {
        if at >= sure.len() {
            return;
        }
        // its comma or full stop, now that something follows
        if let (Some(w), Some(g)) = (self.shown.last_mut(), at.checked_sub(1).map(|i| &sure[i])) {
            if unended(&g.text) == unended(&w.text) {
                w.text = g.text.clone();
            }
        }
        self.shown.extend_from_slice(&sure[at..]);
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::engine::{Dictation, Engine, read_wav, tidy};
    use std::fmt::Write;

    fn dir() -> std::path::PathBuf {
        std::env::var_os("VOICETYPE_TRACE").expect("VOICETYPE_TRACE").into()
    }

    /// Plays recordings to the live models at the speed this computer manages and writes down every guess.
    /// VOICETYPE_MODELS, VOICETYPE_CLIPS (folder), VOICETYPE_PLAY ("a+b,c": a then b, then c), VOICETYPE_TRACE (folder)
    #[test]
    #[ignore]
    fn record() {
        let var = |v: &str| std::env::var(v).expect(v);
        let e = Engine::load(var("VOICETYPE_MODELS").as_ref(), 4, 2).unwrap();
        for name in var("VOICETYPE_PLAY").split(',') {
            let x: Vec<f32> = name.split('+').flat_map(|c| read_wav(format!("{}/{c}.wav", var("VOICETYPE_CLIPS")).as_ref()).unwrap()).collect();
            let (mut d, mut fed, mut now, mut out) = (Dictation::new(&e, None, true), 0, 0f32, String::new());
            while fed < x.len() {
                now += 0.03;
                let t = std::time::Instant::now();
                let to = ((now * 16e3) as usize).min(x.len());
                d.push(&x[fed..to]);
                fed = to;
                d.step();
                now += (t.elapsed().as_secs_f32() - 0.03).max(0.0);
                write!(out, "{:.3}", d.seconds()).unwrap();
                for w in d.live_words() {
                    write!(out, "\t{}|{:.3}|{:.3}|{}", w.text.replace('|', ""), w.start, w.end, w.join).unwrap();
                }
                out.push('\n');
            }
            let last = d.finish().map_or(String::new(), |f| f.0);
            std::fs::write(dir().join(format!("{name}.trace")), format!("{last}\n{out}")).unwrap();
        }
    }

    /// One recording at its real speed, as in the app but without typing, to measure what it costs.
    /// The variables of `record`; VOICETYPE_STEADY=0: every guess as it comes.
    #[test]
    #[ignore]
    fn play() {
        let var = |v: &str| std::env::var(v).expect(v);
        let e = Engine::load(var("VOICETYPE_MODELS").as_ref(), 4, 2).unwrap();
        let steady = var("VOICETYPE_STEADY") != "0";
        let x = read_wav(format!("{}/{}.wav", var("VOICETYPE_CLIPS"), var("VOICETYPE_PLAY")).as_ref()).unwrap();
        let (mut d, mut s, mut fed, mut spent, mut calls) = (Dictation::new(&e, None, true), Steady::default(), 0, 0f64, 0);
        let t0 = std::time::Instant::now();
        while fed < x.len() {
            std::thread::sleep(std::time::Duration::from_millis(30));
            let to = ((t0.elapsed().as_secs_f64() * 16e3) as usize).min(x.len());
            d.push(&x[fed..to]);
            fed = to;
            d.step();
            let w = d.live_words();
            let t = std::time::Instant::now();
            let text = if steady { s.next(w, d.seconds()) } else { let mut o = String::new(); append(&mut o, &w); tidy(&o) };
            std::hint::black_box(text);
            spent += t.elapsed().as_secs_f64();
            calls += 1;
        }
        let t = std::time::Instant::now();
        let text = d.finish().unwrap().0;
        println!("RESULT text step {:.1} us each, {calls} times; finished {} ms after release; {text}", spent * 1e6 / calls as f64, t.elapsed().as_millis());
    }

    /// Letters erased, times something was erased, letters erased by the final text, seconds the text is behind.
    fn cost(trace: &str, show: &mut dyn FnMut(Vec<Word>, f32) -> String) -> [f32; 4] {
        let mut lines = trace.lines();
        let last: Vec<char> = lines.next().unwrap().chars().collect();
        let (mut on, mut c, mut n) = (Vec::<char>::new(), [0f32; 4], 0f32);
        let erase = |on: &[char], t: &[char]| (on.len() - on.iter().zip(t).take_while(|(a, b)| a == b).count()) as f32;
        for l in lines {
            let mut f = l.split('\t');
            let now: f32 = f.next().unwrap().parse().unwrap();
            let words: Vec<Word> = f.map(|w| {
                let p: Vec<&str> = w.split('|').collect();
                Word { text: p[0].into(), start: p[1].parse().unwrap(), end: p[2].parse().unwrap(), join: p[3] == "true" }
            }).collect();
            if now < 0.7 {
                continue;
            }
            let newest = words.last().map_or(0.0, |w| w.end);
            let count = words.len() as f32;
            let t: Vec<char> = show(words, now).chars().collect();
            if t.is_empty() {
                continue;
            }
            let gone = erase(&on, &t);
            c[0] += gone;
            c[1] += (gone > 0.0) as u8 as f32;
            let behind = count - t.iter().collect::<String>().split_whitespace().count() as f32;
            c[3] += if newest > 0.0 { behind } else { 0.0 };
            n += 1.0;
            on = t;
        }
        if std::env::var_os("SHOW").is_some() {
            println!("  live:  {}\n  final: {}", on.iter().collect::<String>(), last.iter().collect::<String>());
        }
        c[2] = erase(&on, &last);
        c[3] /= n.max(1.0);
        c
    }

    /// "0.8 there 1.0 were": words and when they start.
    fn guess(s: &str) -> Vec<Word> {
        let f: Vec<&str> = s.split(' ').collect();
        f.chunks(2).map(|c| { let start = c[0].parse().unwrap(); Word { text: c[1].into(), start, end: start + 0.2, join: false } }).collect()
    }

    #[test]
    fn waits_for_a_second_guess_and_keeps_what_stands() {
        let mut s = Steady::default();
        assert_eq!(s.next(guess("1.0 there 1.3 were 1.6 no 1.9 doubt."), 2.2), "");
        // the newest word was wrong and was never written
        assert_eq!(s.next(guess("1.0 there 1.3 were 1.6 no 1.9 damages 2.4 required."), 2.8), "there were no");
        assert_eq!(s.next(guess("1.0 there 1.3 were 1.6 no 1.9 damages 2.4 reported."), 3.4), "there were no damages");
        let line = |second: &str| guess(&format!("1.0 there 1.3 {second} 1.6 no 1.9 damages 2.4 reported 2.9 in 3.2 the 3.5 nation."));
        s.next(line("were"), 4.0);
        assert_eq!(s.next(line("were"), 5.1), "there were no damages reported in the nation");
        // one word far back turns out different: not worth erasing the line
        s.next(line("where"), 5.8);
        assert_eq!(s.next(line("where"), 9.0), "there were no damages reported in the nation");
        // the newest one: corrected
        let t = "1.0 there 1.3 were 1.6 no 1.9 damages 2.4 reported 2.9 in 3.2 the 3.5 region.";
        s.next(guess(t), 9.6);
        assert_eq!(s.next(guess(t), 10.7), "there were no damages reported in the region");
    }

    #[test]
    #[ignore]
    fn compare() {
        let mut sum = [[0f32; 4]; 2];
        let mut files: Vec<_> = std::fs::read_dir(dir()).unwrap().map(|f| f.unwrap().path()).filter(|p| p.extension().is_some_and(|e| e == "trace")).collect();
        files.sort();
        for p in &files {
            let t = std::fs::read_to_string(p).unwrap();
            let mut s = Steady::default();
            let before = cost(&t, &mut |w, _| { let mut o = String::new(); append(&mut o, &w); tidy(&o) });
            let after = cost(&t, &mut |w, now| s.next(w, now));
            println!("{:<22} erased {:>4} in {:>2} -> {:>3} in {:>2}   at the end {:>3} -> {:>3}   words behind {:.1} -> {:.1}", p.file_stem().unwrap().to_string_lossy(), before[0], before[1], after[0], after[1], before[2], after[2], before[3], after[3]);
            for i in 0..4 {
                sum[0][i] += before[i];
                sum[1][i] += after[i];
            }
        }
        println!("all: {:?} -> {:?} ({} recordings)", sum[0], sum[1], files.len());
    }
}
