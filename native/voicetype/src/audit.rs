//! Measurements over many recordings, run by hand: cargo test --release audit:: -- --ignored
use crate::engine::{Dictation, Engine, read_wav};
use crate::steady::Steady;
use std::fmt::Write;
use std::time::{Duration, Instant};

fn var(v: &str) -> String {
    std::env::var(v).expect(v)
}

fn engine() -> Engine {
    Engine::load(var("VOICETYPE_MODELS").as_ref(), std::env::var("VOICETYPE_THREADS").map_or(4, |t| t.parse().unwrap()), std::env::var("VOICETYPE_CALM").map_or(2, |t| t.parse().unwrap())).unwrap()
}

/// When each word is said, by the model of its own language. AUDIT_LIST: lines "name<TAB>el|en<TAB>wav"; result in AUDIT_OUT.
#[test]
#[ignore]
fn times() {
    let (e, mut out) = (engine(), String::new());
    for l in std::fs::read_to_string(var("AUDIT_LIST")).unwrap().lines() {
        let f: Vec<&str> = l.split('\t').collect();
        write!(out, "{}", f[0]).unwrap();
        for w in e.words(&read_wav(f[2].as_ref()).unwrap(), f[1], e.beam) {
            write!(out, "\t{}|{:.2}|{:.2}", w.text, w.start, w.end).unwrap();
        }
        out.push('\n');
    }
    std::fs::write(var("AUDIT_OUT"), out).unwrap();
}

/// The final text of each recording as the app makes it, without live text. The language in the list may be "auto".
#[test]
#[ignore]
fn texts() {
    let (e, mut out) = (engine(), String::new());
    for l in std::fs::read_to_string(var("AUDIT_LIST")).unwrap().lines() {
        let f: Vec<&str> = l.split('\t').collect();
        let forced = match f[1] { "el" => Some("el"), "en" => Some("en"), _ => None };
        let mut d = Dictation::new(&e, forced, false);
        let x = read_wav(f[2].as_ref()).unwrap();
        // "name@seconds": let go then; AUDIT_TAIL: with the listening on
        let mut end = f[0].split_once('@').map_or(x.len(), |(_, s)| ((s.parse::<f32>().unwrap() * 16e3) as usize).min(x.len()));
        if std::env::var_os("AUDIT_TAIL").is_some() {
            let mut v = crate::Voice::default();
            v.hear(&x[..end]);
            let last = (end + crate::TAIL.as_millis() as usize * 16).min(x.len());
            while v.quiet < crate::TAIL_QUIET && end + 480 <= last {
                v.hear(&x[end..end + 480]);
                end += 480;
            }
        }
        for c in x[..end].chunks(1600) {
            d.push(c);
            d.step();
        }
        let (text, base, score) = d.finish().unwrap_or((String::new(), "-", 0.0));
        writeln!(out, "{}\t{base}\t{score:.2}\t{text}", f[0]).unwrap();
    }
    std::fs::write(var("AUDIT_OUT"), out).unwrap();
}

/// Recordings one after another at their real speed with live text, as in the app but without typing.
#[test]
#[ignore]
fn speed() {
    let t = Instant::now();
    let e = engine();
    println!("RESULT load {} ms", t.elapsed().as_millis());
    let live = var("AUDIT_LIVE") != "0";
    println!("RESULT ready");
    std::thread::sleep(Duration::from_millis(1500));
    println!("RESULT idle");
    for l in std::fs::read_to_string(var("AUDIT_LIST")).unwrap().lines() {
        let f: Vec<&str> = l.split('\t').collect();
        let x = read_wav(f[2].as_ref()).unwrap();
        let (mut d, mut s, mut fed, mut worst) = (Dictation::new(&e, None, live), Steady::default(), 0, 0f32);
        let t0 = Instant::now();
        while fed < x.len() {
            std::thread::sleep(Duration::from_millis(30));
            let to = ((t0.elapsed().as_secs_f64() * 16e3) as usize).min(x.len());
            d.push(&x[fed..to]);
            fed = to;
            let t = Instant::now();
            d.step();
            std::hint::black_box(s.next(d.live_words(), d.seconds()));
            worst = worst.max(t.elapsed().as_secs_f32());
        }
        let t = Instant::now();
        let n = d.finish().map_or(0, |r| r.0.split(' ').count());
        println!("RESULT {}\t{:.1}\t{}\t{:.0}\t{n}", f[0], x.len() as f32 / 16e3, t.elapsed().as_millis(), worst * 1e3);
    }
}
