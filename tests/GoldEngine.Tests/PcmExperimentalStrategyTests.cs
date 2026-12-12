// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.Tools.Backtest;

namespace GoldEngine.Tests;

/// <summary>
/// The experimental PCM translation: previous four closed candles form the
/// cycle, a close outside it triggers, target projects 90% of the range by
/// default and the stop defaults to the cycle middle. Backtest only; these
/// tests pin the explicit experimental rules, not canonical Fimathe.
/// </summary>
public sealed class PcmExperimentalStrategyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly InstrumentSpecification Spec = TestData.Spec();

    private static Candle Candle(int minute, decimal open, decimal high, decimal low, decimal close) =>
        new(T0.AddMinutes(minute), open, high, low, close, 1m);

    private static HistoricalQuote Quote(Candle candle, decimal bid, decimal ask) =>
        new(Spec.Symbol, bid, ask, candle.Time);

    /// <summary>Four candles spanning 99 to 101, all closing inside the range.</summary>
    private static void FeedCycle(PcmExperimentalStrategy strategy)
    {
        var candles = new[]
        {
            Candle(0, 100m, 100.6m, 99.4m, 100.2m),
            Candle(5, 100.2m, 101m, 99.8m, 100.8m),
            Candle(10, 100.8m, 100.9m, 99m, 99.6m),
            Candle(15, 99.6m, 100.4m, 99.5m, 100.1m)
        };
        foreach (var candle in candles)
        {
            var decision = strategy.Decide(candle, Spec, null, Quote(candle, candle.Close, candle.Close + 0.02m));
            Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        }
    }

    [Fact]
    public void CloseAboveCycleBuysWithMidStopAndNinetyPercentProjection()
    {
        var strategy = new PcmExperimentalStrategy();
        FeedCycle(strategy);

        var breakout = Candle(20, 100.1m, 101.6m, 100.1m, 101.5m);
        var decision = strategy.Decide(breakout, Spec, null, Quote(breakout, 101.5m, 101.52m));

        Assert.Equal(DecisionStatus.Approved, decision.Status);
        Assert.Equal("PCM_BREAKOUT_ENTRY", decision.ReasonCode);
        var intent = Assert.IsType<TradeIntent>(decision.Intent);
        Assert.Equal(TradeSide.Buy, intent.Side);
        Assert.Equal(101.52m, intent.EntryPrice);          // fills at Ask
        Assert.Equal(100m, intent.StopPrice);              // cycle middle (99 + 101) / 2
        Assert.Equal<decimal?>(102.8m, intent.TargetPrice);          // 101 + 90% of the 2.00 range
        Assert.Equal(Spec.MinimumVolume, intent.Volume);
        Assert.Equal(PcmExperimentalStrategy.RuleName, intent.StrategyRule);
    }

    [Fact]
    public void StopAndTargetAlignToBrokerTickSize()
    {
        var strategy = new PcmExperimentalStrategy();
        // Cycle 99.00-101.01: mid 100.005 and 90% target 102.819 are off the
        // 0.01 tick grid and must align down for a buy.
        var candles = new[]
        {
            Candle(0, 100m, 100.6m, 99.4m, 100.2m),
            Candle(5, 100.2m, 101.01m, 99.8m, 100.8m),
            Candle(10, 100.8m, 100.9m, 99m, 99.6m),
            Candle(15, 99.6m, 100.4m, 99.5m, 100.1m)
        };
        foreach (var candle in candles)
            strategy.Decide(candle, Spec, null, Quote(candle, candle.Close, candle.Close + 0.02m));

        var breakout = Candle(20, 100.1m, 101.6m, 100.1m, 101.5m);
        var decision = strategy.Decide(breakout, Spec, null, Quote(breakout, 101.5m, 101.52m));

        var intent = Assert.IsType<TradeIntent>(decision.Intent);
        Assert.Equal(100m, intent.StopPrice);
        Assert.Equal<decimal?>(102.81m, intent.TargetPrice);
    }

    [Fact]
    public void NeutralZoneBlocksBreakoutAgainstPriorDirection()
    {
        var strategy = new PcmExperimentalStrategy(new PcmExperimentalOptions(NeutralZone: true));
        // Prior close below the cycle low sets bearish direction.
        var prior = Candle(-5, 99m, 99.2m, 98.5m, 98.8m);
        strategy.Decide(prior, Spec, null, Quote(prior, prior.Close, prior.Close + 0.02m));
        FeedCycle(strategy);

        var breakout = Candle(20, 100.1m, 101.6m, 100.1m, 101.5m);
        var decision = strategy.Decide(breakout, Spec, null, Quote(breakout, 101.5m, 101.52m));

        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
    }

    [Fact]
    public void NeutralZoneAllowsBreakoutWithPriorDirection()
    {
        var strategy = new PcmExperimentalStrategy(new PcmExperimentalOptions(NeutralZone: true));
        var prior = Candle(-5, 101m, 101.6m, 100.8m, 101.4m);
        strategy.Decide(prior, Spec, null, Quote(prior, prior.Close, prior.Close + 0.02m));
        FeedCycle(strategy);

        var breakout = Candle(20, 100.1m, 101.6m, 100.1m, 101.5m);
        var decision = strategy.Decide(breakout, Spec, null, Quote(breakout, 101.5m, 101.52m));

        Assert.Equal(DecisionStatus.Approved, decision.Status);
    }

    [Fact]
    public void AtrMultipleBlocksCycleSmallRelativeToVolatility()
    {
        var strategy = new PcmExperimentalStrategy(
            new PcmExperimentalOptions(MinimumRangeAtrMultiple: 3m));
        // Fifteen wide candles: ATR about 4, cycle range 2 is below 3x ATR.
        for (var i = 0; i < 15; i++)
        {
            var candle = Candle(i * 5, 100m, 102m, 98m, 100m);
            strategy.Decide(candle, Spec, null, Quote(candle, candle.Close, candle.Close + 0.02m));
        }
        FeedCycleAt(strategy, 75);

        var breakout = Candle(95, 100.1m, 101.6m, 100.1m, 101.5m);
        var decision = strategy.Decide(breakout, Spec, null, Quote(breakout, 101.5m, 101.52m));

        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("PCM_RANGE_BELOW_ATR_MULTIPLE", decision.ReasonCode);
    }

    private static void FeedCycleAt(PcmExperimentalStrategy strategy, int startMinute)
    {
        var candles = new[]
        {
            Candle(startMinute, 100m, 100.6m, 99.4m, 100.2m),
            Candle(startMinute + 5, 100.2m, 101m, 99.8m, 100.8m),
            Candle(startMinute + 10, 100.8m, 100.9m, 99m, 99.6m),
            Candle(startMinute + 15, 99.6m, 100.4m, 99.5m, 100.1m)
        };
        foreach (var candle in candles)
            strategy.Decide(candle, Spec, null, Quote(candle, candle.Close, candle.Close + 0.02m));
    }

    [Fact]
    public void TrendFilterFailsClosedDuringWarmup()
    {
        var strategy = new PcmExperimentalStrategy(
            new PcmExperimentalOptions(TrendEmaFast: 50, TrendEmaSlow: 200));
        FeedCycle(strategy);

        var breakout = Candle(20, 100.1m, 101.6m, 100.1m, 101.5m);
        var decision = strategy.Decide(breakout, Spec, null, Quote(breakout, 101.5m, 101.52m));

        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("PCM_TREND_WARMUP", decision.ReasonCode);
    }

    [Fact]
    public void CloseBelowCycleSellsWithOppositeStopWhenConfigured()
    {
        var strategy = new PcmExperimentalStrategy(
            new PcmExperimentalOptions(StopMode: PcmStopMode.Opposite, TargetPercentOfRange: 50m));
        FeedCycle(strategy);

        var breakout = Candle(20, 100.1m, 100.2m, 98.4m, 98.5m);
        var decision = strategy.Decide(breakout, Spec, null, Quote(breakout, 98.5m, 98.52m));

        var intent = Assert.IsType<TradeIntent>(decision.Intent);
        Assert.Equal(TradeSide.Sell, intent.Side);
        Assert.Equal(98.5m, intent.EntryPrice);            // fills at Bid
        Assert.Equal(101m, intent.StopPrice);              // opposite side of the cycle
        Assert.Equal<decimal?>(98m, intent.TargetPrice);             // 99 - 50% of the 2.00 range
    }

    [Fact]
    public void CloseInsideCycleDoesNotTrade()
    {
        var strategy = new PcmExperimentalStrategy();
        FeedCycle(strategy);

        var inside = Candle(20, 100.1m, 100.9m, 99.6m, 100.7m);
        var decision = strategy.Decide(inside, Spec, null, Quote(inside, 100.7m, 100.72m));

        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("PCM_INSIDE_CYCLE", decision.ReasonCode);
        Assert.Null(decision.Intent);
    }

    [Fact]
    public void RangeAndSpreadFiltersFailClosed()
    {
        var tooSmall = new PcmExperimentalStrategy(new PcmExperimentalOptions(MinimumRange: 3m));
        FeedCycle(tooSmall);
        var breakout = Candle(20, 100.1m, 101.6m, 100.1m, 101.5m);
        Assert.Equal("PCM_RANGE_TOO_SMALL",
            tooSmall.Decide(breakout, Spec, null, Quote(breakout, 101.5m, 101.52m)).ReasonCode);

        var tooLarge = new PcmExperimentalStrategy(new PcmExperimentalOptions(MaximumRange: 1m));
        FeedCycle(tooLarge);
        Assert.Equal("PCM_RANGE_TOO_LARGE",
            tooLarge.Decide(breakout, Spec, null, Quote(breakout, 101.5m, 101.52m)).ReasonCode);

        var wideSpread = new PcmExperimentalStrategy(new PcmExperimentalOptions(MaximumSpread: 0.05m));
        FeedCycle(wideSpread);
        Assert.Equal("PCM_SPREAD_TOO_WIDE",
            wideSpread.Decide(breakout, Spec, null, Quote(breakout, 101.5m, 101.7m)).ReasonCode);
    }

    [Fact]
    public void GapBeyondTargetDoesNotChase()
    {
        var strategy = new PcmExperimentalStrategy();
        FeedCycle(strategy);

        // Close gaps to 103, already past the 102.8 projected target.
        var gap = Candle(20, 102.9m, 103.1m, 102.8m, 103m);
        var decision = strategy.Decide(gap, Spec, null, Quote(gap, 103m, 103.02m));

        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("PCM_TARGET_ALREADY_PASSED", decision.ReasonCode);
    }

    [Fact]
    public void AfterEntryAFreshCycleMustFormBeforeTheNextSignal()
    {
        var strategy = new PcmExperimentalStrategy();
        FeedCycle(strategy);
        var breakout = Candle(20, 100.1m, 101.6m, 100.1m, 101.5m);
        Assert.Equal(DecisionStatus.Approved,
            strategy.Decide(breakout, Spec, null, Quote(breakout, 101.5m, 101.52m)).Status);

        // The very next candle closing even higher must not re-enter the same cycle.
        var next = Candle(25, 101.5m, 102.2m, 101.4m, 102.1m);
        var decision = strategy.Decide(next, Spec, null, Quote(next, 102.1m, 102.12m));
        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("PCM_BUILDING_CYCLE", decision.ReasonCode);
    }
}
