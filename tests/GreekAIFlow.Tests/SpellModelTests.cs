using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using GreekAIFlow;
using Xunit;
using Xunit.Abstractions;

namespace GreekAIFlow.Tests;

public class SpellModelTests(ITestOutputHelper output)
{
    private static readonly string SmallPath = Path.Combine(AppContext.BaseDirectory, "data", "spell_parity.gafm");
    private static readonly SpellModel Small = SpellModel.Load(SmallPath);

    [Fact]
    public void ProbabilitiesMatchThePythonModel()
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "spell_parity.json")));
        foreach (bool twoCores in new[] { false, true })
        {
            Small.TwoCores = twoCores;
            foreach (JsonElement c in doc.RootElement.EnumerateArray())
            {
                string text = c.GetProperty("text").GetString()!;
                float[][] got = Small.Probabilities(text, 0, text.Length);
                double worst = 0;
                int i = 0;
                foreach (JsonElement row in c.GetProperty("probs").EnumerateArray())
                {
                    int k = 0;
                    foreach (JsonElement p in row.EnumerateArray()) worst = Math.Max(worst, Math.Abs(got[i][k++] - p.GetDouble()));
                    i++;
                }
                output.WriteLine($"{text}: largest difference {worst:E1} (two cores: {twoCores})");
                Assert.Equal(text.Length, i);
                Assert.True(worst < 1e-4, $"{text}: {worst}");
            }
        }
    }

    [Theory]
    [InlineData(false, 1e-4)]
    [InlineData(true, 2e-2)]     // 8-bit, as the app loads it: close, not exact
    public void EditHeadsMatchThePythonModel(bool int8, double allowed)
    {
        SpellModel model = SpellModel.Load(Path.Combine(AppContext.BaseDirectory, "data", "spell_edit_parity.gafm"), int8);
        Assert.True(model.Edits);
        Assert.False(Small.Edits);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "spell_edit_parity.json")));
        foreach (JsonElement c in doc.RootElement.EnumerateArray())
        {
            string text = c.GetProperty("text").GetString()!;
            float[][] got = model.Probabilities(text, 0, text.Length);
            double worst = 0;
            int i = 0;
            foreach (JsonElement row in c.GetProperty("probs").EnumerateArray())
            {
                int k = 0;
                foreach (JsonElement p in row.EnumerateArray()) worst = Math.Max(worst, Math.Abs(got[i][k++] - p.GetDouble()));
                Assert.Equal(got[i].Length, k);
                i++;
            }
            output.WriteLine($"{text}: largest difference {worst:E1} (8-bit: {int8})");
            Assert.True(worst < allowed, $"{text}: {worst}");
        }
    }

    [Fact]
    public void EditHeadsNeverPutANonLetterIntoAWord()
    {
        // Random weights: whatever they say, the word stays a word.
        SpellModel model = SpellModel.Load(Path.Combine(AppContext.BaseDirectory, "data", "spell_edit_parity.gafm"));
        foreach (string text in new[] { "Θα σε παρω τηλεφωνο", "ηταν εκει χθες" })
            foreach (Match w in Regex.Matches(text, @"\p{L}+"))
            {
                var (fix, guess) = model.Judge(text, w.Index, w.Index + w.Length, 0.0, 0.0);
                Assert.True(SpellRules.Touchable(fix), fix);
                Assert.True(SpellRules.Touchable(guess), guess);
            }
    }

    [Fact]
    public void TellsSpellModelsFromKeyboardModels()
    {
        Assert.True(SpellModel.IsSpellModel(SmallPath));
        Assert.False(SpellModel.IsSpellModel(Path.Combine(AppContext.BaseDirectory, "data", "parity.gafm")));
    }

    [Fact]
    public void RulesBlockWrongFixes()
    {
        Assert.False(SpellRules.Allowed("Ο ποιος ήρθε", 2, 7, "ποιός"));          // one syllable: no accent
        Assert.False(SpellRules.Allowed("σελ. 4 (επιμ. Νίκου)", 8, 12, "επίμ"));   // abbreviation
        Assert.False(SpellRules.Allowed("ο Λεύκος", 2, 8, "Λεύκός"));             // two accents
        Assert.True(SpellRules.Allowed("Θα σε παρω", 6, 10, "πάρω"));
        Assert.False(SpellRules.Allowed("Δεν το ακύρωσες; 'κουσε καλέ", 18, 23, "'κουσέ"[1..]));  // lost first letter: no accent
        Assert.True(SpellRules.Allowed("σ'αγαπω πολυ", 2, 7, "αγαπώ"));            // apostrophe inside: still fixed
        Assert.True(SpellRules.NameLike("ήρθε ο Στώντον", 7));
        Assert.False(SpellRules.NameLike("Τέλος. Ηταν εκεί", 7));
        Assert.True(SpellRules.AddsAccentOnly("Ηταν", "Ήταν"));
        Assert.False(SpellRules.AddsAccentOnly("Στώντον", "Στόντον"));
        Assert.Equal(2, SpellRules.Syllables("ειναι"));
        Assert.Equal(1, SpellRules.Syllables("ποιος") - 1);   // ποι-ος by letters: two groups (the rule list covers it)
    }

    // What Epsilon 2 Spellcheck may offer when the app decides which keyboard a word was typed on: the same sounds
    // written another way. Anything else would let it turn English typed on the Greek keyboard into a shorter Greek word.
    [Theory]
    [InlineData("βοιθια", "βοήθεια", true)]
    [InlineData("Ωρεο", "Ωραίο", true)]
    [InlineData("αλος", "άλλος", true)]
    [InlineData("βοιθεια", "βοήθεια", true)]
    [InlineData("Μοριυαμα", "Μοριάμα", false)]
    [InlineData("Παςνελλ", "Πανελλ", false)]
    [InlineData("δεψκσ", "δεσ", false)]
    [InlineData("αυτο", "αυτι", false)]
    [InlineData("του", "τη", false)]
    public void KnowsTheSameSounds(string typed, string fix, bool same) => Assert.Equal(same, SpellRules.SameSound(typed, fix));

    [Fact]
    public void JudgingAWordIsFast()
    {
        string text = "Θα σε παρω τηλεφωνο αυριο το πρωι, αν ειναι";
        Small.Judge(text, 11, 19, 0.9, 0.98);
        Stopwatch sw = Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) Small.Judge(text, 11, 19, 0.9, 0.98);
        double ms = sw.Elapsed.TotalMilliseconds / 20;
        output.WriteLine($"one word, {text.Length} letters read: {ms:F2} ms (hidden {Small.Hidden})");
        Assert.True(ms < 50);
    }
}
