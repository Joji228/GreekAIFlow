using System.Runtime.InteropServices;

namespace GreekAIFlow.App;

/// <summary>
/// Watches the keyboard and mouse, passes keys through <see cref="InputPipeline"/>, and sends its fixes to the
/// window. Runs on the UI thread: Windows calls the hooks from its message loop.
/// </summary>
internal sealed class Hooks : IDisposable
{
    /// <summary>Marks the app's own input, so the hook can tell it from the user's.</summary>
    private static readonly UIntPtr Mark = new(0x47414631);

    private readonly InputPipeline _pipeline;
    private readonly Keyboards _keyboards;
    private readonly Native.HookProc _keyProc, _mouseProc;   // kept alive: Windows holds pointers to them
    private readonly List<Output> _send = new();
    private readonly List<Native.INPUT> _inputs = new();
    private IntPtr _keyHook, _mouseHook, _window;
    private bool _capsLock;

    public long LastKeyAt { get; private set; }
    public IntPtr Window => _window;

    public Hooks(InputPipeline pipeline, Keyboards keyboards)
    {
        _pipeline = pipeline;
        _keyboards = keyboards;
        _keyProc = OnKey;
        _mouseProc = OnMouse;
        _capsLock = (Native.GetKeyState(InputPipeline.VkCapital) & 1) != 0;
        IntPtr module = Native.GetModuleHandle(null);
        _keyHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _keyProc, module, 0);
        _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, module, 0);
        if (_keyHook == IntPtr.Zero) throw new InvalidOperationException($"keyboard hook failed ({Marshal.GetLastWin32Error()})");
    }

    private IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return Native.CallNextHookEx(_keyHook, code, wParam, lParam);
        var info = Marshal.PtrToStructure<Native.KBDLLHOOKSTRUCT>(lParam);
        if ((info.flags & Native.LLKHF_INJECTED) != 0)
        {
            if (info.dwExtraInfo == Mark) _pipeline.Delivered();
            return Native.CallNextHookEx(_keyHook, code, wParam, lParam);
        }
        int msg = wParam.ToInt32();
        bool down = msg is Native.WM_KEYDOWN or Native.WM_SYSKEYDOWN;
        int vk = (int)info.vkCode;
        try
        {
            IntPtr window = Native.GetForegroundWindow();
            if (window != _window)
            {
                _window = window;
                _pipeline.Reset();
                _capsLock = (Native.GetKeyState(InputPipeline.VkCapital) & 1) != 0;
            }
            if (down && vk == InputPipeline.VkCapital) _capsLock = !_capsLock;
            if (down) LastKeyAt = Environment.TickCount64;
            bool shortcut = Native.Down(InputPipeline.VkControl) || Native.Down(InputPipeline.VkMenu)
                            || Native.Down(0x5B) || Native.Down(0x5C);
            var raw = new RawKey(vk, down, _keyboards.Current(window), Native.Down(InputPipeline.VkShift), _capsLock, shortcut);
            bool swallow = _pipeline.OnKey(raw, _send);
            Send(_send);
            if (_pipeline.PendingSwap)
            {
                _pipeline.Swap(_keyboards.Current(window), _send);
                Send(_send);
            }
            if (swallow) return 1;
        }
        catch (Exception e)
        {
            // Never break the user's typing: forget the state and let the key through.
            App.Log(e);
            _pipeline.Reset();
        }
        return Native.CallNextHookEx(_keyHook, code, wParam, lParam);
    }

    private IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code >= 0 && wParam.ToInt32() is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN or Native.WM_MBUTTONDOWN or Native.WM_XBUTTONDOWN)
            _pipeline.Reset();   // the caret may have moved
        return Native.CallNextHookEx(_mouseHook, code, wParam, lParam);
    }

    /// <summary>Typing paused: let the engine judge the last word's spelling.</summary>
    public void Flush()
    {
        if (Native.GetForegroundWindow() != _window) return;
        _pipeline.Flush(_send);
        Send(_send);
    }

    private void Send(List<Output> outputs)
    {
        foreach (Output o in outputs)
        {
            switch (o.Kind)
            {
                case OutputKind.Key when o.Char != '\0': AddChar(o.Char); break;
                case OutputKind.Key: AddKey((ushort)o.Vk); break;
                case OutputKind.Backspaces: for (int i = 0; i < o.Count; i++) AddKey(InputPipeline.VkBack); break;
                case OutputKind.Text: foreach (char c in o.Text) { if (c == '\n') AddKey(InputPipeline.VkReturn); else AddChar(c); } break;
                case OutputKind.SwitchLayout: Flush(_inputs); _keyboards.Switch(_window, o.Layout); break;
            }
        }
        Flush(_inputs);
    }

    private void Flush(List<Native.INPUT> inputs)
    {
        if (inputs.Count == 0) return;
        Native.INPUT[] array = inputs.ToArray();
        inputs.Clear();
        uint sent = Native.SendInput((uint)array.Length, array, Marshal.SizeOf<Native.INPUT>());
        _pipeline.Sent((int)sent);
    }

    private void AddKey(ushort vk)
    {
        _inputs.Add(Input(vk, 0, 0));
        _inputs.Add(Input(vk, 0, Native.KEYEVENTF_KEYUP));
    }

    private void AddChar(char c)
    {
        _inputs.Add(Input(0, c, Native.KEYEVENTF_UNICODE));
        _inputs.Add(Input(0, c, Native.KEYEVENTF_UNICODE | Native.KEYEVENTF_KEYUP));
    }

    private static Native.INPUT Input(ushort vk, ushort scan, uint flags) =>
        new() { type = Native.INPUT_KEYBOARD, ki = new Native.KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags, dwExtraInfo = Mark } };

    public void Dispose()
    {
        if (_keyHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_keyHook);
        if (_mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_mouseHook);
        _keyHook = _mouseHook = IntPtr.Zero;
    }
}
