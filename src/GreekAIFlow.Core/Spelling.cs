using System.Text;

namespace GreekAIFlow;

/// <summary>
/// The spelling fixes to consider for a Greek word: the accent on another vowel or none, and one vowel sound
/// spelled another way ([i]: ι η υ ει οι; [o]: ο ω; [e]: ε αι). Same rules as gaf/spelling.py.
/// </summary>
public static class Spelling
{
    private static readonly Dictionary<char, char> Plain = new()
    {
        ['ά'] = 'α', ['έ'] = 'ε', ['ή'] = 'η', ['ί'] = 'ι', ['ό'] = 'ο', ['ύ'] = 'υ', ['ώ'] = 'ω', ['ΐ'] = 'ϊ', ['ΰ'] = 'ϋ',
    };
    private static readonly Dictionary<char, char> Tonos = new()
    {
        ['α'] = 'ά', ['ε'] = 'έ', ['η'] = 'ή', ['ι'] = 'ί', ['ο'] = 'ό', ['υ'] = 'ύ', ['ω'] = 'ώ',
    };
    private static readonly string[] Digraphs = { "ει", "οι", "υι", "αι", "ου", "αυ", "ευ" };
    private static readonly string[][] Sounds = { new[] { "ι", "η", "υ", "ει", "οι" }, new[] { "ο", "ω" }, new[] { "ε", "αι" } };

    private static bool IsGreek(char c) => c is >= 'Ͱ' and <= 'Ͽ';

    public static string PlainOf(string word)
    {
        StringBuilder sb = new StringBuilder(word.Length);
        foreach (char c in word) sb.Append(Plain.TryGetValue(c, out char p) ? p : c);
        return sb.ToString();
    }

    private static List<(int Start, int End)> Groups(string w)
    {
        var spans = new List<(int, int)>();
        int i = 0;
        while (i < w.Length)
        {
            if (i + 1 < w.Length && Digraphs.Contains(w.Substring(i, 2))) { spans.Add((i, i + 2)); i += 2; }
            else if ("αεηιουω".Contains(w[i])) { spans.Add((i, i + 1)); i++; }
            else i++;
        }
        return spans;
    }

    private static List<string> SpellingVariants(string w)
    {
        var outList = new List<string> { w };
        foreach (var (a, b) in Groups(w))
        {
            string s = w[a..b];
            foreach (string[] group in Sounds)
                if (group.Contains(s))
                    foreach (string t in group)
                        if (t != s) outList.Add(w[..a] + t + w[b..]);
        }
        return outList.Distinct().ToList();
    }

    private static List<string> AccentVariants(string w)
    {
        var outList = new List<string> { w };
        foreach (var (_, b) in Groups(w))
        {
            int i = b - 1;
            if (Tonos.TryGetValue(w[i], out char t)) outList.Add(w[..i] + t + w[(i + 1)..]);
        }
        return outList;
    }

    /// <summary>The fixes to consider, the word itself first; empty if the word is not one to touch.</summary>
    public static List<string> Candidates(string word)
    {
        if (word.Length < 2 || !word.All(IsGreek) || word.All(c => !char.IsLower(c))) return new List<string>();
        string low = word.ToLowerInvariant();
        string b = PlainOf(low);
        if (b.Contains('ϊ') || b.Contains('ϋ')) return new List<string>();
        bool finalSigma = b.EndsWith('ς');
        var result = new List<string> { word };
        foreach (string spelled in SpellingVariants(b))
            foreach (string accented in AccentVariants(spelled))
            {
                string cand = char.IsUpper(word[0]) ? char.ToUpperInvariant(accented[0]) + accented[1..] : accented;
                if (finalSigma && !cand.EndsWith('ς')) continue;
                result.Add(cand);
            }
        return result.Distinct().ToList();
    }
}
