//! The small pill at the top of the screen whose bars move with the voice.
use std::ptr::{null, null_mut};
use std::sync::atomic::{AtomicIsize, AtomicU32, Ordering::*};
use std::sync::{Mutex, Once};
use windows_sys::Win32::Foundation::*;
use windows_sys::Win32::Graphics::Gdi::*;
use windows_sys::Win32::UI::HiDpi::GetDpiForWindow;
use windows_sys::Win32::UI::WindowsAndMessaging::*;

use crate::keys;

#[derive(Clone, Copy, PartialEq)]
pub enum Show {
    Hidden,
    Listening,
    Working,
}

/// How loud the microphone is now: the bits of an f32 (RMS).
pub static LEVEL: AtomicU32 = AtomicU32::new(0);
static STATE: Mutex<Show> = Mutex::new(Show::Hidden);
const TIMER: usize = 1;
const CHANGED: u32 = WM_APP + 1;

const W: f32 = 148.0;
const H: f32 = 40.0;
const GAP: f32 = 6.5; // from one bar to the next
const THICK: f32 = 1.75; // half a bar's width
const TALL: f32 = 12.0; // what loudness adds to half a bar's height
// the app's own colours
const BACK: [f32; 3] = [28.0, 23.0, 20.0];
const RIM: [f32; 3] = [74.0, 58.0, 48.0];
const ORANGE: [f32; 3] = [240.0, 120.0, 62.0];
const CREAM: [f32; 3] = [250.0, 232.0, 214.0];
const HALF: usize = 9; // bars on each side, the middle one shared
const STEP: usize = 3; // frames a sound takes from one bar to the next
/// Asked for a little under the system tick (15.6 ms), or Windows rounds it up to two.
const FRAME_MS: u32 = 15;

struct Anim {
    /// Height over the last frames, newest first: from the middle bar outwards.
    past: [f32; HALF * STEP],
    level: f32,
    /// The loudest lately, in dB: full height. Kept from one dictation to the next.
    peak: f32,
    /// 0 hidden to 1 shown: it fades in and out.
    seen: f32,
    frame: u32,
    at: POINT,
}
const QUIET: f32 = -32.0;
static ANIM: Mutex<Anim> = Mutex::new(Anim { past: [0.0; HALF * STEP], level: 0.0, peak: QUIET, seen: 0.0, frame: 0, at: POINT { x: 0, y: 0 } });

impl Anim {
    /// The next frame: the height of each bar, 0 to 1. Measured against the speaker's own loudness, so the bars move
    /// with the syllables both far from the microphone and right in front of it.
    fn step(&mut self, rms: f32, working: bool) -> [f32; HALF] {
        self.frame = self.frame.wrapping_add(1);
        let db = 20.0 * rms.max(1e-6).log10();
        let mut to = 0.0;
        if !working {
            self.peak = db.max(self.peak - 0.03).max(QUIET); // comes down 2 dB a second
            let floor = (self.peak - 24.0).max(-52.0);
            to = ((db - floor) / (self.peak - floor)).clamp(0.0, 1.0).powf(1.5);
        }
        self.level += (to - self.level) * if to > self.level { 0.5 } else { 0.18 };
        self.past.copy_within(0..HALF * STEP - 1, 1);
        self.past[0] = self.level;
        let t = self.frame as f32;
        std::array::from_fn(|i| {
            let x = i as f32;
            if working {
                return (self.past[i * STEP] * (1.0 - x * 0.06)).max(0.32 * (0.5 + 0.5 * (t * 0.12 - x * 0.8).sin()));
            }
            // a ripple running outwards: a long loud vowel moves too
            let ripple = 0.74 + 0.26 * (t * 0.2 - x * 1.3).sin();
            let rest = 0.05 + 0.05 * (t * 0.07 - x * 0.7).sin();
            (self.past[i * STEP] * (1.0 - x * 0.06) * ripple).max(rest)
        })
    }
}
static PILL: AtomicIsize = AtomicIsize::new(0);

fn hwnd() -> HWND {
    PILL.load(SeqCst) as HWND
}

/// Its window has a thread of its own, so a busy app does not hold it up.
pub fn start() {
    static ONCE: Once = Once::new();
    ONCE.call_once(|| {
        let _ = std::thread::Builder::new().name("voicetype pill".into()).spawn(run);
    });
}

fn run() {
    unsafe {
        let class = crate::wide("GreekAIFlow.VoicePill");
        let mut wc: WNDCLASSW = std::mem::zeroed();
        wc.lpfnWndProc = Some(proc);
        wc.lpszClassName = class.as_ptr();
        RegisterClassW(&wc);
        let ex = WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TRANSPARENT;
        let w = CreateWindowExW(ex, class.as_ptr(), null(), WS_POPUP, 0, 0, 10, 10, null_mut(), null_mut(), null_mut(), null());
        PILL.store(w as isize, SeqCst);
        let mut m: MSG = std::mem::zeroed();
        while GetMessageW(&mut m, null_mut(), 0, 0) > 0 {
            DispatchMessageW(&m);
        }
    }
}

unsafe extern "system" fn proc(hwnd: HWND, msg: u32, w: WPARAM, l: LPARAM) -> LRESULT {
    match msg {
        CHANGED => update(),
        WM_TIMER => draw(),
        WM_DEVICECHANGE => {
            keys::send(keys::Cmd::Devices);
        }
        WM_POWERBROADCAST if w == 0x12 => {
            keys::send(keys::Cmd::Devices); // awake again
        }
        _ => {}
    }
    unsafe { DefWindowProcW(hwnd, msg, w, l) }
}

pub fn show(s: Show) {
    let mut now = STATE.lock().unwrap();
    if *now != s {
        *now = s;
        unsafe { PostMessageW(hwnd(), CHANGED, 0, 0) };
    }
}

fn update() {
    let on = *STATE.lock().unwrap() != Show::Hidden;
    unsafe {
        let visible = IsWindowVisible(hwnd()) != 0;
        // when it is to go, draw() fades it out and hides it
        if on && !visible {
            let mut mi: MONITORINFO = std::mem::zeroed();
            mi.cbSize = size_of::<MONITORINFO>() as u32;
            GetMonitorInfoW(MonitorFromWindow(GetForegroundWindow(), MONITOR_DEFAULTTOPRIMARY), &mut mi);
            // moved there first: the size follows that screen's scaling
            SetWindowPos(hwnd(), HWND_TOPMOST, mi.rcWork.left, mi.rcWork.top, 10, 10, SWP_NOACTIVATE);
            let k = GetDpiForWindow(hwnd()) as f32 / 96.0;
            let at = POINT { x: (mi.rcWork.left + mi.rcWork.right - (W * k) as i32) / 2, y: mi.rcWork.top + (12.0 * k) as i32 };
            {
                let mut a = ANIM.lock().unwrap();
                *a = Anim { past: [0.0; HALF * STEP], level: 0.0, peak: a.peak, seen: 0.0, frame: 0, at };
            }
            draw();
            ShowWindow(hwnd(), SW_SHOWNOACTIVATE);
            SetTimer(hwnd(), TIMER, FRAME_MS, None);
        }
    }
}

/// Distance to a rounded box (negative: inside).
fn rounded(x: f32, y: f32, hw: f32, hh: f32) -> f32 {
    let r = hw.min(hh);
    let (qx, qy) = ((x.abs() - hw + r).max(0.0), (y.abs() - hh + r).max(0.0));
    (qx * qx + qy * qy).sqrt() - r
}

fn mix(a: [f32; 3], b: [f32; 3], t: f32) -> [f32; 3] {
    std::array::from_fn(|n| a[n] + (b[n] - a[n]) * t)
}

/// The pill's picture (premultiplied BGRA) at `k` pixels per unit.
fn paint(px: &mut [u32], w: i32, h: i32, k: f32, bars: &[f32; HALF], seen: f32) {
    // orange in the middle, cream and a little fainter towards the ends; a loud bar is brighter
    let ink: [([f32; 3], f32); HALF] = std::array::from_fn(|i| {
        let out = i as f32 / (HALF - 1) as f32;
        (mix(ORANGE, CREAM, (out * 0.85 + bars[i] * 0.15).min(1.0)), (1.0 - out * 0.45 + bars[i] * 0.25).min(1.0))
    });
    for y in 0..h {
        for x in 0..w {
            let (fx, fy) = ((x as f32 + 0.5 - w as f32 / 2.0) / k, (y as f32 + 0.5 - h as f32 / 2.0) / k);
            let cover = |d: f32| (0.5 - d * k).clamp(0.0, 1.0);
            let d = rounded(fx, fy, W / 2.0, H / 2.0);
            let body = cover(d);
            let at = y as usize * w as usize + x as usize;
            if body == 0.0 {
                px[at] = 0;
                continue;
            }
            let mut c = mix(BACK, RIM, (body - cover(d + 1.0)) * 0.9);
            let near = (fx.abs() / GAP).round() as i32;
            let away = |i: i32| rounded(fx.abs() - i as f32 * GAP, fy, THICK, THICK + TALL * bars[i as usize]);
            // the soft light around the bars
            for i in (near - 1).max(0)..=(near + 1).min(HALF as i32 - 1) {
                let b = bars[i as usize];
                c = mix(c, ORANGE, 0.30 * b * (-away(i).max(0.0) / 3.0).exp());
            }
            if near < HALF as i32 {
                let (ink, strong) = ink[near as usize];
                c = mix(c, ink, cover(away(near)) * strong);
            }
            let alpha = body * 0.96 * seen;
            let v = |n: usize| (c[n] * alpha).min(255.0) as u32;
            px[at] = ((alpha * 255.0) as u32) << 24 | v(0) << 16 | v(1) << 8 | v(2);
        }
    }
}

fn draw() {
    let state = *STATE.lock().unwrap();
    let mut a = ANIM.lock().unwrap();
    let hiding = state == Show::Hidden;
    a.seen = (a.seen + if hiding { -0.12 } else { 0.12 }).clamp(0.0, 1.0);
    if hiding && a.seen == 0.0 {
        unsafe {
            KillTimer(hwnd(), TIMER);
            ShowWindow(hwnd(), SW_HIDE);
        }
        return;
    }
    let bars = a.step(f32::from_bits(LEVEL.load(Relaxed)), state != Show::Listening);
    unsafe {
        let k = GetDpiForWindow(hwnd()) as f32 / 96.0;
        let (w, h) = ((W * k) as i32, (H * k) as i32);
        let mut bi: BITMAPINFO = std::mem::zeroed();
        bi.bmiHeader = BITMAPINFOHEADER { biSize: size_of::<BITMAPINFOHEADER>() as u32, biWidth: w, biHeight: -h, biPlanes: 1, biBitCount: 32, ..std::mem::zeroed() };
        let mut bits = null_mut();
        let dc = CreateCompatibleDC(null_mut());
        let bmp = CreateDIBSection(dc, &bi, DIB_RGB_COLORS, &mut bits, null_mut(), 0);
        if bmp.is_null() {
            DeleteDC(dc);
            return;
        }
        paint(std::slice::from_raw_parts_mut(bits as *mut u32, (w * h) as usize), w, h, k, &bars, a.seen);
        let old = SelectObject(dc, bmp as HGDIOBJ);
        let blend = BLENDFUNCTION { BlendOp: AC_SRC_OVER as u8, BlendFlags: 0, SourceConstantAlpha: 255, AlphaFormat: AC_SRC_ALPHA as u8 };
        // it slides down a little as it appears
        let at = POINT { x: a.at.x, y: a.at.y - ((1.0 - a.seen) * 6.0 * k) as i32 };
        UpdateLayeredWindow(hwnd(), null_mut(), &at, &SIZE { cx: w, cy: h }, dc, &POINT { x: 0, y: 0 }, 0, &blend, ULW_ALPHA);
        SelectObject(dc, old);
        DeleteObject(bmp as HGDIOBJ);
        DeleteDC(dc);
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    /// How far the bars move in a second of syllables (4 a second, 14 dB deep) whose loudest is `top` dB.
    fn movement(top: f32) -> (f32, f32) {
        let mut a = Anim { past: [0.0; HALF * STEP], level: 0.0, peak: QUIET, seen: 0.0, frame: 0, at: POINT { x: 0, y: 0 } };
        let mut seen = Vec::new();
        for f in 0..192 {
            let db = top - 7.0 + 7.0 * (f as f32 / 64.0 * 4.0 * std::f32::consts::TAU).sin();
            let bars = a.step(10f32.powf(db / 20.0), false);
            if f >= 64 {
                seen.push(bars);
            }
        }
        let swing = (0..HALF).map(|i| {
            let v = seen.iter().map(|b| b[i]);
            v.clone().fold(0.0, f32::max) - v.fold(1.0, f32::min)
        });
        (swing.clone().fold(1.0, f32::min), swing.fold(0.0, f32::max))
    }

    #[test]
    fn bars_move_near_and_far() {
        for top in [-3.0, -10.0, -18.0, -28.0] {
            let (least, most) = movement(top);
            println!("loudest {top} dB: bars swing {least:.2} to {most:.2} of the full height");
            assert!(least > 0.3, "{top} dB: {least}");
        }
    }

    #[test]
    fn silence_stays_low() {
        let mut a = Anim { past: [0.0; HALF * STEP], level: 0.0, peak: QUIET, seen: 0.0, frame: 0, at: POINT { x: 0, y: 0 } };
        for _ in 0..200 {
            assert!(a.step(0.0015, false).iter().all(|b| *b <= 0.11));
        }
    }

    /// Writes the wave as it moves to a recording, to look at it: raw pictures, one after the other.
    /// VOICETYPE_TEST_WAV=<wav> VOICETYPE_FRAMES=<file> cargo test --release frames -- --ignored
    #[test]
    #[ignore]
    fn frames() {
        let x = crate::engine::read_wav(std::env::var_os("VOICETYPE_TEST_WAV").unwrap().as_ref()).unwrap();
        let mut a = Anim { past: [0.0; HALF * STEP], level: 0.0, peak: QUIET, seen: 0.0, frame: 0, at: POINT { x: 0, y: 0 } };
        let (k, mut out) = (2.0, Vec::new());
        let (w, h) = ((W * k) as i32, (H * k) as i32);
        let mut px = vec![0u32; (w * h) as usize];
        for f in 0..320usize {
            let to = (f * 250 + 480).min(x.len());
            let now = &x[to - 480..to];
            let bars = a.step((now.iter().map(|v| v * v).sum::<f32>() / 480.0).sqrt(), f >= 256);
            a.seen = (a.seen + if f < 310 { 0.12 } else { -0.12 }).clamp(0.0, 1.0);
            if f % 2 == 0 {
                paint(&mut px, w, h, k, &bars, a.seen);
                out.extend(px.iter().flat_map(|p| p.to_le_bytes()));
            }
        }
        std::fs::write(std::env::var_os("VOICETYPE_FRAMES").unwrap(), out).unwrap();
        println!("{w} x {h}");
    }
}
