using Microsoft.Win32;

namespace GreekAIFlow.App;

/// <summary>
/// The copy the setup put on this PC (installer\GreekAIFlow.iss), if any. The app runs either as that copy or as a
/// portable one from the zip: the two update differently, and only the installed one has Windows' uninstaller.
/// </summary>
internal static class Setup
{
    /// <summary>The setup's entry in Windows' Installed apps: its AppId, and "_is1" as Inno Setup adds.</summary>
    private const string Entry = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{B6629F79-BA3A-4746-8E2F-6C2731C60AA7}_is1";

    /// <summary>The installed exe and its uninstaller, if they are there.</summary>
    public static string? Exe { get; }
    private static readonly string? Uninstaller;

    static Setup()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(Entry);
            if (key?.GetValue("InstallLocation") is not string folder || key.GetValue("UninstallString") is not string remove) return;
            string exe = Path.GetFullPath(Path.Combine(folder, "GreekAIFlow.exe"));
            if (!File.Exists(exe)) return;
            (Exe, Uninstaller) = (exe, remove.Trim('"'));
        }
        catch (Exception e) { App.Log(e); }
    }

    /// <summary>Whether this is the installed copy.</summary>
    public static bool IsThis => Exe != null && Exe.Equals(Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>Opens Windows' uninstaller, which asks once, closes the app and removes it with everything it saved.</summary>
    public static void Uninstall()
    {
        try { if (Uninstaller != null) System.Diagnostics.Process.Start(Uninstaller)?.Dispose(); }
        catch (Exception e) { App.Log(e); }
    }
}
