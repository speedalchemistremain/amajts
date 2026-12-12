// 📡 free trading signals — daily picks: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.Tools.Backtest;

namespace GoldEngine.Tests;

public sealed class IquankHaExperimentalStrategyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 5, 13, 0, 0, TimeSpan.Zero);
    private static readonly InstrumentSpecification Spec = TestData.Spec();

    private static Candle Candle(int index, decimal open, decimal close) =>
        new(T0.AddMinutes(index * 15), open, Math.Max(open, close) + 0.5m,
            Math.Min(open, close) - 0.5m, close, 1m);

    private static HistoricalQuote Quote(Candle candle) =>
        new(Spec.Symbol, candle.Close, candle.Close + 0.02m, candle.Time);

    private static IquankHaExperimentalOptions SmallOptions() => new(
        HtfMultiple: 2, RsiPeriod: 2, AtrPeriod: 2, AdxPeriod: 2, AdxMinimum: 0m, RsiMaximum: 100m);

    [Fact]
    public void WarmupFailsClosedWithoutFlip()
    {
        var strategy = new IquankHaExperimentalStrategy(SmallOptions());
        var candle = Candle(0, 100m, 101m);
        var decision = strategy.Decide(candle, Spec, null, Quote(candle));
        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("IQU_NO_HTF_FLIP", decision.ReasonCode);
    }

    [Fact]
    public void BullishHeikinAshiFlipBuysWithAtrStopAndTarget()
    {
        var strategy = new IquankHaExperimentalStrategy(SmallOptions());
        // Two falling HTF buckets, then a strong rising bucket flips HA bullish.
        var closes = new[] { 100m, 98m, 96m, 94m, 99m, 104m };
        var open = 102m;
        HistoricalBacktestEvent? decision = null;
        for (var i = 0; i < closes.Length; i++)
        {
            var candle = Candle(i, open, closes[i]);
            decision = strategy.Decide(candle, Spec, null, Quote(candle));
            open = closes[i];
        }

        Assert.NotNull(decision);
        Assert.Equal(DecisionStatus.Approved, decision!.Status);
        Assert.NotNull(decision.Intent);
        Assert.Equal(TradeSide.Buy, decision.Intent!.Side);
        Assert.Equal(Spec.MinimumVolume, decision.Intent.Volume);
        Assert.True(decision.Intent.StopPrice < decision.Intent.EntryPrice);
        Assert.True(decision.Intent.TargetPrice > decision.Intent.EntryPrice);
        // Target distance is 2.5x the stop distance (1x ATR stop), tick alignment aside.
        var stopDistance = decision.Intent.EntryPrice - decision.Intent.StopPrice;
        var targetDistance = decision.Intent.TargetPrice!.Value - decision.Intent.EntryPrice;
        Assert.True(Math.Abs(targetDistance - 2.5m * stopDistance) <= 0.05m);
    }

    [Fact]
    public void AdxFilterBlocksSidewaysFlip()
    {
        var options = SmallOptions() with { AdxMinimum = 99m };
        var strategy = new IquankHaExperimentalStrategy(options);
        var closes = new[] { 100m, 98m, 96m, 94m, 99m, 104m };
        var open = 102m;
        HistoricalBacktestEvent? decision = null;
        for (var i = 0; i < closes.Length; i++)
        {
            var candle = Candle(i, open, closes[i]);
            decision = strategy.Decide(candle, Spec, null, Quote(candle));
            open = closes[i];
        }

        Assert.NotNull(decision);
        Assert.Equal(DecisionStatus.NoTrade, decision!.Status);
        Assert.Equal("IQU_ADX_TOO_LOW", decision.ReasonCode);
    }

    [Fact]
    public void IndicatorsBehaveOnMonotonicSeries()
    {
        var rising = Enumerable.Range(0, 30)
            .Select(i => Candle(i, 100m + i, 101m + i))
            .ToArray();
        var rsi = IquankHaExperimentalStrategy.RelativeStrengthIndex(rising, 14);
        var atr = IquankHaExperimentalStrategy.AverageTrueRange(rising, 20);
        var adx = IquankHaExperimentalStrategy.AverageDirectionalIndex(rising, 14);

        Assert.Equal(100m, rsi);
        Assert.NotNull(atr);
        Assert.True(atr!.Value > 0m);
        Assert.NotNull(adx);
        Assert.True(adx!.Value > 50m);
    }

    [Fact]
    public void InvalidOptionsAreRejected()
    {
        var strategy = new IquankHaExperimentalStrategy(
            new IquankHaExperimentalOptions(HtfMultiple: 1));
        var candle = Candle(0, 100m, 101m);
        Assert.Throws<ArgumentException>(() => strategy.Decide(candle, Spec, null, Quote(candle)));
    }
}
