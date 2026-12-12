using GoldEngine.Core;
using GoldEngine.Fimathe;
using GoldEngine.Strategy;

namespace GoldEngine.Tests;

public sealed class FimatheAnalyzerTests
{
    private static readonly ReferenceChannel ValidChannel = new(2000m, 2010m);

    // Defaults: every input present, price outside the ZN.
    private static FimatheContext Context(
        ReferenceChannel? channel = null,
        bool trend = true,
        bool insideZn = false,
        bool level = true,
        bool closedBreakout = true,
        bool pullback = true,
        bool entry = true) =>
        new(channel ?? ValidChannel, trend, insideZn, level, closedBreakout, pullback, entry);

    private static string Reason(FimatheContext context) => new FimatheAnalyzer().Evaluate(context).ReasonCode;

    [Fact]
    public void NullChannelIsRejected()
    {
        Assert.Equal("FIMATHE_CHANNEL_UNDEFINED",
            Reason(new FimatheContext(null, true, false, true, true, true, true)));
    }

    [Theory]
    [InlineData(2010, 2000)] // high below low
    [InlineData(2000, 2000)] // zero width
    [InlineData(0, 10)]      // non-positive low
    [InlineData(-5, 10)]
    public void InvalidChannelIsRejected(decimal low, decimal high)
    {
        Assert.Equal("FIMATHE_CHANNEL_UNDEFINED", Reason(Context(new ReferenceChannel(low, high))));
    }

    [Fact]
    public void UnconfirmedTrendIsRejected() =>
        Assert.Equal("FIMATHE_TREND_UNCONFIRMED", Reason(Context(trend: false)));

    [Fact]
    public void PriceInsideNeutralZoneIsRejected() =>
        Assert.Equal("FIMATHE_NEUTRAL_ZONE", Reason(Context(insideZn: true)));

    [Fact]
    public void MissingLevelConditionIsRejected() =>
        Assert.Equal("FIMATHE_LEVEL_CONDITION_MISSING", Reason(Context(level: false)));

    [Fact]
    public void BreakoutWithoutClosedCandleIsRejected() =>
        Assert.Equal("FIMATHE_BREAKOUT_NOT_CONFIRMED", Reason(Context(closedBreakout: false)));

    [Fact]
    public void MissingPullbackIsRejected() =>
        Assert.Equal("FIMATHE_PULLBACK_MISSING", Reason(Context(pullback: false)));

    [Fact]
    public void UnvalidatedEntryRuleIsRejected() =>
        Assert.Equal("FIMATHE_RULES_UNVALIDATED", Reason(Context(entry: false)));

    [Fact]
    public void PriceInsideNeutralZoneWithEverythingElseTrueIsNoTrade()
    {
        // ZN-1/ZN-2: being in the ZN never opens a trade.
        var decision = new FimatheAnalyzer().Evaluate(Context(insideZn: true));
        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
    }

    [Fact]
    public void IsolatedClosedCandleBreakoutIsNoTrade()
    {
        // E-2: a breakout alone never authorises an entry.
        var decision = new FimatheAnalyzer().Evaluate(
            Context(trend: false, level: false, pullback: false, entry: false));
        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
    }

    [Fact]
    public void AllInputsTrueStillReturnsNoTrade()
    {
        var decision = new FimatheAnalyzer().Evaluate(Context());

        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("FIMATHE_SIGNAL_ENGINE_PENDING", decision.ReasonCode);
        Assert.Null(decision.Intent);
    }

    public static TheoryData<int> AllInputCombinations()
    {
        var data = new TheoryData<int>();
        for (var i = 0; i < 128; i++) data.Add(i);
        return data;
    }

    [Theory]
    [MemberData(nameof(AllInputCombinations))]
    public void NoInputCombinationProducesATradableDecision(int bits)
    {
        bool B(int n) => (bits & (1 << n)) != 0;
        foreach (var channel in new[] { ValidChannel, null })
        {
            var decision = new FimatheAnalyzer().Evaluate(
                new FimatheContext(channel, B(0), B(1), B(2), B(3), B(4), B(5)));
            Assert.Equal(DecisionStatus.NoTrade, decision.Status);
            Assert.Null(decision.Intent);
        }
    }

    [Fact]
    public void AnalyzerRejectsNullContext()
    {
        Assert.Throws<ArgumentNullException>(() => new FimatheAnalyzer().Evaluate(null!));
    }

    [Fact]
    public void StrategyServiceRejectsNullContext()
    {
        var service = TestData.CreateStrategyService();
        Assert.Throws<ArgumentNullException>(() => service.Evaluate(null!));
    }

    [Fact]
    public void StrategyServiceFailsClosed()
    {
        var service = TestData.CreateStrategyService();
        Assert.Equal(DecisionStatus.NoTrade, service.Evaluate(Context()).Status);
    }
}
