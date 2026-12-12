// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.Tools.Backtest;

namespace GoldEngine.Tests;

public sealed class DonchianExperimentalStrategyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly InstrumentSpecification Spec = TestData.Spec();

    private static Candle Candle(int minute, decimal close) =>
        new(T0.AddMinutes(minute), close, close + 0.5m, close - 0.5m, close, 1m);

    private static HistoricalQuote Quote(Candle candle) =>
        new(Spec.Symbol, candle.Close, candle.Close + 0.02m, candle.Time);

    [Fact]
    public void WarmupFailsClosed()
    {
        var strategy = new DonchianExperimentalStrategy();
        var candle = Candle(0, 100m);
        var decision = strategy.Decide(candle, Spec, null, Quote(candle));
        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("DON_WARMUP", decision.ReasonCode);
    }

    [Fact]
    public void UptrendBreakoutBuysWithAtrStopAndTarget()
    {
        var strategy = new DonchianExperimentalStrategy(
            new DonchianExperimentalOptions(ChannelCandles: 5, EmaFast: 2, EmaSlow: 3));
        // Sixteen gently rising candles satisfy channel, ATR and EMA warmup
        // without breaking the channel: a 1.0 step per candle already breaks
        // out during warmup, Enter clears the history, and the candle below
        // would land back in warmup instead of testing the breakout.
        for (var i = 0; i < 16; i++)
        {
            var candle = Candle(i * 5, 100m + 0.1m * i);
            var warmup = strategy.Decide(candle, Spec, null, Quote(candle));
            Assert.Equal(DecisionStatus.NoTrade, warmup.Status);
        }
        var breakout = Candle(80, 103m);
        var decision = strategy.Decide(breakout, Spec, null, Quote(breakout));

        Assert.Equal(DecisionStatus.Approved, decision.Status);
        Assert.NotNull(decision.Intent);
        Assert.Equal(TradeSide.Buy, decision.Intent!.Side);
        Assert.True(decision.Intent.StopPrice < decision.Intent.EntryPrice);
        Assert.True(decision.Intent.TargetPrice > decision.Intent.EntryPrice);
    }
}
