using System.Text.Json;
using Microsoft.Win32;

namespace GreekAIFlow.App;

/// <summary>The user's choices, kept in %AppData%\GreekAIFlow\settings.json.</summary>
internal sealed class Settings
{
    public bool On { get; set; } = true;
    public bool Spelling { get; set; }
    public bool SwitchKeyboard { get; set; } = true;
    public bool SwapOnDoubleShift { get; set; } = true;

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GreekAIFlow");
    private static string File => Path.Combine(Folder, "settings.json");
    /// <summary>Words never to change, one per line. Undoing a fix adds the word here.</summary>
    public static string KeptWordsFile => Path.Combine(Folder, "words-left-alone.txt");

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(System.IO.File.ReadAllText(File)) ?? new Settings(); }
        catch { return new Settings(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        System.IO.File.WriteAllText(File, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    public static IEnumerable<string> LoadKeptWords() =>
        System.IO.File.Exists(KeptWordsFile) ? System.IO.File.ReadAllLines(KeptWordsFile).Where(l => l.Trim().Length > 0) : [];

    public static void AddKeptWord(string word)
    {
        Directory.CreateDirectory(Folder);
        System.IO.File.AppendAllLines(KeptWordsFile, [word.Trim()]);
    }

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool StartsWithWindows
    {
        get
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue("GreekAIFlow") is string;
        }
        set
        {
            using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("GreekAIFlow", $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue("GreekAIFlow", false);
        }
    }
}
