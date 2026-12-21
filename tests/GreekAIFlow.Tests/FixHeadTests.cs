using System.Text.Json;
using GreekAIFlow;
using Xunit;
using Xunit.Abstractions;

namespace GreekAIFlow.Tests;

public class FixHeadTests(ITestOutputHelper output)
{
    // A small CC1 with random weights and the real alphabet (python3 -m gaf.cc1app tiny ...), 16-bit file.
    private static readonly string TinyPath = Path.Combine(AppContext.BaseDirectory, "data", "cc1_parity.gafm");

    [Fact]
    public void ProbabilitiesMatchThePythonModel()
    {
        FixHead head = FixHead.Load(TinyPath);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "cc1_parity.json")));
        foreach (bool fresh in new[] { true, false })   // a fresh trunk, then states reused from the text before
        {
            foreach (JsonElement c in doc.RootElement.EnumerateArray())
            {
                string text = c.GetProperty("text").GetString()!;
                int start = c.GetProperty("start").GetInt32(), end = c.GetProperty("end").GetInt32();
                if (fresh) head.Reset();
                var (act, ins) = head.LabelProbabilities(text, start, end);
                double worst = Math.Max(Worst(act, c.GetProperty("act")), Worst(ins, c.GetProperty("ins")));
                output.WriteLine($"{text[start..end]}: largest difference {worst:E1}");
                Assert.Equal(end - start + 1, act.Length);
                Assert.True(worst < 1e-4, $"{text}: {worst}");
            }
        }
    }

    [Fact]
    public void EightBitTrunkStaysClose()
    {
        // The app loads CC1 with an 8-bit trunk: the probabilities move a little, never a lot.
        FixHead head = FixHead.Load(TinyPath, int8: true);
        Assert.True(head.Trunk.Int8);
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "cc1_parity.json")));
        double worst = 0;
        foreach (JsonElement c in doc.RootElement.EnumerateArray())
        {
            string text = c.GetProperty("text").GetString()!;
            int start = c.GetProperty("start").GetInt32(), end = c.GetProperty("end").GetInt32();
            head.Reset();
            var (act, ins) = head.LabelProbabilities(text, start, end);
            worst = Math.Max(worst, Math.Max(Worst(act, c.GetProperty("act")), Worst(ins, c.GetProperty("ins"))));
        }
        output.WriteLine($"8-bit: largest difference {worst:E1}");
        Assert.True(worst < 0.02, $"{worst}");
    }

    [Fact]
    public void ReusedStatesGiveTheSameAnswer()
    {
        FixHead head = FixHead.Load(TinyPath);
        const string text = "Θα σε παρω τηλέφωνο αύριο το πρωί, αν δεν ξεχασω να σου στειλω";
        var cases = new[] { (6, 10), (11, 19), (35, 38), (39, 45), (56, 62) };
        var fresh = new List<float[][]>();
        foreach (var (s, e) in cases) { head.Reset(); fresh.Add(head.LabelProbabilities(text[..(e + 1 < text.Length ? e + 1 : e)], s, e).Act); }
        head.Reset();
        for (int i = 0; i < cases.Length; i++)
        {
            var (s, e) = cases[i];
            float[][] again = head.LabelProbabilities(text[..(e + 1 < text.Length ? e + 1 : e)], s, e).Act;
            double worst = 0;
            for (int r = 0; r < again.Length; r++)
                for (int k = 0; k < again[r].Length; k++) worst = Math.Max(worst, Math.Abs(again[r][k] - fresh[i][r][k]));
            Assert.True(worst < 1e-5, $"{text[s..e]}: {worst}");
        }
    }

    [Fact]
    public void TheFileIsAlsoAKeyboardModel()
    {
        Assert.True(FixHead.IsCc1(TinyPath));
        Assert.False(FixHead.IsCc1(Path.Combine(AppContext.BaseDirectory, "data", "parity.gafm")));
        Assert.False(SpellModel.IsSpellModel(TinyPath));
        CharModel trunk = CharModel.Load(TinyPath);
        Assert.Equal(48, trunk.Hidden);
        Assert.True(double.IsFinite(trunk.LogProb(trunk.Start(), "Καλημέρα")));
        Assert.Throws<InvalidDataException>(() => FixHead.Load(Path.Combine(AppContext.BaseDirectory, "data", "parity.gafm")));
    }

    private static double Worst(float[][] got, JsonElement want)
    {
        double worst = 0;
        int i = 0;
        foreach (JsonElement row in want.EnumerateArray())
        {
            int k = 0;
            foreach (JsonElement p in row.EnumerateArray()) worst = Math.Max(worst, Math.Abs(got[i][k++] - p.GetDouble()));
            i++;
        }
        return worst;
    }
}
