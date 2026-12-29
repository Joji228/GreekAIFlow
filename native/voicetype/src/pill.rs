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

const W: f32 = 136.0;
const H: f32 = 36.0;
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
    frame: u32,
    at: POINT,
}
const QUIET: f32 = -32.0;
static ANIM: Mutex<Anim> = Mutex::new(Anim { past: [0.0; HALF * STEP], level: 0.0, peak: QUIET, frame: 0, at: POINT { x: 0, y: 0 } });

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
        if !on {
            KillTimer(hwnd(), TIMER);
            ShowWindow(hwnd(), SW_HIDE);
        } else if !visible {
            let mut mi: MONITORINFO = std::mem::zeroed();
            mi.cbSize = size_of::<MONITORINFO>() as u32;
            GetMonitorInfoW(MonitorFromWindow(GetForegroundWindow(), MONITOR_DEFAULTTOPRIMARY), &mut mi);
            // moved there first: the size follows that screen's scaling
            SetWindowPos(hwnd(), HWND_TOPMOST, mi.rcWork.left, mi.rcWork.top, 10, 10, SWP_NOACTIVATE);
            let k = GetDpiForWindow(hwnd()) as f32 / 96.0;
            let at = POINT { x: (mi.rcWork.left + mi.rcWork.right - (W * k) as i32) / 2, y: mi.rcWork.top + (12.0 * k) as i32 };
            {
                let mut a = ANIM.lock().unwrap();
                *a = Anim { past: [0.0; HALF * STEP], level: 0.0, peak: a.peak, frame: 0, at };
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

fn draw() {
    let working = *STATE.lock().unwrap() == Show::Working;
    let mut a = ANIM.lock().unwrap();
    let bars = a.step(f32::from_bits(LEVEL.load(Relaxed)), working);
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
        let px = std::slice::from_raw_parts_mut(bits as *mut u32, (w * h) as usize);
        let ink = if working { [122.0, 176.0, 255.0] } else { [255.0, 255.0, 255.0] };
        for y in 0..h {
            for x in 0..w {
                let (fx, fy) = ((x as f32 + 0.5 - w as f32 / 2.0) / k, (y as f32 + 0.5 - h as f32 / 2.0) / k);
                let cover = |d: f32| (0.5 - d * k).clamp(0.0, 1.0);
                let d = rounded(fx, fy, W / 2.0, H / 2.0);
                let edge = cover(d) - cover(d + 1.0);
                let i = (fx.abs() / 6.0).round();
                let bar = if (i as usize) < HALF { cover(rounded(fx.abs() - i * 6.0, fy, 1.5, 1.5 + 11.0 * bars[i as usize])) } else { 0.0 };
                let alpha = cover(d) * 0.94;
                let c = |n: usize, back: f32| ((back + edge * 45.0) * (1.0 - bar) + ink[n] * bar).min(255.0) * alpha;
                px[(y * w + x) as usize] = ((alpha * 255.0) as u32) << 24 | (c(0, 24.0) as u32) << 16 | (c(1, 24.0) as u32) << 8 | c(2, 28.0) as u32;
            }
        }
        let old = SelectObject(dc, bmp as HGDIOBJ);
        let blend = BLENDFUNCTION { BlendOp: AC_SRC_OVER as u8, BlendFlags: 0, SourceConstantAlpha: 255, AlphaFormat: AC_SRC_ALPHA as u8 };
        UpdateLayeredWindow(hwnd(), null_mut(), &a.at, &SIZE { cx: w, cy: h }, dc, &POINT { x: 0, y: 0 }, 0, &blend, ULW_ALPHA);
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
        let mut a = Anim { past: [0.0; HALF * STEP], level: 0.0, peak: QUIET, frame: 0, at: POINT { x: 0, y: 0 } };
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
        let mut a = Anim { past: [0.0; HALF * STEP], level: 0.0, peak: QUIET, frame: 0, at: POINT { x: 0, y: 0 } };
        for _ in 0..200 {
            assert!(a.step(0.0015, false).iter().all(|b| *b <= 0.11));
        }
    }
}
