// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.PositionManager;
using static GoldEngine.Tests.TestData;

namespace GoldEngine.Tests;

public sealed class CandleValidationTests
{
    [Fact]
    public void WellFormedCandleIsUsable()
    {
        Assert.True(CandleValidation.IsUsable(Candle()));
    }

    [Fact]
    public void Doji_AllPricesEqual_IsUsable()
    {
        Assert.True(CandleValidation.IsUsable(Candle(100m, 100m, 100m, 100m, volume: 0m)));
    }

    [Theory]
    [InlineData(100, 101, 99, 102)]   // close above high
    [InlineData(98, 101, 99, 100)]    // open below low
    [InlineData(100, 99, 101, 100)]   // high below low
    public void OhlcOutOfRangeIsRejected(decimal open, decimal high, decimal low, decimal close)
    {
        Assert.False(CandleValidation.IsUsable(Candle(open, high, low, close)));
    }

    [Fact]
    public void NegativeVolumeIsRejected()
    {
        Assert.False(CandleValidation.IsUsable(Candle(volume: -1m)));
    }

    [Fact]
    public void DefaultTimeIsRejected()
    {
        Assert.False(CandleValidation.IsUsable(Candle(time: default(DateTimeOffset))));
    }

    [Fact]
    public void ZeroCloseIsRejected()
    {
        Assert.False(CandleValidation.IsUsable(Candle(0m, 0m, 0m, 0m)));
    }

    [Fact]
    public void NegativeLowIsRejected()
    {
        Assert.False(CandleValidation.IsUsable(Candle(1m, 2m, -1m, 1m)));
    }

    [Fact]
    public void ZeroLowIsRejected()
    {
        Assert.False(CandleValidation.IsUsable(Candle(1m, 2m, 0m, 1m)));
    }
}

public sealed class PositionRulesTests
{
    private static readonly DateTimeOffset NextCandleTime = T0.AddMinutes(1);

    private static PositionState Position(
        TradeSide side,
        decimal stop,
        bool isOpen = true,
        decimal? target = null) =>
        new("TEST.SYM", side, 100m, stop, 0.1m, T0, isOpen, target);

    [Theory]
    [InlineData(98.99, true)]  // through stop
    [InlineData(99.00, true)]  // touch counts as hit
    [InlineData(99.01, false)]
    public void BuyStopUsesCandleLow(decimal low, bool expected)
    {
        var candle = Candle(100m, 101m, low, 100m, time: NextCandleTime);
        Assert.Equal(expected, PositionRules.IsStopHit(Position(TradeSide.Buy, 99m), candle));
    }

    [Theory]
    [InlineData(101.01, true)]
    [InlineData(101.00, true)]
    [InlineData(100.99, false)]
    public void SellStopUsesCandleHigh(decimal high, bool expected)
    {
        var candle = Candle(100m, high, 99.5m, 100m, time: NextCandleTime);
        Assert.Equal(expected, PositionRules.IsStopHit(Position(TradeSide.Sell, 101m), candle));
    }

    [Fact]
    public void ClosedPositionNeverReportsStopHit()
    {
        var candle = Candle(100m, 101m, 90m, 95m, time: NextCandleTime);
        Assert.False(PositionRules.IsStopHit(Position(TradeSide.Buy, 99m, isOpen: false), candle));
    }

    [Fact]
    public void EntryCandleDoesNotEvaluateStopOrTarget()
    {
        var candle = Candle(100m, 102m, 98m, 101m, time: T0);
        var position = Position(TradeSide.Buy, 99m, target: 101m);

        Assert.False(PositionRules.IsStopHit(position, candle));
        Assert.Null(PositionRules.EvaluateExit(position, candle));
    }

    [Fact]
    public void BuyGapThroughStopFillsAtCandleOpen()
    {
        var candle = Candle(97m, 100m, 96m, 98m, time: NextCandleTime);
        var exit = PositionRules.EvaluateExit(Position(TradeSide.Buy, 99m), candle);

        Assert.NotNull(exit);
        Assert.Equal(PositionExitReason.StopLoss, exit.Reason);
        Assert.Equal(97m, exit.FillPrice);
    }

    [Fact]
    public void SellGapThroughStopFillsAtCandleOpen()
    {
        var candle = Candle(103m, 104m, 100m, 102m, time: NextCandleTime);
        var exit = PositionRules.EvaluateExit(Position(TradeSide.Sell, 101m), candle);

        Assert.NotNull(exit);
        Assert.Equal(PositionExitReason.StopLoss, exit.Reason);
        Assert.Equal(103m, exit.FillPrice);
    }

    [Fact]
    public void StopWinsWhenStopAndTargetAreTouchedInSameCandle()
    {
        var candle = Candle(100m, 102m, 98m, 100m, time: NextCandleTime);
        var exit = PositionRules.EvaluateExit(Position(TradeSide.Buy, 99m, target: 101m), candle);

        Assert.NotNull(exit);
        Assert.Equal(PositionExitReason.StopLoss, exit.Reason);
        Assert.Equal(99m, exit.FillPrice);
    }

    [Fact]
    public void TargetCanExitOnTheCandleAfterEntry()
    {
        var candle = Candle(100m, 102m, 99.5m, 101.5m, time: NextCandleTime);
        var exit = PositionRules.EvaluateExit(Position(TradeSide.Buy, 99m, target: 101m), candle);

        Assert.NotNull(exit);
        Assert.Equal(PositionExitReason.TakeProfit, exit.Reason);
        Assert.Equal(101m, exit.FillPrice);
    }

    [Fact]
    public void QuoteBasedLongExitUsesBidAndExplicitTimestamp()
    {
        var exit = PositionRules.EvaluateQuoteExit(
            Position(TradeSide.Buy, 99m, target: 102m),
            bid: 98.99m,
            ask: 99.01m,
            NextCandleTime);

        Assert.NotNull(exit);
        Assert.Equal(PositionExitReason.StopLoss, exit.Reason);
        Assert.Equal(98.99m, exit.FillPrice);
    }

    [Fact]
    public void QuoteBasedShortExitUsesAsk()
    {
        var exit = PositionRules.EvaluateQuoteExit(
            Position(TradeSide.Sell, 101m, target: 98m),
            bid: 101.99m,
            ask: 102.01m,
            NextCandleTime);

        Assert.NotNull(exit);
        Assert.Equal(PositionExitReason.StopLoss, exit.Reason);
        Assert.Equal(102.01m, exit.FillPrice);
    }

    [Fact]
    public void QuoteBasedExitDoesNotEvaluateEntryTimestamp()
    {
        var exit = PositionRules.EvaluateQuoteExit(
            Position(TradeSide.Buy, 99m),
            bid: 98m,
            ask: 98.02m,
            T0);

        Assert.Null(exit);
    }

    [Fact]
    public void QuoteBasedExitRejectsInvalidBidAsk()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PositionRules.EvaluateQuoteExit(
                Position(TradeSide.Buy, 99m), bid: 100m, ask: 99.99m, NextCandleTime));
    }
}

public sealed class InstrumentSpecificationTests
{
    [Fact]
    public void SyntheticSpecIsValid() => Assert.True(Spec().IsValid);

    [Theory]
    [InlineData(0, 0.01, 1, 0.01, 0.01)]
    [InlineData(100, -0.01, 1, 0.01, 0.01)]
    [InlineData(100, 0.01, 0, 0.01, 0.01)]
    [InlineData(100, 0.01, 1, 0, 0.01)]
    [InlineData(100, 0.01, 1, 0.01, 0)]
    public void NonPositiveFieldsAreInvalid(
        decimal contract, decimal tick, decimal tickValue, decimal min, decimal step)
    {
        Assert.False(Spec(contract, tick, tickValue, min, step).IsValid);
    }
}
