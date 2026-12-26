using Xunit;

namespace GreekAIFlow.Tests;

public class FastMathTests
{
    [Fact]
    public void FastMathGivesTheSameSumsAsAPlainLoop() => Assert.Equal(0, FastMath.Mismatches());
}
