// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.PositionManager;
using GoldEngine.Tools.Backtest;

namespace GoldEngine.Tests;

/// <summary>
/// The H1M1 CA experimental reconstruction: rolling 4-hour wick channel,
/// minimum range, slicing, breakout, stop beyond the opposite line, capped
/// reversal/martingale and daily take-profit cap. Backtest only; these tests
/// pin the inferred rules and the safety ceilings, not the original robot.
/// </summary>
public sealed class H1m1CaExperimentalStrategyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly InstrumentSpecification Spec = TestData.Spec();

    private static Candle Candle(int hour, decimal open, decimal high, decimal low, decimal close) =>
        new(T0.AddHours(hour), open, high, low, close, 1m);

    private static HistoricalQuote Quote(Candle candle, decimal bid, decimal ask) =>
        new(Spec.Symbol, bid, ask, candle.Time);

    /// <summary>Four hourly candles spanning 99 to 106 (range 7.00 = 700 points).</summary>
    private static void FeedChannel(H1m1CaExperimentalStrategy strategy)
    {
        var candles = new[]
        {
            Candle(0, 100m, 103m, 99m, 102m),
            Candle(1, 102m, 106m, 101m, 104m),
            Candle(2, 104m, 105m, 100m, 101m),
            Candle(3, 101m, 104m, 100.5m, 103m)
        };
        foreach (var candle in candles)
        {
            var decision = strategy.Decide(candle, Spec, null, Quote(candle, candle.Close, candle.Close + 0.02m));
            Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        }
    }

    private static TradeIntent BreakoutBuy(H1m1CaExperimentalStrategy strategy)
    {
        FeedChannel(strategy);
        var breakout = Candle(4, 103m, 107m, 103m, 106.5m);
        var decision = strategy.Decide(breakout, Spec, null, Quote(breakout, 106.5m, 106.52m));
        Assert.Equal(DecisionStatus.Approved, decision.Status);
        Assert.Equal("H1M1_BREAKOUT_ENTRY", decision.ReasonCode);
        return Assert.IsType<TradeIntent>(decision.Intent);
    }

    private static PositionState Open(TradeIntent intent) =>
        new(intent.Symbol, intent.Side, intent.EntryPrice, intent.StopPrice,
            intent.Volume, intent.CreatedAt, IsOpen: true, intent.TargetPrice);

    [Fact]
    public void BreakoutBuysWithSlicedTargetAndStopBeyondOppositeLine()
    {
        var intent = BreakoutBuy(new H1m1CaExperimentalStrategy());

        Assert.Equal(TradeSide.Buy, intent.Side);
        Assert.Equal(106.52m, intent.EntryPrice);
        Assert.Equal(98m, intent.StopPrice);                 // CA low 99 - 100 points (1.00)
        Assert.Equal<decimal?>(108.33m, intent.TargetPrice); // CA high 106 + one slice (7/3)
        Assert.Equal(0.01m, intent.Volume);
        Assert.Equal(H1m1CaExperimentalStrategy.RuleName, intent.StrategyRule);
    }

    [Fact]
    public void ChannelBelowMinimumRangeDoesNotTrade()
    {
        var strategy = new H1m1CaExperimentalStrategy();
        // Range 100 to 105 = 500 points, below the 600-point minimum.
        var candles = new[]
        {
            Candle(0, 101m, 103m, 100m, 102m),
            Candle(1, 102m, 105m, 101m, 104m),
            Candle(2, 104m, 104.5m, 101m, 102m),
            Candle(3, 102m, 104m, 101m, 103m)
        };
        foreach (var candle in candles)
            strategy.Decide(candle, Spec, null, Quote(candle, candle.Close, candle.Close + 0.02m));

        var breakout = Candle(4, 103m, 106m, 103m, 105.5m);
        var decision = strategy.Decide(breakout, Spec, null, Quote(breakout, 105.5m, 105.52m));

        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
    }

    [Fact]
    public void StopReversesDirectionAndDoublesVolumeWithinCaps()
    {
        var strategy = new H1m1CaExperimentalStrategy();
        var intent = BreakoutBuy(strategy);

        var stopCandle = Candle(5, 106m, 106.5m, 97m, 98.5m);
        strategy.Decide(stopCandle, Spec, Open(intent), Quote(stopCandle, 98.5m, 98.52m));

        var next = Candle(6, 98.5m, 99m, 98m, 98.6m);
        var decision = strategy.Decide(next, Spec, null, Quote(next, 98.6m, 98.62m));

        Assert.Equal("H1M1_REVERSAL_ENTRY", decision.ReasonCode);
        var reversal = Assert.IsType<TradeIntent>(decision.Intent);
        Assert.Equal(TradeSide.Sell, reversal.Side);
        Assert.Equal(0.02m, reversal.Volume);
        Assert.Equal(107m, reversal.StopPrice);              // CA high 106 + 100 points
        Assert.Equal<decimal?>(96.66m, reversal.TargetPrice); // CA low 99 - one slice
    }

    [Fact]
    public void RecoveryCeilingHaltsInsteadOfUnlimitedMartingale()
    {
        var strategy = new H1m1CaExperimentalStrategy(
            new H1m1CaExperimentalOptions(MaximumRecoveryLevels: 0));
        var intent = BreakoutBuy(strategy);

        var stopCandle = Candle(5, 106m, 106.5m, 97m, 98.5m);
        strategy.Decide(stopCandle, Spec, Open(intent), Quote(stopCandle, 98.5m, 98.52m));

        var next = Candle(6, 98.5m, 99m, 98m, 98.6m);
        var decision = strategy.Decide(next, Spec, null, Quote(next, 98.6m, 98.62m));

        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("H1M1_HALTED_TODAY", decision.ReasonCode);
    }

    [Fact]
    public void DailyTakeProfitCapBlocksFurtherEntries()
    {
        var strategy = new H1m1CaExperimentalStrategy(
            new H1m1CaExperimentalOptions(MaximumTakeProfitsPerDay: 1));
        var intent = BreakoutBuy(strategy);

        var targetCandle = Candle(5, 107m, 109m, 106m, 108.5m);
        strategy.Decide(targetCandle, Spec, Open(intent), Quote(targetCandle, 108.5m, 108.52m));

        var next = Candle(6, 108.5m, 109m, 108m, 108.8m);
        var decision = strategy.Decide(next, Spec, null, Quote(next, 108.8m, 108.82m));

        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("H1M1_DAILY_TP_LIMIT", decision.ReasonCode);
    }

    [Fact]
    public void InvalidOptionsFailClosed()
    {
        var strategy = new H1m1CaExperimentalStrategy(
            new H1m1CaExperimentalOptions(MaximumVolume: 0m));
        var candle = Candle(0, 100m, 101m, 99m, 100m);

        Assert.Throws<ArgumentException>(() =>
            strategy.Decide(candle, Spec, null, Quote(candle, 100m, 100.02m)));
    }
}
