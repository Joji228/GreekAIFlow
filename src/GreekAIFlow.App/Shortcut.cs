namespace GreekAIFlow.App;

/// <summary>The pause shortcut: names keys for display and checks that a combination is safe to take.</summary>
internal static class Shortcut
{
    public const uint DefaultMods = Win32.MOD_CONTROL | Win32.MOD_ALT, DefaultVk = 'G';

    public static string Name(uint mods, uint vk)
    {
        var parts = new List<string>(5);
        if ((mods & Win32.MOD_CONTROL) != 0) parts.Add("Ctrl");
        if ((mods & Win32.MOD_ALT) != 0) parts.Add("Alt");
        if ((mods & Win32.MOD_SHIFT) != 0) parts.Add("Shift");
        if ((mods & Win32.MOD_WIN) != 0) parts.Add("Win");
        if (vk != 0) parts.Add(KeyName(vk));   // 0: modifiers alone
        return string.Join("+", parts);
    }

    private static string KeyName(uint vk) => vk switch
    {
        >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)vk).ToString(),
        >= 0x70 and <= 0x87 => "F" + (vk - 0x6F),
        >= 0x60 and <= 0x69 => "Num " + (vk - 0x60),
        0x14 => "Caps Lock", 0x20 => "Space", 0x13 => "Pause", 0x91 => "Scroll Lock", 0x2D => "Insert", 0x2E => "Delete",
        0x24 => "Home", 0x23 => "End", 0x21 => "Page Up", 0x22 => "Page Down",
        0x25 => "Left", 0x26 => "Up", 0x27 => "Right", 0x28 => "Down", 0x08 => "Backspace", 0x0D => "Enter",
        0xC0 => "`", 0xBD => "-", 0xBB => "=", 0xDB => "[", 0xDD => "]", 0xDC => "\\", 0xBA => ";", 0xDE => "'",
        0xBC => ",", 0xBE => ".", 0xBF => "/", 0x6A => "Num *", 0x6B => "Num +", 0x6D => "Num -", 0x6F => "Num /",
        _ => $"#{vk}",
    };

    /// <summary>Keys that only change other keys: wait for the real one.</summary>
    public static bool IsModifier(int vk) => vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or (>= 0xA0 and <= 0xA5) or 0x14;

    /// <summary>
    /// A shortcut must not get in the way of typing: it needs Ctrl, Alt or Win, unless it is a key that types
    /// nothing (F1–F24, Pause, Scroll Lock).
    /// </summary>
    public static bool Allowed(uint mods, uint vk) =>
        vk is (>= 0x70 and <= 0x87) or 0x13 or 0x91 || (mods & (Win32.MOD_CONTROL | Win32.MOD_ALT | Win32.MOD_WIN)) != 0;
}
