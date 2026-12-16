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

public class BatchTests(ITestOutputHelper output)
{
    private static readonly CharModel Model = CharModel.Load(Path.Combine(AppContext.BaseDirectory, "data", "parity.gafm"));

    [Fact]
    public void BatchStepMatchesSingleSteps()
    {
        string[] texts = { "καλημέρα", "hello th", "Θα σε π", "kalhm;er" };
        var single = texts.Select(t => { var s = Model.Start(); Model.Read(s, t); return s; }).ToList();
        var batch = texts.Select(_ => Model.Start()).ToList();
        int len = texts.Max(t => t.Length);
        // Feed all texts in step, padding shorter ones by repeating their own text from the start (any ids will do).
        var states = texts.Select((t, i) => (t, s: batch[i])).ToList();
        for (int pos = 0; pos < len; pos++)
        {
            var active = states.Where(x => pos < x.t.Length).ToList();
            Model.AdvanceBatch(active.Select(x => x.s).ToList(), active.Select(x => Model.Id(x.t[pos])).ToList());
        }
        for (int i = 0; i < texts.Length; i++)
            for (int l = 0; l < Model.Layers; l++)
                for (int k = 0; k < Model.Hidden; k++)
                    Assert.True(Math.Abs(single[i].H[l][k] - batch[i].H[l][k]) < 1e-5);
        var sw = Stopwatch.StartNew();
        var many = Enumerable.Range(0, 48).Select(_ => single[0].Clone()).ToList();
        var ids = Enumerable.Range(0, 48).Select(i => i % Model.VocabSize).ToList();
        for (int r = 0; r < 10; r++) Model.AdvanceBatch(many, ids);
        output.WriteLine($"48 states, one step: {sw.Elapsed.TotalMilliseconds / 10:F2} ms (hidden {Model.Hidden})");
    }

    [Fact]
    public void ManyTextsMatchOneAtATime()
    {
        var context = Model.Start();
        Model.Read(context, "Αυτή είναι μια καλή ");
        string[] texts = { "υπόθεση ", "υπόθαση ", "υποθεση ", "υποθέση ", "υ", "", "υπόθεση", "hello ", "υπόθεσ" };
        double[] many = Model.LogProbMany(context, texts)!;
        for (int i = 0; i < texts.Length; i++)
            Assert.True(Math.Abs(many[i] - Model.LogProb(context, texts[i])) < 1e-3, texts[i]);
        var after = Model.Start();
        Model.Read(after, "Αυτή είναι μια καλή ");
        for (int l = 0; l < Model.Layers; l++)
            Assert.Equal(after.H[l], context.H[l]);   // the context state is left as it was
    }
}
