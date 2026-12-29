//! The soft thump of a button, as the key starts a dictation and as it ends.
use std::f32::consts::TAU;
use std::sync::OnceLock;
use windows_sys::Win32::Media::Audio::{PlaySoundW, SND_ASYNC, SND_MEMORY, SND_NODEFAULT};

const RATE: u32 = 48000;

/// Down and up again, as WAV files in memory. Never freed: Windows reads them while it plays.
static SOUNDS: OnceLock<[Vec<u8>; 2]> = OnceLock::new();

/// `pitch` (Hz) is where it settles, `fade` (s) how fast it dies away, `loud` its peak (0-1).
fn thump(pitch: f32, fade: f32, loud: f32) -> Vec<f32> {
    let n = (RATE as f32 * 0.17) as usize;
    let mut phase = 0f32;
    let mut x: Vec<f32> = (0..n)
        .map(|i| {
            let t = i as f32 / RATE as f32;
            phase += TAU * (pitch + 1.5 * pitch * (-t / 0.016).exp()) / RATE as f32;
            // the octave above is what small laptop speakers can play of it
            let body = (phase.sin() + 0.3 * (2.0 * phase).sin()) * (1.0 - (-t / 0.001).exp()) * (-t / fade).exp();
            let click = 0.12 * (TAU * 1700.0 * t).sin() * (-t / 0.002).exp();
            (body + click) * ((n - i) as f32 / (n as f32 * 0.2)).min(1.0)
        })
        .collect();
    let top = x.iter().fold(0f32, |m, v| m.max(v.abs()));
    x.iter_mut().for_each(|v| *v *= loud / top);
    x
}

/// 16-bit mono.
fn wav(x: &[f32]) -> Vec<u8> {
    let bytes = x.len() as u32 * 2;
    let mut w = Vec::with_capacity(44 + bytes as usize);
    w.extend(b"RIFF");
    w.extend((36 + bytes).to_le_bytes());
    w.extend(b"WAVEfmt ");
    w.extend(16u32.to_le_bytes());
    w.extend([1u16, 1].iter().flat_map(|v| v.to_le_bytes()));
    w.extend([RATE, RATE * 2].iter().flat_map(|v| v.to_le_bytes()));
    w.extend([2u16, 16].iter().flat_map(|v| v.to_le_bytes()));
    w.extend(b"data");
    w.extend(bytes.to_le_bytes());
    w.extend(x.iter().flat_map(|v| ((v * 32767.0) as i16).to_le_bytes()));
    w
}

fn sounds() -> &'static [Vec<u8>; 2] {
    SOUNDS.get_or_init(|| [wav(&thump(72.0, 0.036, 0.5)), wav(&thump(92.0, 0.026, 0.34))])
}

fn play(wav: &'static [u8]) -> bool {
    unsafe { PlaySoundW(wav.as_ptr() as *const u16, std::ptr::null_mut(), SND_MEMORY | SND_ASYNC | SND_NODEFAULT) != 0 }
}

pub fn down() {
    play(&sounds()[0]);
}

pub fn up() {
    play(&sounds()[1]);
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn short_and_not_loud() {
        for w in sounds() {
            assert_eq!(u32::from_le_bytes(w[4..8].try_into().unwrap()) as usize + 8, w.len());
            let x: Vec<i16> = w[44..].chunks(2).map(|b| i16::from_le_bytes([b[0], b[1]])).collect();
            assert!(x.len() < RATE as usize / 5);
            assert!(x.iter().all(|v| v.unsigned_abs() <= 16384));
            assert!(x[0].abs() < 300 && x[x.len() - 1].abs() < 300); // no crackle at the ends
        }
    }

    /// Whether Windows takes such a file, with silence in it. THUMP_OUT: the folder to save the real ones in.
    #[test]
    #[ignore]
    fn plays() {
        assert!(play(wav(&vec![0.0; 4800]).leak()));
        std::thread::sleep(std::time::Duration::from_millis(200));
        if let Some(d) = std::env::var_os("THUMP_OUT") {
            for (n, w) in ["down.wav", "up.wav"].iter().zip(sounds()) {
                std::fs::write(std::path::Path::new(&d).join(n), w).unwrap();
            }
        }
    }
}
