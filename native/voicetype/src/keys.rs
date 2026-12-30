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
/// A held key repeats within about a second. Down again only after this long, with no release in between: the release
/// was never shown to us (a Windows permission prompt had the screen, say).
const STALE_MS: u32 = 3000;

/// The key to hold: left Alt, unless the user chose another one. With a combination: its key, 0 if it is modifiers alone.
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

/// The parts of a combination, as bits. The modifiers are the app's (and RegisterHotKey's) MOD_ flags; KEY is its own key.
const ALT: u32 = 1;
const CTRL: u32 = 2;
const SHIFT: u32 = 4;
const WIN: u32 = 8;
const KEY: u32 = 16;
/// A key that does nothing: pressed before Alt or Win is let go on the program's behalf, so that no menu opens.
const MASK_KEY: u16 = 0xE8;

/// A combination to hold, and what of it is down.
struct Combination {
    /// Its modifiers; 0: there is no combination, `HOT` alone is the key to hold.
    mods: u32,
    /// Parts that are down.
    down: u32,
    /// Parts the program does not know are down: their key was kept from it, or let go on its behalf. Nothing of
    /// them reaches the program until they are released, so the text is typed with no modifier held.
    hidden: u32,
    /// Which key each part was (left or right), to press or let go for the program: key, scan code, flags.
    keys: [(u16, u16, u32); 5],
    /// When each part was last seen going down.
    at: [u32; 5],
}

static COMBINATION: Mutex<Combination> = Mutex::new(Combination { mods: 0, down: 0, hidden: 0, keys: [(0, 0, 0); 5], at: [0; 5] });

fn combination() -> std::sync::MutexGuard<'static, Combination> {
    COMBINATION.lock().unwrap_or_else(|e| e.into_inner())
}

/// Changes the key or combination to hold, and whether a double tap records hands-free.
pub fn hold_with(vk: u32, mods: u32, double: bool) {
    DOUBLE.store(double, SeqCst);
    let mut c = combination();
    let changed = HOT.swap(vk, SeqCst) != vk || c.mods != mods;
    if changed {
        (c.mods, c.down, c.hidden) = (mods, 0, 0);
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

/// The screen was locked or the PC is going to sleep: the releases will not be seen, and nobody is speaking to us.
/// A dictation ends here, and every key counts as up.
pub fn interrupted() {
    if matches!(MODE.swap(IDLE, SeqCst), HOLD | FREE) {
        send(Cmd::Stop);
    }
    TAPPED.store(false, SeqCst);
    let mut c = combination();
    (c.down, c.hidden) = (0, 0);
}

/// Who hears about the key; None: it is a normal key again.
pub fn connect(tx: Option<Sender<Cmd>>) {
    *TX.lock().unwrap() = tx;
    MODE.store(IDLE, SeqCst);
    let mut c = combination();
    (c.down, c.hidden) = (0, 0);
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

/// Whether a key is down as far as Windows has passed it on to the programs.
fn is_down(vk: u16) -> bool {
    #[cfg(not(test))]
    return unsafe { GetAsyncKeyState(vk as i32) } < 0;
    #[cfg(test)]
    return tests::DOWN_NOW.lock().unwrap_or_else(|e| e.into_inner()).contains(&vk);
}

/// Which part of the combination a key is (0: none of them).
fn part_of(c: &Combination, vk: u16, scan: u32, key: u32) -> u32 {
    let part = match vk {
        // AltGr arrives as a left Ctrl that nobody pressed (scan code 0x21D), then right Alt: neither counts
        VK_CONTROL | VK_LCONTROL if scan == 0x21D => 0,
        VK_CONTROL | VK_LCONTROL | VK_RCONTROL => CTRL,
        VK_MENU | VK_LMENU => ALT,
        VK_SHIFT | VK_LSHIFT | VK_RSHIFT => SHIFT,
        VK_LWIN | VK_RWIN => WIN,
        _ => 0,
    };
    if part & c.mods != 0 { part } else if key != 0 && vk as u32 == key { KEY } else { 0 }
}

/// Whether pressing `part` now makes the combination: its modifiers and no others are held, and its key comes last.
fn completes(c: &Combination, part: u32, key: u32) -> bool {
    if key != 0 && part != KEY {
        return false;
    }
    let held = |bit: u32, keys: &[u16]| c.down & bit != 0 && (c.hidden & bit != 0 || keys.iter().any(|&k| is_down(k)));
    let each: [(u32, &[u16], &[u16]); 4] = [
        (CTRL, &[VK_CONTROL], &[VK_CONTROL]),
        (ALT, &[VK_LMENU], &[VK_MENU]),
        (SHIFT, &[VK_SHIFT], &[VK_SHIFT]),
        (WIN, &[VK_LWIN, VK_RWIN], &[VK_LWIN, VK_RWIN]),
    ];
    !is_down(VK_RMENU)
        && each.iter().all(|&(bit, wanted, foreign)| {
            if c.mods & bit == 0 { !foreign.iter().any(|&k| is_down(k)) } else { bit == part || held(bit, wanted) }
        })
}

/// From here on the program knows nothing of the combination: what it saw go down is let go for it.
fn hide(c: &mut Combination, last: u32) {
    let all = c.mods | if HOT.load(SeqCst) != 0 { KEY } else { 0 };
    let seen = all & !c.hidden & !last;
    let mut v = Vec::new();
    if seen & (ALT | WIN) != 0 {
        v.extend([key(MASK_KEY, 0, 0), key(MASK_KEY, 0, KEYEVENTF_KEYUP)]);
    }
    for i in 0..5 {
        if seen & (1 << i) != 0 {
            let (vk, scan, ext) = c.keys[i];
            v.push(key(vk, scan, ext | KEYEVENTF_KEYUP));
        }
    }
    if !v.is_empty() {
        inject(&v);
    }
    c.hidden = all;
}

/// The key or combination was let go while it recorded.
fn released(time: u32) {
    if DOUBLE.load(SeqCst) && time.wrapping_sub(DOWN_AT.load(SeqCst)) < TAP_MS {
        if SECOND.load(SeqCst) {
            MODE.store(FREE, SeqCst);
            return;
        }
        TAP_AT.store(time, SeqCst);
        TAPPED.store(true, SeqCst);
        MODE.store(IDLE, SeqCst);
        send(Cmd::Shortcut); // too short for a word: nothing to listen to or to write
    } else {
        MODE.store(IDLE, SeqCst);
        send(Cmd::Stop);
    }
}

/// A dictation begins: true unless nobody listens.
fn begin(time: u32) -> bool {
    if !send(Cmd::Start) {
        return false;
    }
    let second = DOUBLE.load(SeqCst) && TAPPED.swap(false, SeqCst) && time.wrapping_sub(TAP_AT.load(SeqCst)) < AGAIN_MS;
    SECOND.store(second, SeqCst);
    MODE.store(HOLD, SeqCst);
    DOWN_AT.store(time, SeqCst);
    true
}

/// `handle` for a combination: it records from the moment its last part goes down until one of them is let go.
fn handle_combination(c: &mut Combination, vk: u32, scan: u32, flags: u32, time: u32, down: bool) -> i32 {
    let hot = HOT.load(SeqCst);
    let ext = if flags & LLKHF_EXTENDED != 0 { KEYEVENTF_EXTENDEDKEY } else { 0 };
    let part = part_of(c, vk as u16, scan, hot);
    if part != 0 && down {
        let i = part.trailing_zeros() as usize;
        if c.down & part != 0 && time.wrapping_sub(c.at[i]) > STALE_MS {
            // unseen releases: what was kept from the program is not held any more, and its dictation is over
            if MODE.compare_exchange(HOLD, IDLE, SeqCst, SeqCst).is_ok() {
                send(Cmd::Stop);
            }
            c.down &= !(part | c.hidden);
            c.hidden = 0;
        }
        c.at[i] = time;
    }
    let mode = MODE.load(SeqCst);
    if part != 0 {
        let hidden = c.hidden & part != 0;
        if !down {
            c.down &= !part;
            c.hidden &= !part;
            if mode == HOLD {
                released(time);
            } else if mode == OVER {
                MODE.store(IDLE, SeqCst);
            }
            return hidden as i32;
        }
        // (a release that was never seen, as after the lock screen, leaves the bit set: Windows says whether it is held)
        let repeated = c.down & part != 0 && is_down(vk as u16);
        c.down |= part;
        c.keys[part.trailing_zeros() as usize] = (vk as u16, scan as u16, ext);
        if hidden {
            return 1;
        }
        if !repeated && matches!(mode, IDLE | FREE) && completes(c, part, hot) {
            if mode == FREE {
                hide(c, part);
                MODE.store(OVER, SeqCst);
                send(Cmd::Stop);
                return 1;
            }
            if begin(time) {
                hide(c, part);
                return 3;
            }
        }
        return 0;
    }
    if down {
        TAPPED.store(false, SeqCst);
        if matches!(mode, HOLD | FREE | OVER) {
            if mode != OVER && vk == VK_ESCAPE as u32 {
                MODE.store(IDLE, SeqCst);
                send(Cmd::Cancel);
                return 1;
            }
            // a shortcut that begins like the combination (Ctrl+Win, then an arrow): the program gets its keys after all
            if mode != FREE && c.hidden != 0 && (mode == OVER || time.wrapping_sub(DOWN_AT.load(SeqCst)) < COMBO_MS) {
                MODE.store(IDLE, SeqCst);
                if mode == HOLD {
                    send(Cmd::Shortcut);
                }
                let mut v: Vec<INPUT> = (0..5).filter(|i| c.hidden & (1 << i) != 0).map(|i| key(c.keys[i].0, c.keys[i].1, c.keys[i].2)).collect();
                v.push(key(vk as u16, scan as u16, ext));
                inject(&v);
                c.hidden = 0;
                return 1;
            }
        }
        if !harmless(vk as u16) {
            TOUCHED.store(true, SeqCst);
        }
    }
    0
}

/// What the app's hook does with a key: 0 lets it through, 1 keeps it, 3 keeps it as a dictation starts.
pub fn handle(vk: u32, scan: u32, flags: u32, time: u32, down: bool) -> i32 {
    {
        let mut c = combination();
        if c.mods != 0 {
            return handle_combination(&mut c, vk, scan, flags, time, down);
        }
    }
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
                if [VK_SHIFT, VK_LWIN, VK_RWIN].into_iter().chain(others).any(held) || !begin(time) {
                    MODE.store(PASS, SeqCst);
                    return 0;
                }
                return 3;
            }
            if mode == FREE {
                MODE.store(OVER, SeqCst);
                send(Cmd::Stop);
                return 1;
            }
            return (mode != PASS) as i32;
        }
        if mode == HOLD {
            released(time);
            return 1;
        }
        MODE.store(IDLE, SeqCst);
        return matches!(mode, DEAD | OVER) as i32;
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
    /// The keys the programs think are down.
    pub static DOWN_NOW: Mutex<Vec<u16>> = Mutex::new(vec![]);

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
            hold_with(k, 0, true);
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
        hold_with(VK_F8 as u32, 0, true);
        assert_eq!(said(&rx), "se");
        connect(None);
        assert_eq!(handle(VK_F8 as u32, 0, 0, 0, true), 0, "switched off: a normal key");
        hold_with(VK_LMENU as u32, 0, true);
    }

    #[test]
    fn double_tap() {
        let _one = ONE.lock().unwrap_or_else(|e| e.into_inner());
        let (tx, rx) = std::sync::mpsc::channel();
        connect(Some(tx));
        let press = |k: u32, t: u32, ms: u32| (handle(k, 0, 0, t, true), handle(k, 0, 0, t + ms, false));
        for k in [VK_LMENU, VK_RCONTROL, VK_CAPITAL, VK_F8].map(u32::from) {
            hold_with(k, 0, true);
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
            hold_with(k, 0, false);
            press(k, 150_000, 90);
            press(k, 150_200, 90);
            assert_eq!((free(), said(&rx).as_str()), (false, "sese"));
        }
        connect(None);
        hold_with(VK_LMENU as u32, 0, true);
    }

    /// A key as the keyboard hook would hand it over; what is let through is what the programs then know.
    fn hit(vk: u16, time: u32, down: bool) -> i32 {
        let taken = handle(vk as u32, 0, 0, time, down);
        if taken == 0 {
            let mut now = DOWN_NOW.lock().unwrap();
            now.retain(|&k| k != generic(vk) && k != vk);
            if down {
                now.extend([vk, generic(vk)]);
            }
        }
        // what was sent for this key takes effect once, and is kept for the test to look at
        for (k, flags) in std::mem::take(&mut *SENT.lock().unwrap()) {
            let mut now = DOWN_NOW.lock().unwrap();
            now.retain(|&x| x != k && x != generic(k));
            if flags & KEYEVENTF_KEYUP == 0 {
                now.extend([k, generic(k)]);
            }
            LOG.lock().unwrap().push((k, flags & KEYEVENTF_KEYUP == 0));
        }
        taken
    }

    static LOG: Mutex<Vec<(u16, bool)>> = Mutex::new(vec![]);

    fn generic(vk: u16) -> u16 {
        match vk {
            VK_LCONTROL | VK_RCONTROL => VK_CONTROL,
            VK_LMENU | VK_RMENU => VK_MENU,
            VK_LSHIFT | VK_RSHIFT => VK_SHIFT,
            other => other,
        }
    }

    /// What was pressed or let go for the programs since the last look.
    fn sent() -> Vec<(u16, bool)> {
        std::mem::take(&mut *LOG.lock().unwrap())
    }

    fn fresh() -> std::sync::mpsc::Receiver<Cmd> {
        let (tx, rx) = std::sync::mpsc::channel();
        connect(Some(tx));
        DOWN_NOW.lock().unwrap().clear();
        SENT.lock().unwrap().clear();
        sent();
        rx
    }

    const DOWN: bool = true;
    const UP: bool = false;

    #[test]
    fn two_modifiers() {
        let _one = ONE.lock().unwrap_or_else(|e| e.into_inner());
        let rx = fresh();
        hold_with(0, CTRL | WIN, true);
        // either order; the second press is kept, the first is let go for the program (no Start menu after Win)
        for (first, second) in [(VK_LCONTROL, VK_LWIN), (VK_LWIN, VK_RCONTROL)] {
            assert_eq!(hit(first, 1000, DOWN), 0);
            assert_eq!(sent(), []);
            assert_eq!(hit(second, 1100, DOWN), 3);
            let masked = if first == VK_LWIN { vec![(MASK_KEY, DOWN), (MASK_KEY, UP), (first, UP)] } else { vec![(first, UP)] };
            assert_eq!(sent(), masked);
            // repeats are kept from the program, and so are both releases
            assert_eq!((hit(second, 1600, DOWN), hit(first, 4000, UP), hit(second, 4100, UP)), (1, 1, 1));
            assert_eq!((said(&rx).as_str(), sent().len()), ("se", 0));
        }
        // one of the two alone is only itself
        assert_eq!((hit(VK_LCONTROL, 5000, DOWN), hit(b'C' as u16, 5100, DOWN), hit(b'C' as u16, 5200, UP), hit(VK_LCONTROL, 5300, UP)), (0, 0, 0, 0));
        // a third modifier: another shortcut
        assert_eq!((hit(VK_LSHIFT, 6000, DOWN), hit(VK_LCONTROL, 6100, DOWN), hit(VK_LWIN, 6200, DOWN)), (0, 0, 0));
        for k in [VK_LSHIFT, VK_LCONTROL, VK_LWIN] {
            assert_eq!(hit(k, 6300, UP), 0);
        }
        assert_eq!((said(&rx).as_str(), sent().len()), ("", 0));
        // an arrow right after: switching desktops, not speaking; the program gets all three
        hit(VK_LCONTROL, 7000, DOWN);
        hit(VK_LWIN, 7050, DOWN);
        sent();
        assert_eq!(hit(VK_LEFT, 7200, DOWN), 1);
        assert_eq!(sent(), [(VK_LCONTROL, DOWN), (VK_LWIN, DOWN), (VK_LEFT, DOWN)]);
        assert_eq!((hit(VK_LEFT, 7300, UP), hit(VK_LWIN, 7400, UP), hit(VK_LCONTROL, 7500, UP), said(&rx).as_str()), (0, 0, 0, "sc"));
        // one let go and pressed again while the other stays: records again
        hit(VK_LCONTROL, 8000, DOWN);
        assert_eq!((hit(VK_LWIN, 8100, DOWN), hit(VK_LWIN, 9000, UP)), (3, 1));
        assert_eq!((hit(VK_LWIN, 9500, DOWN), hit(VK_LWIN, 11_000, UP), hit(VK_LCONTROL, 11_100, UP)), (3, 1, 1));
        assert_eq!(said(&rx), "sese");
        // Esc cancels; nothing of the two reaches the program until both are up
        hit(VK_LCONTROL, 12_000, DOWN);
        hit(VK_LWIN, 12_100, DOWN);
        assert_eq!((hit(VK_ESCAPE, 13_000, DOWN), hit(VK_LWIN, 13_100, UP), hit(VK_LCONTROL, 13_200, UP), said(&rx).as_str()), (1, 1, 1, "sx"));
        // AltGr is neither Ctrl nor Alt
        hold_with(0, CTRL | ALT, true);
        assert_eq!((handle(VK_LCONTROL as u32, 0x21D, 0, 14_000, DOWN), hit(VK_LMENU, 14_010, DOWN)), (0, 0));
        hit(VK_LMENU, 14_100, UP);
        assert_eq!(said(&rx), "");
        connect(None);
        hold_with(VK_LMENU as u32, 0, true);
    }

    /// Releases that were never shown to us (the lock screen, a permission prompt) leave nothing behind.
    #[test]
    fn releases_never_seen() {
        let _one = ONE.lock().unwrap_or_else(|e| e.into_inner());
        let rx = fresh();
        hold_with(0, CTRL | WIN, true);
        // held long, the last key repeating as keyboards do: still one dictation
        hit(VK_LCONTROL, 1000, DOWN);
        hit(VK_LWIN, 1100, DOWN);
        assert!((0..40).all(|n| hit(VK_LWIN, 2100 + n * 500, DOWN) == 1));
        assert_eq!(said(&rx), "s");
        // a permission prompt takes the screen and neither release is seen: Ctrl alone is Ctrl again, every time
        for t in [60_000, 61_000] {
            assert_eq!((hit(VK_LCONTROL, t, DOWN), hit(VK_LCONTROL, t + 100, UP)), (0, 0));
        }
        assert_eq!(said(&rx), "e");
        assert_eq!((hit(VK_LCONTROL, 62_000, DOWN), hit(VK_LWIN, 62_100, DOWN), hit(VK_LWIN, 63_000, UP), hit(VK_LCONTROL, 63_100, UP)), (0, 3, 1, 1));
        assert_eq!(said(&rx), "se");
        // the screen is locked: the dictation ends at once, and the keys count as up
        hit(VK_LCONTROL, 70_000, DOWN);
        hit(VK_LWIN, 70_100, DOWN);
        interrupted();
        assert_eq!(said(&rx), "se");
        assert_eq!((hit(VK_LCONTROL, 70_500, DOWN), hit(VK_LCONTROL, 70_600, UP), said(&rx).as_str()), (0, 0, ""));
        // hands-free too
        for t in [80_000, 80_250] {
            hit(VK_LCONTROL, t, DOWN);
            hit(VK_LWIN, t + 10, DOWN);
            hit(VK_LWIN, t + 90, UP);
            hit(VK_LCONTROL, t + 100, UP);
        }
        assert!(free());
        interrupted();
        assert_eq!((free(), said(&rx).as_str()), (false, "scse"));
        // and with one key to hold
        hold_with(VK_LMENU as u32, 0, true);
        assert_eq!(hit(VK_LMENU, 90_000, DOWN), 3);
        interrupted();
        assert_eq!(said(&rx), "se");
        assert_eq!((hit(VK_LMENU, 95_000, DOWN), hit(VK_LMENU, 97_000, UP), said(&rx).as_str()), (3, 1, "se"));
        connect(None);
    }

    #[test]
    fn modifiers_and_a_key() {
        let _one = ONE.lock().unwrap_or_else(|e| e.into_inner());
        let rx = fresh();
        hold_with(VK_SPACE as u32, CTRL, true);
        // the key alone types, and pressed first it starts nothing
        assert_eq!((hit(VK_SPACE, 0, DOWN), hit(VK_LCONTROL, 100, DOWN), hit(VK_SPACE, 150, DOWN), said(&rx).as_str()), (0, 0, 0, ""));
        hit(VK_SPACE, 200, UP);
        hit(VK_LCONTROL, 300, UP);
        // Ctrl, then Space: Space is kept, Ctrl is let go for the program while speaking
        hit(VK_LCONTROL, 1000, DOWN);
        assert_eq!((hit(VK_SPACE, 1100, DOWN), sent()), (3, vec![(VK_LCONTROL, UP)]));
        assert_eq!((hit(VK_SPACE, 3000, UP), hit(VK_LCONTROL, 3100, UP), said(&rx).as_str()), (1, 1, "se"));
        // Ctrl still held, Space again: records again
        hit(VK_LCONTROL, 4000, DOWN);
        assert_eq!((hit(VK_SPACE, 4100, DOWN), hit(VK_SPACE, 6000, UP), hit(VK_SPACE, 6500, DOWN), hit(VK_SPACE, 8000, UP), hit(VK_LCONTROL, 8100, UP)), (3, 1, 3, 1, 1));
        assert_eq!(said(&rx), "sese");
        // tap it twice: hands-free; press it again: done
        let tap = |t: u32| {
            hit(VK_LCONTROL, t, DOWN);
            let a = hit(VK_SPACE, t + 10, DOWN);
            hit(VK_SPACE, t + 90, UP);
            hit(VK_LCONTROL, t + 100, UP);
            a
        };
        assert_eq!((tap(10_000), tap(10_250), free()), (3, 3, true));
        assert_eq!((hit(b'A' as u16, 11_000, DOWN), hit(b'A' as u16, 11_100, UP), free()), (0, 0, true));
        assert_eq!((tap(20_000), free(), said(&rx).as_str()), (1, false, "scse"));
        connect(None);
        hold_with(VK_LMENU as u32, 0, true);
    }
}
