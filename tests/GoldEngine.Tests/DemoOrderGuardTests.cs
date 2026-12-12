// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.LiveExecution;

namespace GoldEngine.Tests;

public sealed class DemoOrderGuardTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);

    // tick 0.01, tick value 1 per lot, loss tick value 1.1 per lot, min/step 0.01, stops level 10 points of 0.01.
    private static readonly InstrumentSpecification Spec = new(
        "TEST.SYM", 100m, 0.01m, 1m, 0.01m, 0.01m, StopsLevelPoints: 10m,
        AccountCurrency: "USD", TickValueLoss: 1.1m, MaximumVolume: 100m, Point: 0.01m);

    private static readonly DemoOrderLimits Limits = new(
        MaxVolume: 0.05m, MaxOpenPositions: 1, MaxDailyLoss: 50m, DeviationPoints: 10, MagicNumber: 7_310_001);

    private static readonly DemoAccountState Demo = new(AccountMode.Demo, "USD", 1000m, 1000m);
    private static readonly DemoRiskState Flat = new(0m, 0m, 0);

    [Fact]
    public void AValidIntentOnADemoAccountPasses() =>
        Assert.Null(Check(Buy()));

    [Theory]
    [InlineData(AccountMode.Real)]
    [InlineData(AccountMode.Contest)]
    [InlineData(AccountMode.Unknown)]
    public void OnlyDemoAccountsMayTrade(AccountMode mode) =>
        Assert.Contains("demo", Check(Buy(), account: Demo with { Mode = mode }));

    [Fact]
    public void TheKillSwitchBlocksEverything() =>
        Assert.Contains("kill switch", Check(Buy(), killSwitch: true));

    [Fact]
    public void AccountCurrencyMustMatchTheSpecification() =>
        Assert.Contains("currency", Check(Buy(), account: Demo with { Currency = "EUR" }));

    [Fact]
    public void VolumeMustBeOnTheGridAndWithinTheLimit()
    {
        Assert.Contains("volume", Check(Buy() with { Volume = 0.015m }));
        Assert.Contains("volume limit", Check(Buy() with { Volume = 0.06m }));
    }

    [Fact]
    public void StopMustBeOnTheLosingSideOutsideTheStopsLevelAndOnTheTickGrid()
    {
        Assert.Contains("stop", Check(Buy() with { StopPrice = 100.50m }));
        Assert.Contains("stops level", Check(Buy() with { StopPrice = 99.95m }));
        Assert.Contains("tick", Check(Buy() with { StopPrice = 99.505m }));
    }

    [Fact]
    public void TargetMustBeOnTheProfitableSide() =>
        Assert.Contains("target", Check(Buy() with { TargetPrice = 99.80m }));

    [Fact]
    public void OpenPositionLimitIsEnforced() =>
        Assert.Contains("open positions", Check(Buy(), risk: Flat with { OpenPositions = 1 }));

    [Fact]
    public void DailyLossLimitCountsClosedOpenAndThisTradesStop()
    {
        // This trade risks (50 ticks to the stop + 10 points of allowed slippage) * 1.1 * 0.05 lots = 3.30.
        Assert.Null(Check(Buy(), risk: new DemoRiskState(-40m, -6.5m, 0)));          // -46.5 - 3.3 = -49.8
        Assert.Contains("daily loss", Check(Buy(), risk: new DemoRiskState(-40m, -7m, 0))); // -50.3
        Assert.Contains("daily loss", Check(Buy(), risk: new DemoRiskState(-50m, 0m, 0)));
        // Open profit does not buy extra room.
        Assert.Contains("daily loss", Check(Buy(), risk: new DemoRiskState(-49m, 30m, 0)));
    }

    [Fact]
    public void SellsAreCheckedMirrored()
    {
        var sell = Buy() with { Side = TradeSide.Sell, StopPrice = 100.50m, TargetPrice = 99.50m };
        Assert.Null(Check(sell));
        Assert.Contains("stop", Check(sell with { StopPrice = 99.50m }));
    }

    [Fact]
    public void SymbolMustMatchAndLimitsMustBeValid()
    {
        Assert.Contains("symbol", Check(Buy() with { Symbol = "OTHER" }));
        Assert.Contains("limits", Check(Buy(), limits: Limits with { MaxDailyLoss = 0m }));
        Assert.Contains("limits", Check(Buy(), limits: Limits with { MagicNumber = 0 }));
        Assert.Contains("limits", Check(Buy(), limits: Limits with { DeviationPoints = 1001 }));
    }

    private static TradeIntent Buy() =>
        new("TEST.SYM", TradeSide.Buy, 100.00m, 99.50m, 100.50m, 0.05m, T0, "TEST", "Test intent.");

    private static string? Check(
        TradeIntent intent,
        DemoAccountState? account = null,
        DemoRiskState? risk = null,
        DemoOrderLimits? limits = null,
        bool killSwitch = false) =>
        DemoOrderGuard.Check(intent, Spec, account ?? Demo, risk ?? Flat, limits ?? Limits, killSwitch);
}
