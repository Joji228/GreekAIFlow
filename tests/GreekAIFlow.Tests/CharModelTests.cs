using System.Diagnostics;
using System.Text.Json;
using GreekAIFlow;
using Xunit;
using Xunit.Abstractions;

namespace GreekAIFlow.Tests;

public class CharModelTests(ITestOutputHelper output)
{
    private static readonly CharModel Model = CharModel.Load(Path.Combine(AppContext.BaseDirectory, "data", "parity.gafm"));

    [Fact]
    public void ScoresMatchThePythonModel()
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", "parity.json")));
        foreach (JsonElement c in doc.RootElement.EnumerateArray())
        {
            string context = c.GetProperty("context").GetString()!, text = c.GetProperty("text").GetString()!;
            double want = c.GetProperty("logp").GetDouble();
            CharModel.State s = Model.Start();
            Model.Read(s, context);
            double got = Model.LogProb(s, text);
            output.WriteLine($"{context}|{text}: python {want:F4}, C# {got:F4}");
            Assert.True(Math.Abs(got - want) < 2e-3 * Math.Max(1, Math.Abs(want)), $"{context}|{text}: {got} vs {want}");
        }
    }

    [Fact]
    public void ScoringAWordIsFast()
    {
        CharModel.State s = Model.Start();
        Model.Read(s, "Θα σε πάρω τηλέφωνο αύριο, ");
        Model.LogProb(s, "kalhm;era ");
        Stopwatch sw = Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) { Model.LogProb(s, "kalhm;era "); Model.LogProb(s, "καλημέρα "); }
        double ms = sw.Elapsed.TotalMilliseconds / 20;
        output.WriteLine($"both readings of a word: {ms:F2} ms (hidden {Model.Hidden}, {Model.Layers} layers)");
        Assert.True(ms < 50);
    }
}
