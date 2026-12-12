// free signals: https://194-242-56-10.sslip.io/m/gh
using System.Globalization;
using GoldEngine.Core;
using GoldEngine.Execution;
using static GoldEngine.Tests.TestData;

namespace GoldEngine.Tests;

public sealed class SimulationExecutorTests
{
    private readonly SimulationExecutor _executor = new();

    [Fact]
    public void BuyUsesAskAndAppliesAdverseSlippageInTicks()
    {
        var fill = Fill(TradeSide.Buy, bid: 99.99m, ask: 100.01m, slippageTicks: 2m);

        Assert.Equal(100.01m, fill.QuotePrice);
        Assert.Equal(100.03m, fill.FillPrice);
        Assert.Equal(0.02m, fill.Spread);
        Assert.Equal(2m, fill.SlippageTicks);
    }

    [Fact]
    public void SellUsesBidAndAppliesAdverseSlippageInTicks()
    {
        var fill = Fill(TradeSide.Sell, bid: 99.99m, ask: 100.01m, slippageTicks: 2m);

        Assert.Equal(99.99m, fill.QuotePrice);
        Assert.Equal(99.97m, fill.FillPrice);
        Assert.Equal(0.02m, fill.Spread);
    }

    [Fact]
    public void FillRoundsBuyUpAndSellDownToTick()
    {
        var buy = Fill(TradeSide.Buy, bid: 100.001m, ask: 100.001m, slippageTicks: 1m);
        var sell = Fill(TradeSide.Sell, bid: 100.009m, ask: 100.019m, slippageTicks: 1m);

        Assert.Equal(100.02m, buy.FillPrice);
        Assert.Equal(99.99m, sell.FillPrice);
        Assert.Equal(1.9m, buy.SlippageTicks);
        Assert.Equal(1.9m, sell.SlippageTicks);
    }

    [Fact]
    public void CommissionIsCalculatedFromExplicitPerLotCost()
    {
        var fill = Fill(volume: 0.10m, commissionPerLot: 3.50m);

        Assert.Equal(0.35m, fill.Commission);
    }

    [Fact]
    public void FillCopiesIntentAndTimeAndUsesExecutionModeEnum()
    {
        var fill = Fill(volume: 0.37m, mode: ExecutionMode.Paper);

        Assert.Equal("TEST.SYM", fill.Symbol);
        Assert.Equal(TradeSide.Buy, fill.Side);
        Assert.Equal(100m, fill.RequestedPrice);
        Assert.Equal(0.37m, fill.Volume);
        Assert.Equal(T0, fill.Time);
        Assert.Equal(ExecutionMode.Paper, fill.Mode);
    }

    [Theory]
    [InlineData(0, 100, 0)]   // zero volume
    [InlineData(-1, 100, 0)]  // negative volume
    [InlineData(0.10, 0, 0)]  // zero entry
    [InlineData(0.10, 100, -1)] // negative slippage
    public void InvalidInputThrows(decimal volume, decimal entry, decimal slippageTicks)
    {
        var intent = Intent(entry: entry, volume: volume);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            _executor.Fill(intent, Spec(), 99.99m, 100.01m, slippageTicks, 0m, T0, ExecutionMode.Backtest));
    }

    [Fact]
    public void NegativeSlippageNamesSlippageTicksParameter()
    {
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            Fill(slippageTicks: -1m));

        Assert.Equal("slippageTicks", ex.ParamName);
    }

    [Fact]
    public void SellFillNeverGoesNonPositive()
    {
        var intent = Intent(TradeSide.Sell, entry: 0.10m, stop: 0.20m);
        var ex = Assert.Throws<ArgumentOutOfRangeException>(() =>
            _executor.Fill(intent, Spec(), 0.10m, 0.11m, 20m, 0m, T0, ExecutionMode.Backtest));

        Assert.Equal("slippageTicks", ex.ParamName);
    }

    [Fact]
    public void InvalidBidAskSpreadIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Fill(bid: 100.02m, ask: 100.01m));
    }

    [Fact]
    public void NegativeCommissionIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Fill(commissionPerLot: -0.01m));
    }

    [Fact]
    public void IntentAndSpecificationMustUseSameSymbol()
    {
        var intent = Intent() with { Symbol = "OTHER.SYM" };

        Assert.Throws<ArgumentException>(() =>
            _executor.Fill(intent, Spec(), 99.99m, 100.01m, 0m, 0m, T0, ExecutionMode.Backtest));
    }

    [Theory]
    [InlineData("0.03")] // below broker minimum
    [InlineData("0.06")] // multiple of step, but off the minimum-anchored grid
    [InlineData("0.08")]
    [InlineData("0.11")] // on the grid, above maximum
    [InlineData("0")]
    [InlineData("-0.05")]
    public void RejectsVolumeOffTheBrokerVolumeGrid(string volume)
    {
        var spec = Spec(minimumVolume: 0.05m, volumeStep: 0.02m) with { MaximumVolume = 0.09m };
        var intent = Intent(volume: decimal.Parse(volume, CultureInfo.InvariantCulture));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            _executor.Fill(intent, spec, 99.99m, 100.01m, 0m, 0m, T0, ExecutionMode.Backtest));
    }

    [Fact]
    public void AcceptsVolumeOnTheMinimumAnchoredGrid()
    {
        var spec = Spec(minimumVolume: 0.05m, volumeStep: 0.02m);

        var fill = _executor.Fill(Intent(volume: 0.07m), spec, 99.99m, 100.01m, 0m, 0m, T0, ExecutionMode.Backtest);

        Assert.Equal(0.07m, fill.Volume);
    }

    private SimulatedFill Fill(
        TradeSide side = TradeSide.Buy,
        decimal bid = 99.99m,
        decimal ask = 100.01m,
        decimal slippageTicks = 0m,
        decimal volume = 0.10m,
        decimal entry = 100m,
        decimal commissionPerLot = 0m,
        ExecutionMode mode = ExecutionMode.Backtest)
    {
        var stop = side == TradeSide.Buy ? entry - 1m : entry + 1m;
        return _executor.Fill(
            Intent(side, entry, stop, volume),
            Spec(),
            bid,
            ask,
            slippageTicks,
            commissionPerLot,
            T0,
            mode);
    }
}

