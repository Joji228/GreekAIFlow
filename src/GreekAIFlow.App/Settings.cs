using Microsoft.Win32;

namespace GreekAIFlow.App;

/// <summary>The user's choices, in %AppData%\GreekAIFlow\settings.ini as plain "name=value" lines.</summary>
internal sealed class Settings
{
    public bool On = true;
    public bool Spelling;
    public bool SwitchKeyboard = true;
    public bool SwapOnDoubleShift = true;
    public bool Hotkey = true;
    /// <summary>The pause shortcut: MOD_ flags and a virtual-key code (Ctrl+Alt+G at first).</summary>
    public uint HotkeyMods = Shortcut.DefaultMods, HotkeyVk = Shortcut.DefaultVk;
    public bool Welcomed;
    /// <summary>How sure the model must be before retyping a word: 0 careful, 1 balanced (tested default), 2 eager.</summary>
    public int Sureness = 1;
    /// <summary>With spelling on: use the spellcheck model when it is downloaded.</summary>
    public bool Spellcheck = true;
    /// <summary>Undoing a fix adds the word to the words left alone (off: only that one word stays as typed).</summary>
    public bool RememberUndone;
    public long FixesTotal;
    /// <summary>"el", "en", or empty to follow the Windows language.</summary>
    public string Language = "";
    /// <summary>Programs where the app stays off, by file name ("keepass.exe").</summary>
    /// <summary>The model in use: a file name in the models folder, or empty for the one built in.</summary>
    public string Model = "";
    /// <summary>The Developer tab is shown: unlocked by clicking the version line on the About page 7 times.</summary>
    public bool Developer;
    /// <summary>The "Developer features" switch on that tab, for test models and experiments (none at the moment).</summary>
    public bool DevFeatures;
    /// <summary>With spelling on: also look for typos, with the typo search (on at first).</summary>
    public bool TypoFix = true;
    /// <summary>Use Epsilon 2 Spellcheck rather than Epsilon 1.1 Spellcheck.</summary>
    public bool Spellcheck2;
    /// <summary>VoiceType, dictation while a key is held (off until the user switches it on).</summary>
    public bool VoiceType;
    /// <summary>What is spoken: 0 Greek and English, also mixed; 1 Greek; 2 English.</summary>
    public int VoiceLanguage;
    /// <summary>The text appears while speaking, and is corrected on release.</summary>
    public bool VoiceLive = true;
    /// <summary>The key to hold while speaking (left Alt at first). With <see cref="VoiceMods"/>: the combination's key, 0 if none.</summary>
    public uint VoiceKey = Voice.DefaultKey;
    /// <summary>The modifiers (MOD_ flags) of a combination to hold instead of one key; 0: <see cref="VoiceKey"/> alone.</summary>
    public uint VoiceMods;
    /// <summary>A double tap of that key records hands-free, until it is pressed again.</summary>
    public bool VoiceDouble = true;
    /// <summary>A soft thump as it starts and stops listening.</summary>
    public bool VoiceSound = true;

    /// <summary>A test copy keeps its settings and models in this folder, and runs beside the normal one.</summary>
    public static readonly string? TestHome = Environment.GetEnvironmentVariable("GREEKAIFLOW_HOME") is { Length: > 0 } home ? home : null;
    public SortedSet<string> OffIn = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Newer models (file names) the user said no to, and those a notification has already told of.</summary>
    public SortedSet<string> Declined = new(StringComparer.OrdinalIgnoreCase), Announced = new(StringComparer.OrdinalIgnoreCase);

    public static string Folder => TestHome ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GreekAIFlow");
    private static string File => Path.Combine(Folder, "settings.ini");
    /// <summary>Words never to change, one per line. Undoing a fix adds the word here.</summary>
    public static string KeptWordsFile => Path.Combine(Folder, "words-left-alone.txt");
    public static string ErrorLog => Path.Combine(Folder, "errors.log");

    public static Settings Load()
    {
        var s = new Settings();
        try
        {
            if (!System.IO.File.Exists(File)) return s;
            bool? features = null, typoFix = null, spellcheck2 = null;
            uint holdKey = Voice.DefaultKey, holdMods = 0;
            // Up to 0.6.13 these two were developer features: the typo search, and the second spellcheck model under test.
            bool devSearch = true, devSpell2 = false;
            foreach (string line in System.IO.File.ReadAllLines(File))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line[..eq].Trim(), value = line[(eq + 1)..].Trim();
                bool flag = value == "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
                switch (key)
                {
                    case "on": s.On = flag; break;
                    case "spelling": s.Spelling = flag; break;
                    case "switch_keyboard": s.SwitchKeyboard = flag; break;
                    case "swap_on_double_shift": s.SwapOnDoubleShift = flag; break;
                    case "hotkey": s.Hotkey = flag; break;
                    case "hotkey_keys":
                    {
                        string[] parts = value.Split(',');
                        if (parts.Length == 2 && uint.TryParse(parts[0], out uint mods) && uint.TryParse(parts[1], out uint vk)
                            && vk is > 0 and < 256 && Shortcut.Allowed(mods & 0xF, vk))
                            (s.HotkeyMods, s.HotkeyVk) = (mods & 0xF, vk);
                        break;
                    }
                    case "welcomed": s.Welcomed = flag; break;
                    case "sureness": if (int.TryParse(value, out int sure)) s.Sureness = Math.Clamp(sure, 0, 2); break;
                    case "spellcheck_model": s.Spellcheck = flag; break;
                    case "remember_undone": s.RememberUndone = flag; break;
                    case "language": s.Language = value is "el" or "en" ? value : ""; break;
                    case "fixes_total": if (long.TryParse(value, out long fixes)) s.FixesTotal = Math.Max(0, fixes); break;
                    case "developer": s.Developer = flag; break;
                    case "developer_features": features = flag; break;
                    case "typo_search": devSearch = flag; break;
                    case "typo_fix": typoFix = flag; break;
                    case "cc2_spell": devSpell2 = flag; break;
                    case "spellcheck_2": spellcheck2 = flag; break;
                    case "model": s.Model = value.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 ? value : ""; break;
                    case "voicetype": s.VoiceType = flag; break;
                    case "voicetype_language": if (int.TryParse(value, out int spoken)) s.VoiceLanguage = Math.Clamp(spoken, 0, 2); break;
                    case "voicetype_live": s.VoiceLive = flag; break;
                    case "voicetype_key": if (uint.TryParse(value, out uint hold) && hold < 256) holdKey = hold; break;
                    case "voicetype_mods": if (uint.TryParse(value, out uint with)) holdMods = with & 0xF; break;
                    case "voicetype_double": s.VoiceDouble = flag; break;
                    case "voicetype_sound": s.VoiceSound = flag; break;
                    case "declined_models":
                        foreach (string id in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) s.Declined.Add(id);
                        break;
                    case "announced_models":
                        foreach (string id in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) s.Announced.Add(id);
                        break;
                    case "off_in":
                        foreach (string app in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) s.OffIn.Add(app);
                        break;
                }
            }
            if (Voice.Allowed(holdMods, holdKey)) (s.VoiceMods, s.VoiceKey) = (holdMods, holdKey);
            // Up to 0.6.11 developer mode had no switch of its own: whoever had it on keeps what they were testing.
            s.DevFeatures = features ?? s.Developer;
            // What someone chose in developer mode stays now that both are on the Models page.
            bool dev = s.Developer && s.DevFeatures;
            s.TypoFix = typoFix ?? devSearch;   // on unless it was switched off
            s.Spellcheck2 = spellcheck2 ?? (dev && devSpell2);
        }
        catch (Exception e) { App.Log(e); }
        return s;
    }

    public void Save()
    {
        if (App.Uninstalled) return;
        try
        {
            Directory.CreateDirectory(Folder);
            static string B(bool b) => b ? "1" : "0";
            System.IO.File.WriteAllText(File,
                $"on={B(On)}\nspelling={B(Spelling)}\nswitch_keyboard={B(SwitchKeyboard)}\nswap_on_double_shift={B(SwapOnDoubleShift)}\n" +
                $"hotkey={B(Hotkey)}\nhotkey_keys={HotkeyMods},{HotkeyVk}\nwelcomed={B(Welcomed)}\nsureness={Sureness}\nspellcheck_model={B(Spellcheck)}\nremember_undone={B(RememberUndone)}\nfixes_total={FixesTotal}\nlanguage={Language}\nmodel={Model}\ndeveloper={B(Developer)}\ndeveloper_features={B(DevFeatures)}\ntypo_fix={B(TypoFix)}\nspellcheck_2={B(Spellcheck2)}\n" +
                $"voicetype={B(VoiceType)}\nvoicetype_language={VoiceLanguage}\nvoicetype_live={B(VoiceLive)}\nvoicetype_key={VoiceKey}\nvoicetype_mods={VoiceMods}\nvoicetype_double={B(VoiceDouble)}\nvoicetype_sound={B(VoiceSound)}\n" +
                $"declined_models={string.Join(",", Declined)}\nannounced_models={string.Join(",", Announced)}\n" +
                $"off_in={string.Join(",", OffIn)}\n");
        }
        catch (Exception e) { App.Log(e); }
    }

    public static IEnumerable<string> LoadKeptWords()
    {
        try { return System.IO.File.Exists(KeptWordsFile) ? System.IO.File.ReadAllLines(KeptWordsFile).Where(l => l.Trim().Length > 0).ToArray() : []; }
        catch (Exception e) { App.Log(e); return []; }
    }

    public static void SaveKeptWords(IEnumerable<string> words)
    {
        if (App.Uninstalled) return;
        try
        {
            Directory.CreateDirectory(Folder);
            System.IO.File.WriteAllLines(KeptWordsFile, words);
        }
        catch (Exception e) { App.Log(e); }
    }

    public static void AddKeptWord(string word)
    {
        if (App.Uninstalled) return;
        try
        {
            Directory.CreateDirectory(Folder);
            // A file edited by hand may not end in a new line: the word must not join the last one.
            string before = System.IO.File.Exists(KeptWordsFile) ? System.IO.File.ReadAllText(KeptWordsFile) : "";
            string gap = before.Length > 0 && !before.EndsWith('\n') ? Environment.NewLine : "";
            System.IO.File.AppendAllText(KeptWordsFile, gap + word.Trim() + Environment.NewLine);
        }
        catch (Exception e) { App.Log(e); }
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <summary>After an update (a new exe with the version in its name), "start with Windows" moves to this exe. A
    /// portable copy does not take it from the installed one.</summary>
    public static void MoveStartupHere()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (TestHome == null && key?.GetValue("GreekAIFlow") is string path && !path.Trim('"').Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)
                && !(path.Trim('"').Equals(Setup.Exe, StringComparison.OrdinalIgnoreCase) && !Setup.IsThis))
                key.SetValue("GreekAIFlow", $"\"{Environment.ProcessPath}\"");
        }
        catch (Exception e) { App.Log(e); }
    }

    public static bool StartsWithWindows
    {
        get
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
                return key?.GetValue("GreekAIFlow") is string path && path.Trim('"').Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
        set
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("GreekAIFlow", $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue("GreekAIFlow", false);
        }
    }
}
