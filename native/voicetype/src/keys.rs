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
const FREE: u8 = 4; // recording after a double tap, with the key up, until it is pressed again
const OVER: u8 = 5; // that press: it ended the recording, and may still begin a shortcut
/// A press shorter than this is a tap; two of them, the second within `AGAIN_MS` of the first, record hands-free.
const TAP_MS: u32 = 250;
const AGAIN_MS: u32 = 400;
/// Another key within this time means a shortcut (Alt+Tab, Alt+Shift), not dictation.
const COMBO_MS: u32 = 600;

/// The key to hold: left Alt, unless the user chose another one.
static HOT: AtomicU32 = AtomicU32::new(VK_LMENU as u32);
static MODE: AtomicU8 = AtomicU8::new(IDLE);
/// Something was typed by hand during the dictation: the cursor is no longer where our text ends.
pub static TOUCHED: AtomicBool = AtomicBool::new(false);
static DOWN_AT: AtomicU32 = AtomicU32::new(0);
/// When the last tap ended, and whether there was one.
static TAP_AT: AtomicU32 = AtomicU32::new(0);
static TAPPED: AtomicBool = AtomicBool::new(false);
/// The press now down is the second of a double tap, if it is short.
static SECOND: AtomicBool = AtomicBool::new(false);
/// The user wants the double tap.
static DOUBLE: AtomicBool = AtomicBool::new(true);
static TX: Mutex<Option<Sender<Cmd>>> = Mutex::new(None);

/// Changes the key to hold, and whether a double tap records hands-free.
pub fn hold_with(vk: u32, double: bool) {
    DOUBLE.store(double, SeqCst);
    if HOT.swap(vk, SeqCst) != vk {
        TAPPED.store(false, SeqCst);
        if matches!(MODE.swap(IDLE, SeqCst), HOLD | FREE) {
            send(Cmd::Stop);
        }
    }
}

/// Recording hands-free: nobody holds the key.
pub fn free() -> bool {
    MODE.load(SeqCst) == FREE
}

/// A recording ended by itself (too long, long silence, no microphone): the next press starts a new one.
pub fn ended() {
    let _ = MODE.compare_exchange(FREE, IDLE, SeqCst, SeqCst);
}

/// Who hears about the key; None: it is a normal key again.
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
    #[cfg(not(test))]
    unsafe { SendInput(v.len() as u32, v.as_ptr(), size_of::<INPUT>() as i32) };
    #[cfg(test)]
    tests::SENT.lock().unwrap().extend(v.iter().map(|i| unsafe { (i.Anonymous.ki.wVk, i.Anonymous.ki.dwFlags) }));
}

/// What the app's hook does with a key: 0 lets it through, 1 keeps it, 3 keeps it as a dictation starts.
pub fn handle(vk: u32, scan: u32, flags: u32, time: u32, down: bool) -> i32 {
    let mode = MODE.load(SeqCst);
    let hot = HOT.load(SeqCst);
    // held for shortcuts too; the others (Caps Lock, F8 ...) only do one thing
    let modifier = matches!(hot as u16, VK_LMENU | VK_RCONTROL);
    if vk == hot {
        if down {
            // Shift+Alt changes the keyboard language: with another modifier already down it is a normal key
            let held = |vk: u16| unsafe { GetAsyncKeyState(vk as i32) } < 0;
            if mode == IDLE {
                let others = match hot as u16 {
                    VK_LMENU => [VK_CONTROL, VK_CONTROL],
                    VK_RCONTROL => [VK_LCONTROL, VK_MENU],
                    _ => [VK_CONTROL, VK_MENU],
                };
                if [VK_SHIFT, VK_LWIN, VK_RWIN].into_iter().chain(others).any(held) || !send(Cmd::Start) {
                    MODE.store(PASS, SeqCst);
                    return 0;
                }
                let second = DOUBLE.load(SeqCst) && TAPPED.swap(false, SeqCst) && time.wrapping_sub(TAP_AT.load(SeqCst)) < AGAIN_MS;
                SECOND.store(second, SeqCst);
                MODE.store(HOLD, SeqCst);
                DOWN_AT.store(time, SeqCst);
                return 3;
            }
            if mode == FREE {
                MODE.store(OVER, SeqCst);
                send(Cmd::Stop);
                return 1;
            }
            return (mode != PASS) as i32;
        }
        if mode == HOLD && DOUBLE.load(SeqCst) && time.wrapping_sub(DOWN_AT.load(SeqCst)) < TAP_MS {
            if SECOND.load(SeqCst) {
                MODE.store(FREE, SeqCst);
                return 1;
            }
            TAP_AT.store(time, SeqCst);
            TAPPED.store(true, SeqCst);
            MODE.store(IDLE, SeqCst);
            send(Cmd::Shortcut); // too short for a word: nothing to listen to or to write
            return 1;
        }
        MODE.store(IDLE, SeqCst);
        if mode == HOLD {
            send(Cmd::Stop);
        }
        return matches!(mode, HOLD | DEAD | OVER) as i32;
    }
    if down {
        TAPPED.store(false, SeqCst); // a key between two taps: no double tap
        if matches!(mode, HOLD | FREE | OVER) {
            if mode != OVER && vk == VK_ESCAPE as u32 {
                MODE.store(if mode == HOLD { DEAD } else { IDLE }, SeqCst);
                send(Cmd::Cancel);
                return 1;
            }
            if modifier && mode != FREE && (mode == OVER || vk == VK_TAB as u32 || time.wrapping_sub(DOWN_AT.load(SeqCst)) < COMBO_MS) {
                MODE.store(PASS, SeqCst);
                if mode == HOLD {
                    send(Cmd::Shortcut);
                }
                let ext = if flags & LLKHF_EXTENDED != 0 { KEYEVENTF_EXTENDEDKEY } else { 0 };
                let hot_ext = if hot as u16 == VK_RCONTROL { KEYEVENTF_EXTENDEDKEY } else { 0 };
                inject(&[key(hot as u16, unsafe { MapVirtualKeyW(hot, 0) } as u16, hot_ext), key(vk as u16, scan as u16, ext)]);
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

#[cfg(test)]
mod tests {
    use super::*;
    pub static SENT: Mutex<Vec<(u16, u32)>> = Mutex::new(vec![]);

    fn said(rx: &std::sync::mpsc::Receiver<Cmd>) -> String {
        rx.try_iter().map(|c| match c { Cmd::Start => 's', Cmd::Stop => 'e', Cmd::Cancel => 'x', Cmd::Shortcut => 'c', Cmd::Devices => 'd' }).collect()
    }

    static ONE: Mutex<()> = Mutex::new(()); // the state is shared: one test at a time

    /// Every key that can be chosen starts and ends a dictation, and the former one is a normal key again.
    #[test]
    fn any_key_to_hold() {
        let _one = ONE.lock().unwrap_or_else(|e| e.into_inner());
        let (tx, rx) = std::sync::mpsc::channel();
        connect(Some(tx));
        let mut before = VK_F24 as u32;
        for k in [VK_RCONTROL, VK_CAPITAL, VK_F8, VK_INSERT, VK_PAUSE, VK_SCROLL, VK_APPS, VK_LMENU].map(u32::from) {
            hold_with(k, true);
            assert_eq!(handle(before, 0, 0, 0, true), 0, "the former key");
            assert_eq!((handle(k, 0, 0, 1000, true), handle(k, 0, 0, 1500, true), handle(k, 0, 0, 4000, false)), (3, 1, 1));
            assert_eq!(said(&rx), "se");
            // Esc cancels, and the key does nothing more until it is let go
            assert_eq!((handle(k, 0, 0, 5000, true), handle(VK_ESCAPE as u32, 0, 0, 7000, true), handle(k, 0, 0, 7100, true), handle(k, 0, 0, 7200, false)), (3, 1, 1, 1));
            assert_eq!(said(&rx), "sx");
            // another key at once: a shortcut with Alt and Ctrl, nothing special with the others
            SENT.lock().unwrap().clear();
            handle(k, 0, 0, 9000, true);
            let c = handle(b'C' as u32, 0, 0, 9100, true);
            let up = handle(k, 0, 0, 9400, false);
            if [VK_LMENU, VK_RCONTROL].map(u32::from).contains(&k) {
                assert_eq!((c, up, said(&rx).as_str()), (1, 0, "sc"));
                let ext = if k == VK_RCONTROL as u32 { KEYEVENTF_EXTENDEDKEY } else { 0 };
                assert_eq!(*SENT.lock().unwrap(), [(k as u16, ext), (b'C' as u16, 0)]);
            } else {
                assert_eq!((c, up, said(&rx).as_str()), (0, 1, "se"));
                assert!(SENT.lock().unwrap().is_empty());
            }
            before = k;
        }
        // changed while it is held: the dictation ends
        handle(VK_LMENU as u32, 0, 0, 0, true);
        hold_with(VK_F8 as u32, true);
        assert_eq!(said(&rx), "se");
        connect(None);
        assert_eq!(handle(VK_F8 as u32, 0, 0, 0, true), 0, "switched off: a normal key");
        hold_with(VK_LMENU as u32, true);
    }

    #[test]
    fn double_tap() {
        let _one = ONE.lock().unwrap_or_else(|e| e.into_inner());
        let (tx, rx) = std::sync::mpsc::channel();
        connect(Some(tx));
        let press = |k: u32, t: u32, ms: u32| (handle(k, 0, 0, t, true), handle(k, 0, 0, t + ms, false));
        for k in [VK_LMENU, VK_RCONTROL, VK_CAPITAL, VK_F8].map(u32::from) {
            hold_with(k, true);
            let modifier = [VK_LMENU, VK_RCONTROL].map(u32::from).contains(&k);
            // tap, tap: on; other keys go through; tap: off, and nothing of the key reaches the program
            assert_eq!((press(k, 1000, 90), press(k, 1250, 90), free()), ((3, 1), (3, 1), true));
            assert_eq!(said(&rx), "scs");
            assert_eq!((handle(b'C' as u32, 0, 0, 1400, true), free()), (0, true));
            assert_eq!((press(k, 60_000, 90), free(), said(&rx).as_str()), ((1, 1), false, "e"));
            // the tap that ended it is not the first of another two
            assert_eq!((press(k, 60_250, 90), free(), said(&rx).as_str()), ((3, 1), false, "sc"));
            // tap and hold: held as always
            assert_eq!((press(k, 70_000, 90), press(k, 70_200, 2000), free(), said(&rx).as_str()), ((3, 1), (3, 1), false, "scse"));
            // two slow taps, or a key between them, are not a double tap
            press(k, 80_000, 90);
            press(k, 80_600, 90);
            assert_eq!((free(), said(&rx).as_str()), (false, "scsc"));
            press(k, 90_000, 90);
            handle(b'A' as u32, 0, 0, 90_150, true);
            press(k, 90_250, 90);
            assert_eq!((free(), said(&rx).as_str()), (false, "scsc"));
            // Esc cancels, and the next press starts anew
            press(k, 100_000, 90);
            press(k, 100_200, 90);
            assert_eq!((handle(VK_ESCAPE as u32, 0, 0, 101_000, true), free(), said(&rx).as_str()), (1, false, "scsx"));
            // the press that ends it begins a shortcut (Alt+Tab): the program gets both keys
            press(k, 110_000, 90);
            press(k, 110_200, 90);
            said(&rx);
            SENT.lock().unwrap().clear();
            handle(k, 0, 0, 120_000, true);
            let tab = handle(VK_TAB as u32, 0, 0, 120_900, true);
            let up = handle(k, 0, 0, 121_000, false);
            assert_eq!((tab, up, SENT.lock().unwrap().len(), said(&rx).as_str()), if modifier { (1, 0, 2, "e") } else { (0, 1, 0, "e") });
            // ended by itself
            press(k, 130_000, 90);
            press(k, 130_200, 90);
            ended();
            assert_eq!((press(k, 140_000, 900), said(&rx).as_str()), ((3, 1), "scsse"));
            // not wanted: each press is only itself
            hold_with(k, false);
            press(k, 150_000, 90);
            press(k, 150_200, 90);
            assert_eq!((free(), said(&rx).as_str()), (false, "sese"));
        }
        connect(None);
        hold_with(VK_LMENU as u32, true);
    }
}
