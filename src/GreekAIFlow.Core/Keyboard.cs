using System.Text;

namespace GreekAIFlow;

/// <summary>The keyboard language that is on.</summary>
public enum Layout { English, Greek }

/// <summary>
/// A physical key, named by what it types on a US keyboard without Shift: 'a'–'z', '0'–'9', and ` - = [ ] \ ; ' , . /
/// and space. <see cref="Shift"/> means Shift for symbols, "comes out capital" for letters (Shift xor Caps Lock).
/// </summary>
public readonly record struct Key(char Code, bool Shift)
{
    public bool IsLetter => Code is >= 'a' and <= 'z';
    public bool IsDigit => Code is >= '0' and <= '9';
    public override string ToString() => Shift ? "⇧" + Code : Code.ToString();
}

/// <summary>What the US English and the standard Windows Greek layouts type.</summary>
public static class Keyboard
{
    private const string Latin = "abcdefghijklmnopqrstuvwxyz";
    private const string GreekLower = "αβψδεφγηιξκλμνοπ;ρστθωςχυζ";
    private const string GreekUpper = "ΑΒΨΔΕΦΓΗΙΞΚΛΜΝΟΠ:ΡΣΤΘΩ\0ΧΥΖ"; // Shift+W is an accent key
    private const string UsPlain = @" `1234567890-=[]\;',./";
    private const string UsShift = " ~!@#$%^&*()_+{}|:\"<>?";

    /// <summary>Accent keys on the Greek layout: they type nothing and put their accent on the next letter.</summary>
    private static readonly Dictionary<Key, (string Marks, char Alone)> Dead = new()
    {
        [new Key(';', false)] = ("́", '΄'),
        [new Key(';', true)] = ("̈", '¨'),
        [new Key('w', true)] = ("̈́", '΅'),
    };

    public static Layout Other(Layout l) => l == Layout.English ? Layout.Greek : Layout.English;

    public static bool IsDeadKey(Key k) => Dead.ContainsKey(k);

    /// <summary>Letters, digits and the accent key make up a word; any other key ends it.</summary>
    public static bool IsWordKey(Key k) => k.IsLetter || (k.IsDigit && !k.Shift) || k.Code == ';';

    public static char? English(Key k)
    {
        if (k.IsLetter) return k.Shift ? char.ToUpperInvariant(k.Code) : k.Code;
        int i = UsPlain.IndexOf(k.Code);
        return i < 0 ? null : k.Shift ? UsShift[i] : UsPlain[i];
    }

    /// <summary>What a key types on the Greek layout by itself (null for accent keys).</summary>
    public static char? Greek(Key k)
    {
        if (Dead.ContainsKey(k)) return null;
        if (k.IsLetter) return (k.Shift ? GreekUpper : GreekLower)[Latin.IndexOf(k.Code)];
        if (k.Code == ';') return null;
        int i = UsPlain.IndexOf(k.Code);
        return i < 0 ? null : k.Shift ? UsShift[i] : UsPlain[i];
    }

    /// <summary>The text the keys type on the layout, as Windows shows it; null if an accent key is left waiting.</summary>
    public static string? Type(IReadOnlyList<Key> keys, Layout layout)
    {
        StringBuilder sb = new StringBuilder(keys.Count);
        for (int i = 0; i < keys.Count; i++)
        {
            Key k = keys[i];
            if (layout == Layout.English) { if (English(k) is char e) sb.Append(e); else return null; continue; }
            if (Dead.TryGetValue(k, out var dead))
            {
                if (i + 1 >= keys.Count || Dead.ContainsKey(keys[i + 1]) || Greek(keys[i + 1]) is not char next) return null;
                string joined = (next + dead.Marks).Normalize(NormalizationForm.FormC);
                if (joined.Length == 1) sb.Append(joined); else sb.Append(dead.Alone).Append(next);
                i++;
                continue;
            }
            if (Greek(k) is char g) sb.Append(g); else return null;
        }
        return sb.ToString();
    }

    /// <summary>
    /// What Windows shows for the keys, and whether a Space after them is used up: an accent key left waiting
    /// before Space shows the accent alone (¨) and the Space types nothing.
    /// </summary>
    public static (string? Text, bool EatsSpace) Render(IReadOnlyList<Key> keys, Layout layout)
    {
        string? text = Type(keys, layout);
        if (text != null) return (text, false);
        if (layout == Layout.Greek && keys.Count > 0 && Dead.TryGetValue(keys[^1], out var dead))
        {
            string? head = Type(keys.Take(keys.Count - 1).ToList(), layout);
            if (head != null) return (head + dead.Alone, true);
        }
        return (null, false);
    }

    private static readonly Dictionary<char, Key[]> EnglishKeys = BuildEnglish();
    private static readonly Dictionary<char, Key[]> GreekKeys = BuildGreek();

    /// <summary>The keys that type the text on the layout, or null if some character can't be typed there.</summary>
    public static List<Key>? KeysFor(string text, Layout layout)
    {
        var map = layout == Layout.English ? EnglishKeys : GreekKeys;
        List<Key> keys = new List<Key>(text.Length + 2);
        foreach (char c in text)
        {
            if (!map.TryGetValue(c, out Key[]? ks)) return null;
            keys.AddRange(ks);
        }
        return keys;
    }

    private static IEnumerable<Key> AllKeys()
    {
        foreach (char c in Latin + UsPlain)
        {
            yield return new Key(c, false);
            yield return new Key(c, true);
        }
    }

    private static Dictionary<char, Key[]> BuildEnglish()
    {
        var map = new Dictionary<char, Key[]>();
        foreach (Key k in AllKeys()) if (English(k) is char c) map.TryAdd(c, new[] { k });
        return map;
    }

    private static Dictionary<char, Key[]> BuildGreek()
    {
        var map = new Dictionary<char, Key[]>();
        List<Key> all = AllKeys().ToList();
        foreach (Key k in all) if (Greek(k) is char c && c != '\0') map.TryAdd(c, new[] { k });
        foreach (Key d in Dead.Keys)
            foreach (Key k in all)
                if (Type(new[] { d, k }, Layout.Greek) is { Length: 1 } s) map.TryAdd(s[0], new[] { d, k });
        return map;
    }
}
