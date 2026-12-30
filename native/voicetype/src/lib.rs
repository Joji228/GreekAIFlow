//! VoiceType: hold a key (left Alt at first), speak Greek or English or both, let go. The app (C#) owns the keyboard hook, the settings
//! and the model files; this library has the microphone, the recognition, the typing and the pill on the screen.
mod engine;
mod keys;
mod mic;
mod mix;
mod pill;
mod sound;
mod steady;
#[cfg(test)]
mod audit;

use engine::{Dictation, Engine};
use keys::Cmd;
use pill::Show;
use std::panic::{AssertUnwindSafe, catch_unwind};
use std::path::PathBuf;
use std::sync::Mutex;
use std::sync::atomic::{AtomicBool, AtomicU8, Ordering::*};
use std::sync::mpsc::{Receiver, channel};
use std::time::{Duration, Instant};

pub(crate) fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain([0]).collect()
}

/// What the app is told, from this library's own threads: (event, milliseconds or 0).
type Events = extern "C" fn(i32, i32);
const READY: i32 = 1;
const FAILED: i32 = 2;
const NO_MICROPHONE: i32 = 3;
const SILENT: i32 = 4;
const TYPED: i32 = 5;
const MOVED: i32 = 6;
/// Nothing was said, or it was cancelled.
const NOTHING: i32 = 7;

/// 0: Greek and English, also mixed; 1: Greek; 2: English.
static LANGUAGE: AtomicU8 = AtomicU8::new(0);
static LIVE: AtomicBool = AtomicBool::new(true);
/// The thumps as it starts and stops listening.
static SOUND: AtomicBool = AtomicBool::new(true);
static LAST: Mutex<String> = Mutex::new(String::new());
static ERROR: Mutex<String> = Mutex::new(String::new());

/// Loads the models of `dir` in the background, then listens for the key. Speaks to the app through `events`.
///
/// # Safety
/// `dir` points to `len` UTF-16 units.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn vt_start(dir: *const u16, len: usize, events: Events) {
    let dir = PathBuf::from(String::from_utf16_lossy(unsafe { std::slice::from_raw_parts(dir, len) }));
    vt_stop();
    pill::start();
    let (tx, rx) = channel();
    let run = move || {
        // when the worker ends, its end of the channel is gone and left Alt is a normal key again
        if catch_unwind(AssertUnwindSafe(|| worker(&dir, rx, events))).is_err() {
            pill::show(Show::Hidden);
            *ERROR.lock().unwrap_or_else(|e| e.into_inner()) = "internal error".into();
            events(FAILED, 0);
        }
    };
    match std::thread::Builder::new().name("voicetype".into()).spawn(run) {
        Ok(_) => keys::connect(Some(tx)),
        Err(_) => events(FAILED, 0),
    }
}

/// Lets go of the key, the microphone and the models. Returns at once; the memory is free a moment later.
#[unsafe(no_mangle)]
pub extern "C" fn vt_stop() {
    keys::connect(None); // the worker ends when nobody can send to it
}

#[unsafe(no_mangle)]
pub extern "C" fn vt_settings(language: i32, live: i32, key: u32, mods: u32, double: i32, sound: i32) {
    keys::hold_with(key, mods, double != 0);
    LANGUAGE.store(language as u8, SeqCst);
    LIVE.store(live != 0, SeqCst);
    SOUND.store(sound != 0, SeqCst);
}

/// A key as the app's keyboard hook got it. 1: ours, goes no further. 3: that, and a dictation starts. 0: not ours.
#[unsafe(no_mangle)]
pub extern "C" fn vt_key(vk: u32, scan: u32, flags: u32, time: u32, down: i32) -> i32 {
    keys::handle(vk, scan, flags, time, down != 0)
}

/// The screen was locked or the PC is going to sleep: a dictation ends there, and every key counts as up.
#[unsafe(no_mangle)]
pub extern "C" fn vt_interrupt() {
    keys::interrupted();
}

/// The last dictation onto the clipboard. 0: there is none.
#[unsafe(no_mangle)]
pub extern "C" fn vt_copy_last() -> i32 {
    let s = LAST.lock().unwrap().clone();
    if s.is_empty() || !copy(&s) { 0 } else { 1 }
}

/// Why it failed, as UTF-16; returns the length.
///
/// # Safety
/// `to` has room for `room` units.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn vt_error(to: *mut u16, room: usize) -> usize {
    let u: Vec<u16> = ERROR.lock().unwrap_or_else(|e| e.into_inner()).encode_utf16().take(room).collect();
    unsafe { std::ptr::copy_nonoverlapping(u.as_ptr(), to, u.len()) };
    u.len()
}

fn copy(s: &str) -> bool {
    use windows_sys::Win32::System::{DataExchange::*, Memory::*};
    let u = wide(s);
    unsafe {
        if OpenClipboard(std::ptr::null_mut()) == 0 {
            return false;
        }
        EmptyClipboard();
        let h = GlobalAlloc(GMEM_MOVEABLE, u.len() * 2);
        let p = GlobalLock(h) as *mut u16;
        let ok = !p.is_null();
        if ok {
            std::ptr::copy_nonoverlapping(u.as_ptr(), p, u.len());
            GlobalUnlock(h);
            SetClipboardData(13, h as _); // CF_UNICODETEXT
        }
        CloseClipboard();
        ok
    }
}

/// The microphone, or in a test a WAV file played at its real speed.
enum Source<'a> {
    Mic(&'a mut mic::Mic),
    File(Vec<f32>, usize, Instant),
}

/// Starts recording, on a newly opened microphone if there is none yet or Windows prefers another one now.
fn listen(mic: &mut Option<mic::Mic>) -> Result<Source<'_>, String> {
    if let Some(f) = std::env::var_os("VOICETYPE_TEST_WAV") {
        return Ok(Source::File(engine::read_wav(f.as_ref()).ok_or("bad test file")?, 0, Instant::now()));
    }
    if !mic.as_mut().is_some_and(|m| m.current() && m.start().is_ok()) {
        *mic = None; // closed before the next one opens
        let mut m = mic::Mic::open()?;
        m.start()?;
        *mic = Some(m);
    }
    mic.as_mut().map(Source::Mic).ok_or("none".into())
}

impl Source<'_> {
    fn read(&mut self, out: &mut Vec<f32>) {
        match self {
            Source::Mic(m) => m.read(out),
            Source::File(x, at, t) => {
                let to = ((t.elapsed().as_secs_f64() * 16e3) as usize).clamp(*at, x.len());
                out.extend_from_slice(&x[*at..to]);
                *at = to;
            }
        }
    }
    fn wait(&self, ms: u32) {
        match self {
            Source::Mic(m) => m.wait(ms),
            Source::File(..) => std::thread::sleep(Duration::from_millis(ms as u64)),
        }
    }
    fn stop(&mut self, out: &mut Vec<f32>) {
        match self {
            Source::Mic(m) => m.stop(out),
            Source::File(..) => self.read(out),
        }
    }
}

/// Presses shorter than this are not dictation.
const MIN_SECONDS: f32 = 0.3;
const MAX_SECONDS: f32 = 600.0;
/// Hands-free, it ends by itself after this long without a voice (samples): it may have been forgotten.
const FORGOTTEN: usize = 60 * 16000;
/// Listens on after the key is released, at most this long, until it has been quiet for `TAIL_QUIET` samples (0.12 s).
const TAIL: Duration = Duration::from_millis(350);
const TAIL_QUIET: usize = 1920;

fn rms(x: &[f32]) -> f32 {
    (x.iter().map(|v| v * v).sum::<f32>() / x.len().max(1) as f32).sqrt()
}

/// How long it has been quiet, against the loudest so far.
#[derive(Default)]
struct Voice {
    top: f32,
    quiet: usize,
}

impl Voice {
    fn hear(&mut self, x: &[f32]) {
        for c in x.chunks(480) {
            let l = rms(c);
            self.top = self.top.max(l);
            self.quiet = if l > self.top * 0.08 && l > 0.0005 { 0 } else { self.quiet + c.len() };
        }
    }
}

fn worker(dir: &std::path::Path, rx: Receiver<Cmd>, events: Events) {
    let t = Instant::now();
    let e = match Engine::load(dir, 4, 2) {
        Ok(e) => e,
        Err(m) => {
            *ERROR.lock().unwrap() = m;
            return events(FAILED, 0);
        }
    };
    events(READY, t.elapsed().as_millis() as i32);
    let mut mic = mic::Mic::open().ok();
    let mut next = None;
    while let Some(c) = next.take().or_else(|| rx.recv().ok()) {
        match c {
            Cmd::Start => {
                let (event, ms) = record(&e, &rx, &mut mic);
                pill::show(Show::Hidden);
                if event == NO_MICROPHONE {
                    keys::ended();
                }
                events(event, ms);
            }
            // a device came or went: open again now, not at the next press
            Cmd::Devices => {
                // these come in bursts: one reopening for all, and a key press is not kept waiting
                while let Ok(c) = rx.recv_timeout(Duration::from_millis(500)) {
                    if !matches!(c, Cmd::Devices) {
                        next = Some(c);
                        break;
                    }
                }
                drop(mic.take()); // closed before the next one opens
                mic = mic::Mic::open().ok();
            }
            _ => {}
        }
    }
}

/// One press of the key, until it is released and the text stands where the cursor is.
fn record(e: &Engine, rx: &Receiver<Cmd>, mic: &mut Option<mic::Mic>) -> (i32, i32) {
    let t0 = Instant::now();
    let forced = match LANGUAGE.load(SeqCst) { 1 => Some("el"), 2 => Some("en"), _ => None };
    let live = LIVE.load(SeqCst);
    let Ok(mut src) = listen(mic) else { return (NO_MICROPHONE, 0) };
    let (mut first, mut retried, mut heard, mut thumped) = (false, false, 0f32, false);
    let mut d = Dictation::new(e, forced, live);
    let mut buf = Vec::new();
    let mut typist = keys::Typist::new();
    let mut steady = steady::Steady::default();
    let mut voice = Voice::default();
    loop {
        match rx.try_recv() {
            Ok(Cmd::Stop) => break,
            Ok(Cmd::Cancel) => {
                src.stop(&mut buf);
                typist.set("");
                return (NOTHING, 0);
            }
            // a shortcut after all, or switched off
            Ok(Cmd::Shortcut) | Err(std::sync::mpsc::TryRecvError::Disconnected) => {
                src.stop(&mut buf);
                return (NOTHING, 0);
            }
            _ => {}
        }
        src.wait(30);
        buf.clear();
        src.read(&mut buf);
        first |= !buf.is_empty();
        // an open microphone can go dead, for example after the laptop slept
        if !first && !retried && t0.elapsed() > Duration::from_millis(700) {
            retried = true;
            if let Source::Mic(m) = &mut src {
                if let Ok(n) = mic::Mic::open().and_then(|mut n| n.start().map(|_| n)) {
                    **m = n;
                }
            }
        }
        heard = buf.iter().fold(heard, |m, v| m.max(v.abs()));
        if !buf.is_empty() {
            // only the newest 30 ms: an average over more hides the syllables
            let now = &buf[buf.len().saturating_sub(480)..];
            pill::LEVEL.store(rms(now).to_bits(), Relaxed);
            voice.hear(&buf);
        }
        // not at once: Alt may be the start of a shortcut such as Alt+Tab
        if t0.elapsed() > Duration::from_millis(180) {
            pill::show(Show::Listening);
            if !std::mem::replace(&mut thumped, true) && SOUND.load(SeqCst) {
                sound::down();
            }
        }
        d.push(&buf);
        d.step();
        if live && typist.in_place() && t0.elapsed() > Duration::from_millis(700) {
            let t = steady.next(d.live_words(), d.seconds());
            if !t.is_empty() {
                typist.set(&t);
            }
        }
        if d.seconds() > MAX_SECONDS || (voice.quiet > FORGOTTEN && keys::free()) {
            keys::ended();
            break;
        }
    }
    let released = Instant::now();
    // the key is often let go within the last word: a little longer, but only while there is still a voice
    while voice.quiet < TAIL_QUIET && released.elapsed() < TAIL {
        src.wait(30);
        buf.clear();
        src.read(&mut buf);
        voice.hear(&buf);
        d.push(&buf);
    }
    buf.clear();
    src.stop(&mut buf);
    d.push(&buf);
    // only now: the microphone does not hear it any more
    if thumped && SOUND.load(SeqCst) {
        sound::up();
    }
    if d.seconds() < MIN_SECONDS {
        return (NOTHING, 0);
    }
    pill::show(Show::Working);
    let Some((text, ..)) = d.finish() else {
        typist.set("");
        return (if heard < 0.0005 { SILENT } else { NOTHING }, 0);
    };
    let placed = typist.set(&format!("{text} "));
    *LAST.lock().unwrap() = text;
    (if placed { TYPED } else { MOVED }, released.elapsed().as_millis() as i32)
}
