//! The hold-to-talk key (seen by the app's keyboard hook) and typing the result.
use std::sync::Mutex;
use std::sync::atomic::{AtomicBool, AtomicU8, AtomicU32, Ordering::SeqCst};
use std::sync::mpsc::Sender;
use windows_sys::Win32::UI::Input::KeyboardAndMouse::*;
use windows_sys::Win32::UI::WindowsAndMessaging::*;

pub enum Cmd {
    Start,
    Stop,
    /// Esc: what was typed goes away again.
    Cancel,
    /// The key turned out to be part of a shortcut.
    Shortcut,
    /// Audio devices may have changed.
    Devices,
}

/// Marks our own key events. (The app marks its own differently: these are not its corrections.)
const MINE: usize = 0x564F4943;
const IDLE: u8 = 0;
const HOLD: u8 = 1; // recording
const PASS: u8 = 2; // the key serves as a normal modifier until it is released
const DEAD: u8 = 3; // cancelled with Esc: nothing until it is released
/// Another key within this time means a shortcut (Alt+Tab, Alt+Shift), not dictation.
const COMBO_MS: u32 = 600;

/// The key to hold: left Alt.
const HOT: u32 = VK_LMENU as u32;
static MODE: AtomicU8 = AtomicU8::new(IDLE);
/// Something was typed by hand during the dictation: the cursor is no longer where our text ends.
pub static TOUCHED: AtomicBool = AtomicBool::new(false);
static DOWN_AT: AtomicU32 = AtomicU32::new(0);
static TX: Mutex<Option<Sender<Cmd>>> = Mutex::new(None);

/// Who hears about the key; None: left Alt is a normal key again.
pub fn connect(tx: Option<Sender<Cmd>>) {
    *TX.lock().unwrap() = tx;
    MODE.store(IDLE, SeqCst);
}

/// False: nobody listens (switched off, or the models did not load).
pub fn send(c: Cmd) -> bool {
    TX.lock().unwrap().as_ref().is_some_and(|tx| tx.send(c).is_ok())
}

fn key(vk: u16, scan: u16, flags: u32) -> INPUT {
    INPUT { r#type: INPUT_KEYBOARD, Anonymous: INPUT_0 { ki: KEYBDINPUT { wVk: vk, wScan: scan, dwFlags: flags, time: 0, dwExtraInfo: MINE } } }
}

fn inject(v: &[INPUT]) {
    unsafe { SendInput(v.len() as u32, v.as_ptr(), size_of::<INPUT>() as i32) };
}

/// What the app's hook does with a key: 0 lets it through, 1 keeps it, 3 keeps it as a dictation starts.
pub fn handle(vk: u32, scan: u32, flags: u32, time: u32, down: bool) -> i32 {
    let mode = MODE.load(SeqCst);
    if vk == HOT {
        if down {
            // Shift+Alt changes the keyboard language: with another modifier already down it is a normal Alt
            let held = |vk: u16| unsafe { GetAsyncKeyState(vk as i32) } < 0;
            if mode == IDLE {
                if [VK_SHIFT, VK_CONTROL, VK_LWIN, VK_RWIN].into_iter().any(held) || !send(Cmd::Start) {
                    MODE.store(PASS, SeqCst);
                    return 0;
                }
                MODE.store(HOLD, SeqCst);
                DOWN_AT.store(time, SeqCst);
                return 3;
            }
            return (mode != PASS) as i32;
        }
        MODE.store(IDLE, SeqCst);
        if mode == HOLD {
            send(Cmd::Stop);
        }
        return (mode == HOLD || mode == DEAD) as i32;
    }
    if down {
        if mode == HOLD {
            if vk == VK_ESCAPE as u32 {
                MODE.store(DEAD, SeqCst);
                send(Cmd::Cancel);
                return 1;
            }
            if vk == VK_TAB as u32 || time.wrapping_sub(DOWN_AT.load(SeqCst)) < COMBO_MS {
                MODE.store(PASS, SeqCst);
                send(Cmd::Shortcut);
                let ext = if flags & LLKHF_EXTENDED != 0 { KEYEVENTF_EXTENDEDKEY } else { 0 };
                inject(&[key(HOT as u16, unsafe { MapVirtualKeyW(HOT, 0) } as u16, 0), key(vk as u16, scan as u16, ext)]);
                return 1;
            }
        }
        if !harmless(vk as u16) {
            TOUCHED.store(true, SeqCst);
        }
    }
    0
}

/// Keys that by themselves neither write nor move the cursor: Shift, Ctrl, Caps Lock, volume, brightness and the like.
fn harmless(vk: u16) -> bool {
    matches!(vk, VK_SHIFT | VK_CONTROL | VK_LSHIFT | VK_RSHIFT | VK_LCONTROL | VK_RCONTROL | VK_CAPITAL | VK_NUMLOCK | VK_SCROLL)
        || (VK_VOLUME_MUTE..=VK_MEDIA_PLAY_PAUSE).contains(&vk) || vk == 0xFF
}

/// The window and the field in it that have the keyboard.
fn focus() -> (isize, isize) {
    unsafe {
        let w = GetForegroundWindow();
        let mut g: GUITHREADINFO = std::mem::zeroed();
        g.cbSize = size_of::<GUITHREADINFO>() as u32;
        GetGUIThreadInfo(GetWindowThreadProcessId(w, std::ptr::null_mut()), &mut g);
        (w as isize, g.hwndFocus as isize)
    }
}

/// Types into the field that has the focus and corrects what it typed. The clipboard is not touched.
pub struct Typist {
    typed: Vec<char>,
    field: (isize, isize),
    lost: bool,
}

impl Typist {
    pub fn new() -> Typist {
        TOUCHED.store(false, SeqCst);
        unsafe { GetAsyncKeyState(VK_LBUTTON as i32) }; // forget clicks from before
        Typist { typed: vec![], field: focus(), lost: false }
    }

    /// Whether the cursor is still at the end of our text. Correcting anywhere else would delete the user's own.
    pub fn in_place(&mut self) -> bool {
        let click = unsafe { GetAsyncKeyState(VK_LBUTTON as i32) } != 0;
        if self.typed.is_empty() {
            return !self.lost;
        }
        self.lost |= click || TOUCHED.load(SeqCst);
        // the focus may be gone for a moment only, for example to a notification: that alone does not move the cursor
        !self.lost && focus() == self.field
    }

    /// Makes the typed text `s`. False: not possible any more.
    pub fn set(&mut self, s: &str) -> bool {
        if !self.in_place() {
            return false;
        }
        if self.typed.is_empty() {
            self.field = focus();
        }
        let new: Vec<char> = s.chars().collect();
        let same = self.typed.iter().zip(&new).take_while(|(a, b)| a == b).count();
        let mut v = Vec::new();
        for _ in same..self.typed.len() {
            v.extend([key(VK_BACK, 0x0E, 0), key(VK_BACK, 0x0E, KEYEVENTF_KEYUP)]);
        }
        let mut u = [0u16; 2];
        for c in &new[same..] {
            for &mut x in c.encode_utf16(&mut u) {
                v.extend([key(0, x, KEYEVENTF_UNICODE), key(0, x, KEYEVENTF_UNICODE | KEYEVENTF_KEYUP)]);
            }
        }
        for part in v.chunks(200) {
            inject(part);
        }
        self.typed = new;
        true
    }
}
