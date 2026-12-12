// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.Tools.Backtest;

namespace GoldEngine.Tests;

public sealed class Ema200KillzoneExperimentalStrategyTests
{
    private static readonly DateTimeOffset Day = new(2026, 1, 5, 0, 0, 0, TimeSpan.Zero);
    private static readonly InstrumentSpecification Spec = TestData.Spec();

    private static Candle Candle(DateTimeOffset time, decimal close) =>
        new(time, close, close + 0.5m, close - 0.5m, close, 1m);

    private static HistoricalQuote Quote(Candle candle) =>
        new(Spec.Symbol, candle.Close, candle.Close + 0.02m, candle.Time);

    // Small EMA period so the test does not need 200 H4 closes; the H4
    // bucketing, windows and ATR multiples stay at the audited defaults.
    private static Ema200KillzoneExperimentalStrategy Strategy() =>
        new(new Ema200KillzoneExperimentalOptions(EmaPeriod: 2));

    /// <summary>Feeds M5 candles from 00:00 up to (not including) the given hour.</summary>
    private static void FeedUntil(
        Ema200KillzoneExperimentalStrategy strategy, int hour, Func<int, decimal> close)
    {
        for (var i = 0; i < hour * 12; i++)
        {
            var candle = Candle(Day.AddMinutes(i * 5), close(i));
            strategy.Decide(candle, Spec, null, Quote(candle));
        }
    }

    [Fact]
    public void WarmupFailsClosed()
    {
        var strategy = new Ema200KillzoneExperimentalStrategy();
        var candle = Candle(Day.AddHours(8), 100m);
        var decision = strategy.Decide(candle, Spec, null, Quote(candle));
        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("EMA200_WARMUP", decision.ReasonCode);
    }

    [Fact]
    public void AboveEmaInWindowBuysWithTwoAndThreeAtr()
    {
        var strategy = Strategy();
        FeedUntil(strategy, 8, i => 100m + i * 0.1m);
        var entry = Candle(Day.AddHours(8), 109.6m);
        var decision = strategy.Decide(entry, Spec, null, Quote(entry));

        Assert.Equal(DecisionStatus.Approved, decision.Status);
        Assert.NotNull(decision.Intent);
        Assert.Equal(TradeSide.Buy, decision.Intent!.Side);
        // Constant 1.0 true range, so ATR is 1: stop 2 below, target 3 above.
        Assert.Equal(decision.Intent.EntryPrice - 2m, decision.Intent.StopPrice);
        Assert.Equal(decision.Intent.EntryPrice + 3m, decision.Intent.TargetPrice);
        Assert.Equal(0.01m, decision.Intent.Volume);
    }

    [Fact]
    public void BelowEmaInWindowSells()
    {
        var strategy = Strategy();
        FeedUntil(strategy, 8, i => 120m - i * 0.1m);
        var entry = Candle(Day.AddHours(8), 110.4m);
        var decision = strategy.Decide(entry, Spec, null, Quote(entry));

        Assert.Equal(DecisionStatus.Approved, decision.Status);
        Assert.NotNull(decision.Intent);
        Assert.Equal(TradeSide.Sell, decision.Intent!.Side);
        Assert.Equal(decision.Intent.EntryPrice + 2m, decision.Intent.StopPrice);
        Assert.Equal(decision.Intent.EntryPrice - 3m, decision.Intent.TargetPrice);
    }

    [Fact]
    public void OutsideWindowDoesNotEnter()
    {
        var strategy = Strategy();
        FeedUntil(strategy, 8, i => 100m + i * 0.1m);
        var candle = Candle(Day.AddHours(10), 112m);
        var decision = strategy.Decide(candle, Spec, null, Quote(candle));

        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("EMA200_OUTSIDE_WINDOW", decision.ReasonCode);
    }

    [Fact]
    public void InvalidOptionsAreRejected()
    {
        var options = new Ema200KillzoneExperimentalOptions(FirstWindowStartHour: 24);
        Assert.False(options.IsValid);
        var strategy = new Ema200KillzoneExperimentalStrategy(options);
        var candle = Candle(Day.AddHours(8), 100m);
        Assert.Throws<ArgumentException>(() => strategy.Decide(candle, Spec, null, Quote(candle)));
    }
}
