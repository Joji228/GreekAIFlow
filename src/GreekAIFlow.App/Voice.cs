using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace GreekAIFlow.App;

/// <summary>
/// VoiceType: hold a key or a combination (left Alt at first), speak Greek or English (also mixed), let go. Optional: the speech models are downloaded only
/// when the user asks for them, and nothing of it is loaded while it is off. The microphone, the recognition, the typing
/// and the pill on the screen are in native/voicetype (Rust); here are its models, its state and its key.
/// </summary>
internal static partial class Voice
{
    public enum State { Off, Loading, Ready, Failed }

    // ------------------------------------------------------------------ the models

    private readonly record struct SpeechFile(string Name, long Bytes, long Unpacked, string Sha256);

    /// <summary>Packed (gzip), from one fixed revision of the authors' page, so the checksums stay true.</summary>
    private const string Source = "https://huggingface.co/TelegramMessenger/TinyASR/resolve/fd84d0d9d53869464859e521b7e783ddae89f056/models/";
    public const string AboutUrl = "https://huggingface.co/TelegramMessenger/TinyASR";

    private static readonly SpeechFile[] Files =
    [
        new("el.tzf", 35845004, 40113843, "d3f8672c1908d2bcc34c92ee33b32ea89deea0c0e94559b923d5b4a7f3cc2361"),
        new("en-ru-uk.tzf", 33400935, 38257705, "5215d4e6c90b9c119f1267862d83833ba5b6ea9c28c5df4ebefe4265e26f2f53"),
        new("silero_vad.onnx", 1936861, 2204103, "4f4fd094f7d05a852d037c5c190c91fd2c0b87047f4f788da63ad7322e7fbc13"),
        new("tinylid.bin", 3877996, 4443098, "40237963d6012b31ac8a62a3efe887f0a1a1a07ed6dd99bf0b3e48b739029876"),
    ];

    public static string Folder => Path.Combine(Models.Folder, "voicetype");
    public static long DownloadBytes => Files.Sum(f => f.Bytes);
    public static long DiskBytes => Files.Sum(f => f.Unpacked);
    /// <summary>For the page check: draw the page as it is with the models (true) or without (false).</summary>
    public static bool? Pretend;

    private static bool Here(SpeechFile f) => new FileInfo(Path.Combine(Folder, f.Name)) is { Exists: true } info && info.Length == f.Unpacked;
    private static bool _installed;
    public static bool Installed => Pretend ?? _installed;
    public static int? Progress { get; private set; }
    public static bool DownloadFailed { get; private set; }

    private static bool _thenOn;

    /// <summary>Downloads what is missing. Dictation stays off until the user switches it on, unless the button pressed
    /// said it would be switched on (<paramref name="thenOn"/>).</summary>
    public static void Download(bool thenOn = false)
    {
        _thenOn |= thenOn;
        if (Progress != null || Installed) return;
        Progress = 0;
        DownloadFailed = false;
        Ui.Refresh();
        Task.Run(async () =>
        {
            string part = Path.Combine(Folder, "download.part"), open = Path.Combine(Folder, "unpacked.part");
            try
            {
                Directory.CreateDirectory(Folder);
                long before = 0;
                int shown = 0;
                foreach (SpeechFile f in Files)
                {
                    if (!Here(f))
                    {
                        using (var response = await Updater.Http.GetAsync(Source + f.Name + ".gz", HttpCompletionOption.ResponseHeadersRead))
                        {
                            response.EnsureSuccessStatusCode();
                            await using var from = await response.Content.ReadAsStreamAsync();
                            await using var to = File.Create(part);
                            var buffer = new byte[81920];
                            long got = 0;
                            int read;
                            while ((read = await from.ReadAsync(buffer)) > 0)
                            {
                                await to.WriteAsync(buffer.AsMemory(0, read));
                                got += read;
                                int percent = (int)Math.Min(99, (before + got) * 100 / DownloadBytes);
                                if (percent != shown) { shown = percent; App.OnMain(() => { Progress = percent; Ui.Refresh(); }); }
                            }
                        }
                        string actual;
                        await using (var file = File.OpenRead(part)) actual = Convert.ToHexStringLower(await SHA256.HashDataAsync(file));
                        if (actual != f.Sha256) throw new InvalidDataException($"{f.Name}: the download is not the expected file (SHA-256).");
                        await using (var packed = new GZipStream(File.OpenRead(part), CompressionMode.Decompress))
                        await using (var to = File.Create(open)) await packed.CopyToAsync(to);
                        File.Move(open, Path.Combine(Folder, f.Name), true);
                        File.Delete(part);
                    }
                    before += f.Bytes;
                }
                App.OnMain(() =>
                {
                    Progress = null;
                    if (App.Uninstalled) { Models.RemoveAll(); return; }
                    Look();
                    bool on = _thenOn;
                    _thenOn = false;
                    App.Change(s => s.VoiceType |= on);   // starts it if it is on, and shows the page anew
                });
            }
            catch (Exception e)
            {
                try { File.Delete(part); File.Delete(open); } catch { }
                App.OnMain(() => { App.Log(e); Progress = null; _thenOn = false; DownloadFailed = true; Ui.Refresh(); });
            }
        });
    }

    /// <summary>Switches dictation off and removes its models from this PC.</summary>
    public static void Delete()
    {
        App.Change(s => s.VoiceType = false);   // stops it first
        try { if (Directory.Exists(Folder)) Directory.Delete(Folder, true); } catch (Exception e) { App.Log(e); }
        Look();
        Ui.Refresh();
    }

    /// <summary>Looks on the disk whether the models are there.</summary>
    public static void Look() => _installed = Files.All(Here);

    // ------------------------------------------------------------------ the key to hold

    public const uint DefaultKey = 0xA4;   // left Alt

    /// <summary>
    /// Keys that can be spared for speaking: left Alt, right Ctrl, Caps Lock, F1-F24, Insert, Pause, Scroll Lock, Menu.
    /// Not right Alt: with Greek and other layouts it is AltGr, which writes € and more.
    /// </summary>
    public static bool KeyAllowed(uint vk) => vk is 0xA4 or 0xA3 or 0x14 or (>= 0x70 and <= 0x87) or 0x2D or 0x13 or 0x91 or 0x5D;

    /// <summary>
    /// What can be held: one key from <see cref="KeyAllowed"/> (no modifiers), two or more modifiers (vk 0), or a key with
    /// modifiers, under the pause shortcut's rule. Not Alt+Shift, which changes the keyboard language, nor the keys of
    /// copy, paste, cut, undo, select all, lock, switching windows and closing one.
    /// </summary>
    public static bool Allowed(uint mods, uint vk)
    {
        if (mods == 0) return KeyAllowed(vk);
        if (vk == 0) return BitOperations.PopCount(mods) >= 2 && mods != (Win32.MOD_ALT | Win32.MOD_SHIFT);
        if (vk == Win32.VK_ESCAPE || vk != 0x14 && Shortcut.IsModifier((int)vk)) return false;
        if (mods == Win32.MOD_CONTROL && vk is 'C' or 'V' or 'X' or 'Z' or 'A' || mods == Win32.MOD_WIN && vk == 'L') return false;
        if (mods == Win32.MOD_ALT && vk is 0x09 or 0x73) return false;   // Alt+Tab, Alt+F4
        return Shortcut.Allowed(mods, vk);
    }

    // ------------------------------------------------------------------ on and off

    public static State Now { get; private set; }
    public static string Error { get; private set; } = "";
    /// <summary>A dictation was typed since the start, so there is one to copy.</summary>
    public static bool HasLast { get; private set; }
    private static int _speaking;
    /// <summary>From the press of the key (or a double tap) until the text stands there.</summary>
    public static bool Busy => _speaking > 0;

    /// <summary>With GREEKAIFLOW_HOME set (a test copy), made-up key presses count as real ones.</summary>
    public static readonly bool Testing = Settings.TestHome != null;

    /// <summary>Starts or stops it as the settings say.</summary>
    public static unsafe void Apply(Settings s)
    {
        bool want = s.VoiceType && _installed && !App.Uninstalled;
        if (!want)
        {
            if (Ui.VoiceRecording) Ui.StopRecording();   // its key cannot be changed while it is off
            Stop();
            return;
        }
        try
        {
            vt_settings(s.VoiceLanguage, s.VoiceLive ? 1 : 0, s.VoiceKey, s.VoiceMods, s.VoiceDouble ? 1 : 0, s.VoiceSound ? 1 : 0);
            if (Now != State.Off) return;
            Now = State.Loading;
            string folder = Folder;
            fixed (char* p = folder) vt_start((ushort*)p, (nuint)folder.Length, &OnEvent);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            App.Log(e);   // built without native/voicetype
            Now = State.Failed;
            Error = e.Message;
        }
    }

    public static void Stop()
    {
        if (Now is State.Loading or State.Ready) vt_stop();
        Now = State.Off;
        _speaking = 0;
    }

    /// <summary>A key from the keyboard hook. True: it is VoiceType's and goes no further.</summary>
    public static unsafe bool OnKey(Win32.KBDLLHOOKSTRUCT* key, bool down, out bool starts)
    {
        starts = false;
        if (Now is not (State.Loading or State.Ready)) return false;
        int result = vt_key(key->vkCode, key->scanCode, key->flags, key->time, down ? 1 : 0);
        starts = result == 3;
        if (starts) _speaking++;
        return result != 0;
    }

    /// <summary>The screen was locked or the PC is going to sleep: a dictation ends there, so that the microphone does not
    /// stay open. What was said is kept to copy from the tray.</summary>
    public static void Interrupt()
    {
        if (Now is State.Loading or State.Ready) vt_interrupt();
    }

    public static void CopyLast()
    {
        if (HasLast) vt_copy_last();
    }

    // ------------------------------------------------------------------ what the library says

    private enum Event { Ready = 1, Failed, NoMicrophone, Silent, Typed, Moved, Nothing }

    /// <summary>Called on the library's own thread.</summary>
    [UnmanagedCallersOnly]
    private static void OnEvent(int e, int ms) => App.OnMain(() => Happened((Event)e));

    private static unsafe void Happened(Event e)
    {
        if (Now == State.Off) return;   // switched off meanwhile
        switch (e)
        {
            case Event.Ready: Now = State.Ready; break;
            case Event.Failed:
                Now = State.Failed;
                _speaking = 0;
                char* text = stackalloc char[300];
                Error = new string(text, 0, (int)vt_error((ushort*)text, 300));
                App.Log(new InvalidOperationException("VoiceType: " + Error));
                break;
            default:
                _speaking = Math.Max(0, _speaking - 1);
                App.DictationEnded();
                if (e is Event.Typed or Event.Moved) HasLast = true;
                if (e == Event.NoMicrophone) App.Say(Texts.VoiceNoMicTitle, Texts.VoiceNoMic);
                if (e == Event.Silent) App.Say(Texts.VoiceSilentTitle, Texts.VoiceNoMic);
                if (e == Event.Moved) App.Say(Texts.VoiceMovedTitle, Texts.VoiceMoved);
                break;
        }
        Ui.Refresh();
    }

    // A DLL beside the exe in local builds; linked into the exe in the released one (see the project file).
    [LibraryImport("voicetype")] private static unsafe partial void vt_start(ushort* folder, nuint length, delegate* unmanaged<int, int, void> events);
    [LibraryImport("voicetype")] private static unsafe partial void vt_stop();
    [LibraryImport("voicetype")] private static unsafe partial void vt_settings(int language, int live, uint key, uint mods, int twice, int sound);
    [LibraryImport("voicetype")] private static unsafe partial int vt_key(uint vk, uint scan, uint flags, uint time, int down);
    [LibraryImport("voicetype")] private static unsafe partial int vt_copy_last();
    [LibraryImport("voicetype")] private static unsafe partial void vt_interrupt();
    [LibraryImport("voicetype")] private static unsafe partial nuint vt_error(ushort* to, nuint room);
}
