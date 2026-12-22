using GreekAIFlow;
using Xunit;

namespace GreekAIFlow.Tests;

public class TypoSearchTests
{
    private static readonly string ModelPath = Path.Combine(AppContext.BaseDirectory, "data", "parity.gafm");

    [Fact]
    public void LeavesWhatItCannotJudgeAndKeepsTheContext()
    {
        var model = CharModel.Load(ModelPath);
        var search = new TypoSearch(model) { UsePicker = false, Margin = double.PositiveInfinity };
        CharModel.State context = model.Start();
        model.Read(context, "Θα σε ");
        double before = model.LogProb(context, "δω ");
        Assert.Equal("a", search.Fix(context, "a", " "));                    // one letter, not Greek
        Assert.Equal("abc", search.Fix(context, "abc", " "));
        Assert.Equal("δω", search.Fix(context, "δω", " "));                  // nothing can beat it by an endless margin
        Assert.Equal(1, search.Searched);
        Assert.Equal(before, model.LogProb(context, "δω "));
    }

    [Fact]
    public void GivesUpAtTheTimeLimit()
    {
        var model = CharModel.Load(ModelPath);
        var search = new TypoSearch(model) { BudgetMs = 1e-6 };
        CharModel.State context = model.Start();
        Assert.Equal("καλημερα", search.Fix(context, "καλημερα", " "));
        Assert.Equal(1, search.GaveUp);
    }
}
