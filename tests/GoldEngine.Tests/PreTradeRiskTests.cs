// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.Risk;
using static GoldEngine.Tests.TestData;

namespace GoldEngine.Tests;

public sealed class PreTradeRiskTests
{
    // Mirrors the provisional docs: 10 daily ceiling, 1 position, 2 losses.
    private static readonly RiskLimits Limits = new(10m, 1, 2);

    private static RiskSnapshot Snapshot(
        decimal realized = 0m, decimal unrealized = 0m, int losses = 0, int open = 0,
        decimal costs = 0m, decimal openRisk = 0m, bool kill = false) =>
        new(realized, unrealized, losses, open, costs, openRisk, kill);

    // 1.00 stop = 100 per lot; 2.50 budget -> 0.02 lots, 2.00 worst case.
    private static PreTradeRequest Request(decimal budget = 2.5m, decimal costs = 0m) =>
        new(Spec(), TradeSide.Buy, 100m, 99m, budget, costs);

    [Fact]
    public void CleanDayApprovesSizedTrade()
    {
        var result = PreTradeRisk.Evaluate(Limits, Snapshot(), Request());

        Assert.True(result.Approved);
        Assert.Equal(0.02m, result.Volume);
        Assert.Equal(2m, result.EstimatedLoss);
        Assert.Equal(10m, result.RemainingDailyRoom);
    }

    [Fact]
    public void TradeThatWouldBreachDailyCeilingIsRejected()
    {
        // Audit #3: realized -8.50 passes the old guard, but 2.00 more breaks -10.
        var result = PreTradeRisk.Evaluate(Limits, Snapshot(realized: -8.5m), Request());

        Assert.False(result.Approved);
        Assert.Equal("RISK_DAILY_ROOM_INSUFFICIENT", result.ReasonCode);
        Assert.Equal(1.5m, result.RemainingDailyRoom);
        Assert.Equal(0m, result.Volume);
    }

    [Fact]
    public void WorstCaseExactlyFillingRoomIsApproved()
    {
        var result = PreTradeRisk.Evaluate(Limits, Snapshot(realized: -8m), Request());

        Assert.True(result.Approved);
        Assert.Equal(2m, result.RemainingDailyRoom);
    }

    [Fact]
    public void SizeIsNeverReducedToFitRoom()
    {
        // No squeezing: 1.5 room with a 2.00 trade is a reject, not a 0.01-lot trade.
        var result = PreTradeRisk.Evaluate(Limits, Snapshot(realized: -8.5m), Request());
        Assert.False(result.Approved);
    }

    [Fact]
    public void SizeIsNeverIncreasedAfterLosses()
    {
        var fresh = PreTradeRisk.Evaluate(Limits, Snapshot(), Request());
        var afterLoss = PreTradeRisk.Evaluate(Limits, Snapshot(realized: -5m, losses: 1), Request());

        Assert.True(afterLoss.Approved);
        Assert.Equal(fresh.Volume, afterLoss.Volume);
    }

    [Fact]
    public void TradingCostsReduceRoom()
    {
        var result = PreTradeRisk.Evaluate(Limits, Snapshot(realized: -6m, costs: 2.5m), Request());

        Assert.False(result.Approved);
        Assert.Equal(1.5m, result.RemainingDailyRoom);
    }

    [Fact]
    public void OpenRiskToStopsReducesRoom()
    {
        var limits = Limits with { MaximumOpenPositions = 2 };
        var result = PreTradeRisk.Evaluate(limits, Snapshot(open: 1, openRisk: 8.5m), Request());

        Assert.False(result.Approved);
        Assert.Equal("RISK_DAILY_ROOM_INSUFFICIENT", result.ReasonCode);
    }

    [Fact]
    public void GuardRejectionComesBeforeSizing()
    {
        var bad = Request() with { Stop = 101m }; // would be STOP_WRONG_SIDE
        var result = PreTradeRisk.Evaluate(Limits, Snapshot(losses: 2), bad);

        Assert.Equal("RISK_CONSECUTIVE_LOSS_LIMIT", result.ReasonCode);
    }

    [Fact]
    public void SizingRejectionIsPropagated()
    {
        var bad = Request() with { Stop = 101m };
        Assert.Equal("STOP_WRONG_SIDE", PreTradeRisk.Evaluate(Limits, Snapshot(), bad).ReasonCode);
    }

    [Fact]
    public void KillSwitchBlocksEverything()
    {
        var result = PreTradeRisk.Evaluate(Limits, Snapshot(kill: true), Request());

        Assert.False(result.Approved);
        Assert.Equal("RISK_KILL_SWITCH", result.ReasonCode);
    }

    [Fact]
    public void KillSwitchWinsOverInvalidConfiguration()
    {
        var result = RiskGuard.Evaluate(new RiskLimits(0m, 0, 0), Snapshot(kill: true));
        Assert.Equal("RISK_KILL_SWITCH", result.ReasonCode);
    }

    [Fact]
    public void RemainingRoomNeverNegative()
    {
        Assert.Equal(0m, RiskGuard.RemainingDailyRoom(Limits, Snapshot(realized: -50m)));
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    public void NegativeCostsOrOpenRiskAreInvalid(decimal costs, decimal openRisk)
    {
        var result = RiskGuard.Evaluate(Limits, Snapshot(costs: costs, openRisk: openRisk));
        Assert.Equal("RISK_CONFIGURATION_INVALID", result.ReasonCode);
    }

    [Fact]
    public void NullRequestThrows()
    {
        Assert.Throws<ArgumentNullException>(() => PreTradeRisk.Evaluate(Limits, Snapshot(), null!));
    }
}
