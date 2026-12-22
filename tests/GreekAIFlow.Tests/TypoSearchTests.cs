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

    [Fact]
    public void TheSearchesOfOneKeyShareItsTime()
    {
        var model = CharModel.Load(ModelPath);
        var search = new TypoSearch(model) { KeyBudgetMs = 1e-6 };
        CharModel.State context = model.Start();
        search.NewKey();
        search.Fix(context, "καλημερα", " ");
        search.Fix(context, "καλησπερα", " ");
        Assert.Equal(2, search.GaveUp);                       // no time left for either
        search.KeyBudgetMs = 0;
        search.NewKey();                                      // the next key starts over
        search.Fix(context, "καλημερα", " ");
        Assert.Equal(2, search.GaveUp);
    }

    [Theory]
    [InlineData("τηλέφωνό", " σας περιμένει", true)]       // the next word leans on it
    [InlineData("ερωτήματός", " σας", true)]
    [InlineData("τηλέφωνό", "", true)]                     // next word not typed yet: leave it
    [InlineData("τηλέφωνό", " χτυπάει", false)]            // nothing leans: the second accent is a slip
    [InlineData("τηλέφωνό", ", σας", false)]
    [InlineData("σύνεργάζεται", " με", false)]             // the second accent is not on the last syllable
    [InlineData("γλώσσας", " μας", false)]                 // one accent
    public void KnowsWhenASecondAccentMayBeRight(string word, string after, bool leans) =>
        Assert.Equal(leans, SpellRules.LeansOnNext(word, after));
}
