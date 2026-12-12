// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Risk;

namespace GoldEngine.Tests;

public sealed class RiskGuardTests
{
    private static readonly RiskLimits Limits = new(
        MaximumDailyLoss: 10m, MaximumOpenPositions: 1, MaximumConsecutiveLosses: 2);

    private static RiskCheck Eval(
        decimal realized = 0m, decimal unrealized = 0m, int losses = 0, int open = 0) =>
        RiskGuard.Evaluate(Limits, new RiskSnapshot(realized, unrealized, losses, open));

    [Fact]
    public void CleanSnapshotPasses()
    {
        var result = Eval();
        Assert.True(result.Approved);
        Assert.Equal("RISK_CHECK_PASSED", result.ReasonCode);
    }

    [Fact]
    public void DailyLossExactlyAtLimitIsBlocked()
    {
        Assert.Equal("RISK_DAILY_LOSS_LIMIT", Eval(realized: -10m).ReasonCode);
    }

    [Fact]
    public void DailyLossJustInsideLimitPasses()
    {
        Assert.True(Eval(realized: -9.99m).Approved);
    }

    [Fact]
    public void UnrealizedProfitOffsetsRealizedLoss()
    {
        // Current behaviour: total P/L = realized + unrealized.
        Assert.True(Eval(realized: -12m, unrealized: 3m).Approved);
    }

    [Fact]
    public void ConsecutiveLossesAtLimitAreBlocked()
    {
        Assert.Equal("RISK_CONSECUTIVE_LOSS_LIMIT", Eval(losses: 2).ReasonCode);
        Assert.True(Eval(losses: 1).Approved);
    }

    [Fact]
    public void OpenPositionsAtLimitAreBlocked()
    {
        Assert.Equal("RISK_MAX_OPEN_POSITIONS", Eval(open: 1).ReasonCode);
    }

    [Fact]
    public void DailyLossIsReportedFirstWhenSeveralLimitsBreach()
    {
        Assert.Equal("RISK_DAILY_LOSS_LIMIT", Eval(realized: -10m, losses: 5, open: 3).ReasonCode);
    }

    public static TheoryData<RiskLimits, RiskSnapshot> InvalidConfigurations() => new()
    {
        { new RiskLimits(0m, 1, 2), new RiskSnapshot(0m, 0m, 0, 0) },
        { new RiskLimits(-1m, 1, 2), new RiskSnapshot(0m, 0m, 0, 0) },
        { new RiskLimits(10m, 0, 2), new RiskSnapshot(0m, 0m, 0, 0) },
        { new RiskLimits(10m, 1, 0), new RiskSnapshot(0m, 0m, 0, 0) },
        { new RiskLimits(10m, 1, 2), new RiskSnapshot(0m, 0m, -1, 0) },
        { new RiskLimits(10m, 1, 2), new RiskSnapshot(0m, 0m, 0, -1) },
    };

    [Theory]
    [MemberData(nameof(InvalidConfigurations))]
    public void InvalidConfigurationIsBlocked(RiskLimits limits, RiskSnapshot snapshot)
    {
        var result = RiskGuard.Evaluate(limits, snapshot);
        Assert.False(result.Approved);
        Assert.Equal("RISK_CONFIGURATION_INVALID", result.ReasonCode);
    }
}
