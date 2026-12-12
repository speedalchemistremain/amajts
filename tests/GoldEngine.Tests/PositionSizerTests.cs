// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.Risk;
using static GoldEngine.Tests.TestData;

namespace GoldEngine.Tests;

public sealed class PositionSizerTests
{
    private static SizingResult Buy(
        decimal entry, decimal stop, decimal risk, decimal costs = 0m, InstrumentSpecification? spec = null) =>
        PositionSizer.Calculate(spec ?? Spec(), TradeSide.Buy, entry, stop, risk, costs);

    // --- input validation -------------------------------------------------

    [Theory]
    [InlineData(0, 99, 25, 0)]     // entry zero
    [InlineData(-1, 99, 25, 0)]    // entry negative
    [InlineData(100, 0, 25, 0)]    // stop zero
    [InlineData(100, 99, 0, 0)]    // risk zero
    [InlineData(100, 99, -1, 0)]   // risk negative
    [InlineData(100, 99, 25, -1)]  // negative costs
    public void InvalidInputIsRejected(decimal entry, decimal stop, decimal risk, decimal costs)
    {
        var result = Buy(entry, stop, risk, costs);

        Assert.False(result.CanTrade);
        Assert.Equal(0m, result.Volume);
        Assert.Equal("INVALID_INPUT", result.ReasonCode);
    }

    [Fact]
    public void UndefinedSideIsRejected()
    {
        var result = PositionSizer.Calculate(Spec(), (TradeSide)42, 100m, 99m, 25m);
        Assert.Equal("INVALID_INPUT", result.ReasonCode);
    }

    [Fact]
    public void NullSpecThrows()
    {
        Assert.Throws<ArgumentNullException>(
            () => PositionSizer.Calculate(null!, TradeSide.Buy, 100m, 99m, 25m));
    }

    public static TheoryData<InstrumentSpecification> InvalidSpecs() => new()
    {
        Spec(contractSize: 0m),
        Spec(tickSize: 0m),
        Spec(tickValue: 0m),
        Spec(minimumVolume: 0m),
        Spec(volumeStep: 0m),
        Spec() with { Symbol = " " },
        Spec() with { AccountCurrency = null },
        Spec() with { AccountCurrency = "" },
        Spec() with { TickValueLoss = 0m },
        Spec() with { Point = 0m },
        Spec() with { StopsLevelPoints = -1m, Point = 0.01m },
        Spec() with { StopsLevelPoints = 50m },          // points without Point size
        Spec() with { MaximumVolume = 0.001m },          // below minimum volume
    };

    [Theory]
    [MemberData(nameof(InvalidSpecs))]
    public void InvalidSpecificationIsRejected(InstrumentSpecification spec)
    {
        Assert.Equal("INVALID_INPUT", Buy(100m, 99m, 25m, spec: spec).ReasonCode);
    }

    [Theory]
    [InlineData(100.005, 99)]
    [InlineData(100, 99.005)]
    public void PriceOffTickIsRejected(decimal entry, decimal stop)
    {
        Assert.Equal("PRICE_NOT_ON_TICK", Buy(entry, stop, 25m).ReasonCode);
    }

    // --- stop side and distance (audit #1, #2) ----------------------------

    [Theory]
    [InlineData(TradeSide.Buy, 100, 101)]  // buy stop above entry
    [InlineData(TradeSide.Sell, 100, 99)]  // sell stop below entry
    [InlineData(TradeSide.Buy, 100, 100)]  // zero distance
    [InlineData(TradeSide.Sell, 100, 100)]
    public void StopNotOnLosingSideIsRejected(TradeSide side, decimal entry, decimal stop)
    {
        var result = PositionSizer.Calculate(Spec(), side, entry, stop, 25m);

        Assert.False(result.CanTrade);
        Assert.Equal("STOP_WRONG_SIDE", result.ReasonCode);
    }

    [Fact]
    public void ZeroStopDistanceWithCostsIsRejected()
    {
        // Before the fix this sized to riskBudget / costs = 500 lots.
        var result = Buy(100m, 100m, 25m, costs: 0.05m);

        Assert.False(result.CanTrade);
        Assert.Equal(0m, result.Volume);
    }

    [Fact]
    public void StopInsideBrokerStopsLevelIsRejected()
    {
        var spec = Spec() with { StopsLevelPoints = 50m, Point = 0.01m }; // 0.50 minimum
        Assert.Equal("STOP_INSIDE_STOPS_LEVEL", Buy(100m, 99.9m, 25m, spec: spec).ReasonCode);
    }

    [Fact]
    public void StopExactlyAtStopsLevelIsAccepted()
    {
        var spec = Spec() with { StopsLevelPoints = 50m, Point = 0.01m };
        Assert.True(Buy(100m, 99.5m, 25m, spec: spec).CanTrade);
    }

    [Fact]
    public void ZeroStopsLevelAllowsOneTickStop()
    {
        var spec = Spec() with { StopsLevelPoints = 0m };
        var result = Buy(100m, 99.99m, 0.05m, spec: spec);

        Assert.True(result.CanTrade);
        Assert.Equal(0.05m, result.Volume);
    }

    [Fact]
    public void SellIsSizedLikeMirroredBuy()
    {
        var sell = PositionSizer.Calculate(Spec(), TradeSide.Sell, 100m, 101m, 25m);
        var buy = Buy(100m, 99m, 25m);

        Assert.True(sell.CanTrade);
        Assert.Equal(buy.Volume, sell.Volume);
        Assert.Equal(buy.EstimatedLoss, sell.EstimatedLoss);
    }

    // --- sizing maths ------------------------------------------------------

    [Fact]
    public void ExactBudgetGivesExactVolume()
    {
        // 1.00 distance = 100 ticks x 1 = 100 per lot; 25 / 100 = 0.25 lots.
        var result = Buy(100m, 99m, 25m);

        Assert.True(result.CanTrade);
        Assert.Equal(0.25m, result.Volume);
        Assert.Equal(25m, result.EstimatedLoss);
        Assert.Equal("RISK_BUDGET_OK", result.ReasonCode);
    }

    [Fact]
    public void VolumeIsFlooredToVolumeStep()
    {
        var result = Buy(100m, 99m, 27.5m); // raw 0.275 -> 0.27

        Assert.Equal(0.27m, result.Volume);
        Assert.Equal(27m, result.EstimatedLoss);
    }

    [Fact]
    public void CostsAreIncludedInLossPerLot()
    {
        var result = Buy(100m, 99m, 25m, costs: 10m); // 110 per lot -> 0.22

        Assert.Equal(0.22m, result.Volume);
        Assert.Equal(24.2m, result.EstimatedLoss);
    }

    [Fact]
    public void LossTickValueIsPreferredOverTickValue()
    {
        var spec = Spec() with { TickValueLoss = 1.25m }; // 125 per lot
        var result = Buy(100m, 99m, 25m, spec: spec);

        Assert.Equal(0.2m, result.Volume);
        Assert.Equal(25m, result.EstimatedLoss);
    }

    [Theory]
    [InlineData(TradeSide.Buy, 100, 99, 25)]
    [InlineData(TradeSide.Buy, 100, 99.37, 2.5)]
    [InlineData(TradeSide.Buy, 2000, 1990, 1000)]
    [InlineData(TradeSide.Sell, 100, 101.13, 17.77)]
    public void EstimatedLossNeverExceedsBudget(TradeSide side, decimal entry, decimal stop, decimal risk)
    {
        var result = PositionSizer.Calculate(Spec(), side, entry, stop, risk, 0.7m);

        Assert.True(result.CanTrade);
        Assert.True(result.EstimatedLoss <= risk);
    }

    [Fact]
    public void CoarseVolumeStepIsRespected()
    {
        var spec = Spec(minimumVolume: 0.1m, volumeStep: 0.1m);
        Assert.Equal(0.2m, Buy(100m, 99m, 29m, spec: spec).Volume);
    }

    [Fact]
    public void VolumeStepIsAnchoredAtMinimumVolume()
    {
        var spec = Spec(minimumVolume: 0.25m, volumeStep: 0.10m);

        var result = Buy(100m, 99m, 39m, spec: spec); // raw 0.39 -> allowed 0.35

        Assert.True(result.CanTrade);
        Assert.Equal(0.35m, result.Volume);
        Assert.Equal(35m, result.EstimatedLoss);
    }

    [Fact]
    public void MaximumVolumeCapIsFlooredOnMinimumAnchoredStep()
    {
        var spec = Spec(minimumVolume: 0.25m, volumeStep: 0.10m) with { MaximumVolume = 0.43m };

        var result = Buy(100m, 99m, 45m, spec: spec); // cap 0.43 -> allowed 0.35

        Assert.True(result.CanTrade);
        Assert.Equal(0.35m, result.Volume);
        Assert.Equal("VOLUME_CAPPED_AT_MAXIMUM", result.ReasonCode);
    }

    [Fact]
    public void BudgetBelowMinimumVolumeIsRejected()
    {
        var result = Buy(100m, 99m, 0.99m);

        Assert.False(result.CanTrade);
        Assert.Equal("MIN_VOLUME_EXCEEDS_RISK_BUDGET", result.ReasonCode);
    }

    // --- maximum volume ----------------------------------------------------

    [Fact]
    public void VolumeIsCappedAtBrokerMaximum()
    {
        var spec = Spec() with { MaximumVolume = 0.1m };
        var result = Buy(100m, 99m, 25m, spec: spec); // would be 0.25

        Assert.True(result.CanTrade);
        Assert.Equal(0.1m, result.Volume);
        Assert.Equal(10m, result.EstimatedLoss);
        Assert.Equal("VOLUME_CAPPED_AT_MAXIMUM", result.ReasonCode);
    }

    [Fact]
    public void MaximumOffStepIsFlooredToStep()
    {
        var spec = Spec() with { MaximumVolume = 0.105m };
        Assert.Equal(0.1m, Buy(100m, 99m, 25m, spec: spec).Volume);
    }

    [Fact]
    public void TinyStopNoLongerProducesUnboundedVolume()
    {
        var spec = Spec() with { MaximumVolume = 5m };
        var result = Buy(100m, 99.99m, 1000m, spec: spec); // raw 1000 lots

        Assert.Equal(5m, result.Volume);
    }
}
