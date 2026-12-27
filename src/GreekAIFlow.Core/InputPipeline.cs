namespace GreekAIFlow;

/// <summary>A key press or release as a Windows keyboard hook sees it.</summary>
/// <param name="Vk">The Windows virtual-key code.</param>
/// <param name="Layout">The keyboard language on in the window that gets the key.</param>
/// <param name="Shift">Shift held.</param>
/// <param name="CapsLock">Caps Lock on.</param>
/// <param name="Shortcut">Ctrl, Alt or Windows held.</param>
public readonly record struct RawKey(int Vk, bool Down, Layout Layout, bool Shift = false, bool CapsLock = false, bool Shortcut = false);

public enum OutputKind { Key, Text, Backspaces, SwitchLayout }

/// <summary>
/// Something to send to the window. <see cref="OutputKind.Key"/>: press and release <see cref="Vk"/>, or, if
/// <see cref="Char"/> is set, type that character directly (it does not depend on Shift or the keyboard language).
/// </summary>
public readonly record struct Output(OutputKind Kind, int Vk = 0, char Char = '\0', string Text = "", int Count = 0, Layout Layout = default)
{
    public static Output KeyPress(int vk, char ch = '\0') => new(OutputKind.Key, Vk: vk, Char: ch);
    public static Output Type(string text) => new(OutputKind.Text, Text: text);
    public static Output Erase(int count) => new(OutputKind.Backspaces, Count: count);
    public static Output Switch(Layout layout) => new(OutputKind.SwitchLayout, Layout: layout);
}

/// <summary>
/// Between the keyboard hook and <see cref="LayoutEngine"/>: turns Windows key codes into key events, and the
/// engine's actions into keys and text to send. It has no Windows calls, so it can be tested anywhere.
///
/// Order matters. When the app sends a fix, keys the user presses before Windows has delivered the fix would land
/// in front of it. So while sent input is still on its way (<see cref="Sent"/> and <see cref="Delivered"/>), every
/// new key is held back and sent again after it.
/// </summary>
public sealed class InputPipeline
{
    public const int VkBack = 0x08, VkTab = 0x09, VkReturn = 0x0D, VkShift = 0x10, VkControl = 0x11, VkMenu = 0x12,
        VkCapital = 0x14, VkSpace = 0x20, VkLShift = 0xA0, VkRShift = 0xA1, VkPacket = 0xE7;

    private readonly LayoutEngine _engine;
    private readonly Func<long> _clock;
    private readonly HashSet<int> _swallowedDown = new();
    private int _inFlight;
    private long _lastSent;
    private long _shiftDownAt = -1, _lastShiftTap = -1;
    private bool _shiftAlone;

    /// <summary>Time to wait for sent input before assuming Windows dropped it (it does, silently, for windows
    /// running as administrator when the app is not).</summary>
    public int DeliveryTimeoutMs { get; set; } = 300;
    /// <summary>Two taps of Shift within this time swap the last word to the other language.</summary>
    public int DoubleShiftMs { get; set; } = 400;
    public bool Enabled { get; set; } = true;
    public bool SwapOnDoubleShift { get; set; } = true;

    public InputPipeline(LayoutEngine engine, Func<long>? clockMs = null)
    {
        _engine = engine;
        _clock = clockMs ?? (() => Environment.TickCount64);
    }

    public LayoutEngine Engine => _engine;

    /// <summary>The app sent this many key events (a press and a release count as two).</summary>
    public void Sent(int events) { _inFlight += events; _lastSent = _clock(); }

    /// <summary>The hook saw one of the app's own key events come through.</summary>
    public void Delivered() { if (_inFlight > 0) _inFlight--; }

    public bool Busy
    {
        get
        {
            if (_inFlight > 0 && _clock() - _lastSent > DeliveryTimeoutMs) _inFlight = 0;
            return _inFlight > 0;
        }
    }

    /// <summary>The caret may have moved (a click, another window): forget the words so far.</summary>
    public void Reset() { _engine.Reset(); _swallowedDown.Clear(); _lastShiftTap = -1; }

    /// <summary>
    /// Handles one key from the hook. Returns true if the key must be swallowed; <paramref name="send"/> then gets
    /// what to send in its place (it may be empty).
    /// </summary>
    public bool OnKey(RawKey k, List<Output> send)
    {
        send.Clear();
        if (!k.Down) return OnKeyUp(k);
        if (IsShift(k.Vk))
        {
            // Not with Ctrl, Alt or Windows held: Alt+Shift switches the keyboard language.
            if (_shiftDownAt < 0) { _shiftDownAt = _clock(); _shiftAlone = !k.Shortcut; }
            return false;
        }
        _shiftAlone = false;
        _lastShiftTap = -1;
        if (!Enabled) return false;

        KeyEvent e = ToEvent(k);
        if (e.Kind == KeyKind.Modifier) return false;   // Ctrl and Alt are held, not typed: sending them again would tap them
        bool busy = Busy;
        KeyAction a = _engine.Process(e);
        if (!a.Swallow)
        {
            if (!busy) return false;
            send.Add(Replay(k));   // something is still on its way: this key must come after it
        }
        else Apply(k, a, send);
        _swallowedDown.Add(k.Vk);
        return true;
    }

    private bool OnKeyUp(RawKey k)
    {
        if (IsShift(k.Vk))
        {
            long now = _clock();
            bool tap = _shiftAlone && _shiftDownAt >= 0 && now - _shiftDownAt < DoubleShiftMs;
            _shiftDownAt = -1;
            if (tap && Enabled && SwapOnDoubleShift)
            {
                if (_lastShiftTap >= 0 && now - _lastShiftTap < DoubleShiftMs)
                {
                    _lastShiftTap = -1;
                    PendingSwap = true;   // the app asks for it with Swap(), outside the hook
                    return false;
                }
                _lastShiftTap = now;
            }
            return false;
        }
        return _swallowedDown.Remove(k.Vk);
    }

    /// <summary>Shift was tapped twice; call <see cref="Swap"/> to swap the last word.</summary>
    public bool PendingSwap { get; private set; }

    public void Swap(Layout layout, List<Output> send)
    {
        send.Clear();
        PendingSwap = false;
        KeyAction a = _engine.Process(new KeyEvent(KeyKind.SwapLastWord, layout));
        if (a.Swallow) Apply(default, a, send, replayable: false);
    }

    /// <summary>Typing paused: the engine may still respell the last word (spelling judged one word later).</summary>
    public void Flush(List<Output> send)
    {
        send.Clear();
        if (!Enabled) return;
        KeyAction a = _engine.Flush();
        if (a.Swallow) Apply(default, a, send, replayable: false);
    }

    private static void Apply(RawKey k, KeyAction a, List<Output> send, bool replayable = true)
    {
        if (a.SendKeyFirst && replayable) send.Add(Output.KeyPress(k.Vk));
        if (a.Backspaces > 0) send.Add(Output.Erase(a.Backspaces));
        if (a.Text.Length > 0) send.Add(Output.Type(a.Text));
        if (a.PressEnter) send.Add(Output.KeyPress(VkReturn));
        if (a.ReplayKey && replayable) send.Add(Replay(k));
        if (a.SwitchTo is Layout to) send.Add(Output.Switch(to));
    }

    /// <summary>The key sent again. Characters are typed directly, so Shift and the keyboard language at the time
    /// of sending do not matter; accent keys and control keys are pressed as keys.</summary>
    public static Output Replay(RawKey k)
    {
        if (k.Vk is VkSpace) return Output.KeyPress(k.Vk, ' ');
        // With Ctrl or Alt it is a shortcut (Ctrl+V): the key itself must be pressed, not its letter typed.
        if (!k.Shortcut && ToKey(k.Vk, k.Shift, k.CapsLock) is Key key && !(k.Layout == Layout.Greek && Keyboard.IsDeadKey(key)))
        {
            char? c = k.Layout == Layout.Greek ? Keyboard.Greek(key) : Keyboard.English(key);
            if (c is char ch) return Output.KeyPress(k.Vk, ch);
        }
        return Output.KeyPress(k.Vk);
    }

    public static bool IsShift(int vk) => vk is VkShift or VkLShift or VkRShift;

    public static KeyEvent ToEvent(RawKey k)
    {
        KeyKind kind = k.Vk switch
        {
            VkSpace => KeyKind.Space,
            VkReturn => KeyKind.Enter,
            VkTab => KeyKind.Tab,
            VkBack => KeyKind.Backspace,
            VkShift or VkLShift or VkRShift or VkControl or VkMenu or VkCapital
                or 0xA2 or 0xA3 or 0xA4 or 0xA5 or 0x5B or 0x5C => KeyKind.Modifier,
            _ => KeyKind.Key,
        };
        if (kind == KeyKind.Key)
        {
            if (k.Shortcut || ToKey(k.Vk, k.Shift, k.CapsLock) is not Key key) return new KeyEvent(KeyKind.Other, k.Layout);
            return new KeyEvent(KeyKind.Key, k.Layout, key);
        }
        return new KeyEvent(kind, k.Layout, WithShortcut: k.Shortcut && kind != KeyKind.Modifier);
    }

    /// <summary>The physical key by what it types on a US keyboard (see <see cref="Key"/>); null for keys that type
    /// nothing, such as arrows and F-keys.</summary>
    public static Key? ToKey(int vk, bool shift, bool capsLock)
    {
        if (vk is >= 0x41 and <= 0x5A) return new Key((char)('a' + vk - 0x41), shift ^ capsLock);
        if (vk is >= 0x30 and <= 0x39) return new Key((char)('0' + vk - 0x30), shift);
        if (vk is >= 0x60 and <= 0x69) return new Key((char)('0' + vk - 0x60), false);   // number pad
        return vk switch
        {
            0xBA => new Key(';', shift),
            0xBB => new Key('=', shift),
            0xBC => new Key(',', shift),
            0xBD => new Key('-', shift),
            0xBE => new Key('.', shift),
            0xBF => new Key('/', shift),
            0xC0 => new Key('`', shift),
            0xDB => new Key('[', shift),
            0xDC => new Key('\\', shift),
            0xDD => new Key(']', shift),
            0xDE => new Key('\'', shift),
            0x6A => new Key('8', true),    // number pad * + - . /
            0x6B => new Key('=', true),
            0x6D => new Key('-', false),
            0x6E => new Key('.', false),
            0x6F => new Key('/', false),
            _ => null,
        };
    }
}
