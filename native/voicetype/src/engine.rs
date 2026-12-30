//! Speech recognition: the Greek and English tinyasr models plus the language detector.
use std::path::Path;
use tinyasr::{Models, Options, Transcription, Word, lid};

pub const LANGS: [&str; 2] = ["el", "en"];

pub struct Engine {
    pub el: Models,
    pub en: Models,
    pub lid: lid::Model,
    pub beam: usize,
}

impl Engine {
    /// `calm`: threads while the key is held, when nobody waits; `threads`: after it, for the final text.
    pub fn load(dir: &Path, threads: usize, calm: usize) -> Result<Engine, String> {
        let vad = dir.join("silero_vad.onnx");
        let load = |f: &str| -> Result<Models, String> {
            let mut m = Models::load_file(dir.join(f), &vad).map_err(|e| format!("{f}: {e}"))?;
            m.set_threads(threads);
            m.set_calm_threads(calm);
            Ok(m)
        };
        let el = load("el.tzf")?;
        let en = load("en-ru-uk.tzf")?;
        let mut lid = lid::Model::from_file(dir.join("tinylid.bin")).map_err(|e| format!("tinylid.bin: {e}"))?;
        lid.set_vad(&std::fs::read(&vad).map_err(|e| e.to_string())?)?;
        lid.set_threads(threads);
        let beam = std::env::var("VOICETYPE_BEAM").ok().and_then(|b| b.parse().ok()).unwrap_or(tinyasr::DEFAULT_BEAM);
        Ok(Engine { el, en, lid, beam })
    }

    pub fn models(&self, lang: &str) -> &Models {
        if lang == "el" { &self.el } else { &self.en }
    }

    fn calm(&self, on: bool) {
        self.el.set_calm(on);
        self.en.set_calm(on);
    }

    pub fn live(&self, lang: &str) -> Result<tinyasr::Session<'_>, String> {
        let t0 = std::time::Instant::now();
        let clock: Box<dyn Fn() -> f64> = Box::new(move || t0.elapsed().as_secs_f64());
        tinyasr::Session::new(self.models(lang), lang, Options { clock: Some(clock), low_cpu: true, beam: 1, ..Default::default() })
    }
}

pub fn append(out: &mut String, words: &[Word]) {
    for w in words {
        if !out.is_empty() && !w.join {
            out.push(' ');
        }
        out.push_str(&w.text);
    }
}

/// 16 kHz mono samples of a WAV file (for tests).
pub fn read_wav(p: &Path) -> Option<Vec<f32>> {
    let b = std::fs::read(p).ok()?;
    let int = |i: usize| Some(u32::from_le_bytes(b.get(i..i + 4)?.try_into().ok()?));
    let (mut i, mut kind, mut ch) = (12, (1, 16), 1);
    while let Some(n) = int(i + 4) {
        let n = n as usize;
        let d = &b[i + 8..(i + 8 + n).min(b.len())];
        match &b[i..i + 4] {
            b"fmt " => {
                if int(i + 12)? != 16000 {
                    return None;
                }
                (kind, ch) = ((d[0], d[14]), d[2] as usize);
            }
            b"data" => {
                let s: Vec<f32> = match kind.1 {
                    32 => d.chunks_exact(4).map(|c| f32::from_le_bytes(c.try_into().unwrap())).collect(),
                    16 => d.chunks_exact(2).map(|c| i16::from_le_bytes(c.try_into().unwrap()) as f32 / 32768.0).collect(),
                    _ => return None,
                };
                return Some(s.chunks_exact(ch).map(|c| c[0]).collect());
            }
            _ => {}
        }
        i += 8 + n + (n & 1);
    }
    None
}

/// Seconds of recording after which the main language is (re)checked while the key is held.
const CHECKS: [f32; 4] = [1.2, 2.5, 5.0, 10.0];
/// "English" with a lower detector score than this may be Greek, or both mixed (see mix.rs).
pub const DOUBT: f32 = 0.5;

/// Words written while the key is held, by one model.
struct Live<'e> {
    s: tinyasr::Session<'e>,
    done: Vec<Word>,
    open: Vec<Word>,
}

/// One key press: audio goes in while it is held, finished sentences are decoded on the way, so little is left to do
/// when the key is released.
pub struct Dictation<'e> {
    e: &'e Engine,
    audio: Vec<f32>,
    forced: bool,
    score: f32,
    /// The model that hears everything; the other one fills in what it leaves out.
    base: Option<&'static str>,
    checks: usize,
    checked_at: usize,
    exact: Option<Transcription<'e>>,
    exact_fed: usize,
    text: String,
    filled_to: f32,
    /// The sound under the words so far: sum of squares, samples.
    level: (f32, f32),
    live: Vec<(&'static str, Live<'e>)>,
    live_fed: usize,
}

impl<'e> Dictation<'e> {
    pub fn new(e: &'e Engine, forced: Option<&'static str>, want_live: bool) -> Self {
        let live = LANGS.into_iter().filter(|l| want_live && forced.is_none_or(|f| f == *l));
        let live = live.filter_map(|l| Some((l, Live { s: e.live(l).ok()?, done: vec![], open: vec![] }))).collect();
        Dictation {
            e, audio: Vec::new(), forced: forced.is_some(), score: 0.0, base: forced, checks: 0, checked_at: 0,
            exact: None, exact_fed: 0, text: String::new(), filled_to: 0.0, level: (0.0, 0.0), live, live_fed: 0,
        }
    }

    pub fn seconds(&self) -> f32 {
        self.audio.len() as f32 / 16e3
    }

    pub fn push(&mut self, pcm: &[f32]) {
        self.audio.extend_from_slice(pcm);
    }

    fn check(&mut self) {
        self.checked_at = self.audio.len();
        let Some((l, p)) = self.e.base(&self.audio) else { return };
        self.score = p;
        if self.base != Some(l) {
            self.base = Some(l);
            self.exact = None;
            self.exact_fed = 0;
            self.text.clear();
            self.filled_to = 0.0;
            self.level = (0.0, 0.0);
        }
    }

    /// Does the work waiting for the audio so far.
    pub fn step(&mut self) {
        self.e.calm(true);
        if !self.forced {
            let due = CHECKS.iter().take_while(|&&s| self.seconds() >= s).count();
            if due > self.checks {
                self.checks = due;
                self.check();
            }
        }
        for (_, l) in &mut self.live {
            for e in l.s.push(&self.audio[self.live_fed..]) {
                match e {
                    tinyasr::Event::Commit(w) => l.done.extend(w),
                    tinyasr::Event::Partial { open, tail } => {
                        l.open = open;
                        l.open.extend(tail);
                    }
                    _ => {}
                }
            }
        }
        self.live_fed = self.audio.len();
        if let Some(b) = self.base {
            self.decode(b, false);
        }
    }

    fn decode(&mut self, base: &str, last: bool) {
        if self.exact.is_none() {
            self.exact = Transcription::new(self.e.models(base), base, self.e.beam).ok();
        }
        let Some(t) = &mut self.exact else { return };
        t.push(&self.audio[self.exact_fed..]);
        self.exact_fed = self.audio.len();
        if last {
            t.finish();
        }
        let mut words: Vec<Word> = t.flatten().collect();
        if last || !words.is_empty() {
            // what the other model hears between these words
            let from = self.filled_to;
            let to = if last { self.seconds() } else { words.last().map_or(from, |w| w.end) };
            for w in &mut words {
                w.start -= from;
                w.end -= from;
            }
            let a = ((from * 16e3) as usize).min(self.audio.len()); // a word's end may pass the sound's
            let b = ((to * 16e3) as usize).clamp(a, self.audio.len());
            if !self.forced {
                words = self.e.fill(&self.audio[a..b], words, base);
            }
            let pcm = &self.audio[a..b];
            for w in &words {
                let (s, e) = ((w.start.max(0.0) * 16e3) as usize, (w.end.min(w.start + 0.5) * 16e3) as usize);
                if s < e && e <= pcm.len() {
                    self.level.0 += pcm[s..e].iter().map(|v| v * v).sum::<f32>();
                    self.level.1 += (e - s) as f32;
                }
            }
            let level = (self.level.0 / self.level.1.max(1.0)).sqrt();
            words = self.e.rescue(pcm, words, base, self.forced, level);
            self.filled_to = to;
        }
        append(&mut self.text, &words);
    }

    /// The words so far, quick and not final.
    pub fn live_words(&self) -> Vec<Word> {
        let of = |lang: &str| -> Vec<Word> {
            self.live.iter().filter(|l| l.0 == lang).flat_map(|l| l.1.done.iter().chain(&l.1.open).cloned()).collect()
        };
        let Some(base) = self.base else { return vec![] };
        if self.forced { of(base) } else { crate::mix::weave(of(base), of(if base == "el" { "en" } else { "el" }), base, self.seconds()) }
    }

    /// The key was released. None: nothing was said.
    pub fn finish(mut self) -> Option<(String, &'static str, f32)> {
        self.live.clear();
        self.e.calm(false);
        let grown = self.audio.len() as f32 > self.checked_at as f32 * 1.25;
        if !self.forced && (self.base.is_none() || (self.checked_at < 160_000 && grown)) {
            self.check();
        }
        let base = self.base?;
        self.decode(base, true);
        let text = tidy(&self.text);
        (!text.is_empty()).then_some((text, base, self.score))
    }
}

/// An unfinished sentence is written "word...": without the dots here.
pub fn tidy(s: &str) -> String {
    s.trim().trim_end_matches("...").trim_end_matches('…').trim_end().to_string()
}
