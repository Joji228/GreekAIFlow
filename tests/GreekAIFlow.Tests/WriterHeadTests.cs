using System.Text.Json;
using GreekAIFlow;
using Xunit;
using Xunit.Abstractions;

namespace GreekAIFlow.Tests;

public class WriterHeadTests(ITestOutputHelper output)
{
    // A small CC2 with random weights and the real alphabet (python3 -m gaf.cc2app tiny ...), 16-bit file.
    private static readonly string TinyPath = Path.Combine(AppContext.BaseDirectory, "data", "cc2_parity.gafm");
    private static JsonDocument Cases() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "cc2_parity.json")));

    [Fact]
    public void ScoresMatchThePythonModel()
    {
        WriterHead head = WriterHead.Load(TinyPath);
        using JsonDocument doc = Cases();
        foreach (bool fresh in new[] { true, false })
        {
            foreach (JsonElement c in doc.RootElement.EnumerateArray())
            {
                string text = c.GetProperty("text").GetString()!;
                int start = c.GetProperty("start").GetInt32(), end = c.GetProperty("end").GetInt32();
                if (fresh) head.Reset();
                var (typed, words) = head.Scores(text, start, end);
                double want = c.GetProperty("typed").GetDouble();
                output.WriteLine($"{text[start..end]}: typed {typed:F4} / {want:F4}; best {words[0].Word} {words[0].LogP:F4}");
                Assert.True(Math.Abs(typed - want) < 1e-3, $"{text}: typed {typed} vs {want}");
                var beam = c.GetProperty("beam").EnumerateArray().ToList();
                Assert.Equal(beam.Count, words.Count);
                for (int i = 0; i < beam.Count; i++)
                {
                    Assert.Equal(beam[i][0].GetString(), words[i].Word);
                    Assert.True(Math.Abs(beam[i][1].GetDouble() - words[i].LogP) < 1e-3, $"{text} beam {i}");
                }
            }
        }
    }

    [Fact]
    public void TaggerMatchesThePythonModel()
    {
        WriterHead head = WriterHead.Load(TinyPath);
        Assert.True(head.HasTagger);
        using JsonDocument doc = Cases();
        foreach (JsonElement c in doc.RootElement.EnumerateArray())
        {
            string text = c.GetProperty("text").GetString()!;
            int start = c.GetProperty("start").GetInt32(), end = c.GetProperty("end").GetInt32();
            var (tag, joint) = head.TaggerWord(text, start, end);
            Assert.Equal(c.GetProperty("tag").GetString(), tag);
            double want = c.GetProperty("joint").GetDouble();
            Assert.True(Math.Abs(joint - want) <= 1e-3 * Math.Max(want, 1e-6) + 1e-9, $"{text}: joint {joint} vs {want}");
            foreach (JsonProperty p in c.GetProperty("agree").EnumerateObject())
            {
                head.Agree = double.Parse(p.Name, System.Globalization.CultureInfo.InvariantCulture);
                Assert.Equal(p.Value.GetString(), head.AgreeWord(text, start, end));
            }
        }
    }

    [Fact]
    public void EightBitStaysClose()
    {
        WriterHead head = WriterHead.Load(TinyPath, int8: true);
        Assert.True(head.Trunk.Int8);
        using JsonDocument doc = Cases();
        double worst = 0;
        foreach (JsonElement c in doc.RootElement.EnumerateArray())
        {
            string text = c.GetProperty("text").GetString()!;
            int start = c.GetProperty("start").GetInt32(), end = c.GetProperty("end").GetInt32();
            head.Reset();
            var (typed, _) = head.Scores(text, start, end);
            worst = Math.Max(worst, Math.Abs(typed - c.GetProperty("typed").GetDouble()) / Math.Max(1, end - start));
        }
        output.WriteLine($"8-bit: largest difference per letter {worst:E1}");
        Assert.True(worst < 0.05, $"{worst}");
    }

    [Fact]
    public void QuickKeepAgreesWithTheFullSearch()
    {
        // A word kept by the quick pass is the beam's best word too.
        WriterHead head = WriterHead.Load(TinyPath);
        using JsonDocument doc = Cases();
        foreach (JsonElement c in doc.RootElement.EnumerateArray())
        {
            string text = c.GetProperty("text").GetString()!;
            int start = c.GetProperty("start").GetInt32(), end = c.GetProperty("end").GetInt32();
            var (_, quick) = head.Scores(text, start, end, quick: true);
            var (_, full) = head.Scores(text, start, end);
            if (quick.Count == 1 && quick[0].Word == text[start..end]) Assert.Equal(full[0].Word, quick[0].Word);
        }
    }
}
