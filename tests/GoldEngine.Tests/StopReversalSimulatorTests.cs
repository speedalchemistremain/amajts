// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.Execution;

namespace GoldEngine.Tests;

public sealed class StopReversalSimulatorTests
{
    private readonly StopReversalSimulator _simulator = new();

    private static RecoverySequenceOptions Options(
        bool reversal = true,
        bool martingale = true,
        decimal multiplier = 2m,
        int maxLevels = 3,
        decimal maxVolume = 1m,
        decimal maxLoss = 100m) =>
        new(reversal, martingale, multiplier, maxLevels, maxVolume, maxLoss);

    [Fact]
    public void StopReversesSideAndDoublesVolumeWhenEnabled()
    {
        var state = _simulator.Start(TradeSide.Buy, 0.01m, Options());

        var decision = _simulator.OnExit(
            state, RecoveryExitReason.StopLoss, -1m, Options());

        Assert.True(decision.ShouldOpenNextPosition);
        Assert.Equal(TradeSide.Sell, decision.NextSide);
        Assert.Equal(0.02m, decision.NextVolume);
        Assert.Equal(1, decision.RecoveryLevel);
        Assert.Equal(1m, decision.CumulativeLoss);
        Assert.Equal(decision.NextSide, decision.NextState.CurrentSide);
        Assert.Equal(decision.NextVolume, decision.NextState.CurrentVolume);
    }

    [Fact]
    public void MartingaleCanBeEnabledWithoutDirectionReversal()
    {
        var options = Options(reversal: false, martingale: true);
        var state = _simulator.Start(TradeSide.Sell, 0.01m, options);

        var decision = _simulator.OnExit(state, RecoveryExitReason.StopLoss, -1m, options);

        Assert.Equal(TradeSide.Sell, decision.NextSide);
        Assert.Equal(0.02m, decision.NextVolume);
    }

    [Fact]
    public void ReversalCanBeEnabledWithoutMartingale()
    {
        var options = Options(reversal: true, martingale: false);
        var state = _simulator.Start(TradeSide.Buy, 0.03m, options);

        var decision = _simulator.OnExit(state, RecoveryExitReason.StopLoss, -1m, options);

        Assert.Equal(TradeSide.Sell, decision.NextSide);
        Assert.Equal(0.03m, decision.NextVolume);
    }

    [Fact]
    public void TakeProfitResetsSequenceWithoutOpeningAnotherPosition()
    {
        var options = Options();
        var state = _simulator.Start(TradeSide.Buy, 0.01m, options);
        var afterStop = _simulator.OnExit(state, RecoveryExitReason.StopLoss, -1m, options);

        var decision = _simulator.OnExit(
            afterStop.NextState, RecoveryExitReason.TakeProfit, 2m, options);

        Assert.False(decision.ShouldOpenNextPosition);
        Assert.Null(decision.NextSide);
        Assert.Null(decision.NextVolume);
        Assert.Equal(0, decision.RecoveryLevel);
        Assert.Equal(0m, decision.CumulativeLoss);
        Assert.Equal(0.01m, decision.NextState.CurrentVolume);
        Assert.Equal(TradeSide.Buy, decision.NextState.CurrentSide);
        Assert.Equal("RECOVERY_SEQUENCE_RESET", decision.ReasonCode);
    }

    [Fact]
    public void MaximumRecoveryLevelsHaltsSequence()
    {
        var options = Options(maxLevels: 1);
        var state = _simulator.Start(TradeSide.Buy, 0.01m, options);
        var first = _simulator.OnExit(state, RecoveryExitReason.StopLoss, -1m, options);

        var decision = _simulator.OnExit(
            first.NextState, RecoveryExitReason.StopLoss, -1m, options);

        Assert.False(decision.ShouldOpenNextPosition);
        Assert.True(decision.IsHalted);
        Assert.True(decision.NextState.IsHalted);
        Assert.Equal("RECOVERY_MAX_LEVELS", decision.ReasonCode);
    }

    [Fact]
    public void MaximumVolumeHaltsBeforeProposingOversizedPosition()
    {
        var options = Options(maxVolume: 0.015m);
        var state = _simulator.Start(TradeSide.Buy, 0.01m, options);

        var decision = _simulator.OnExit(state, RecoveryExitReason.StopLoss, -1m, options);

        Assert.False(decision.ShouldOpenNextPosition);
        Assert.True(decision.IsHalted);
        Assert.Equal("RECOVERY_MAX_VOLUME", decision.ReasonCode);
    }

    [Fact]
    public void CumulativeLossCeilingHaltsBeforeNextPosition()
    {
        var options = Options(maxLoss: 5m);
        var state = _simulator.Start(TradeSide.Buy, 0.01m, options);

        var decision = _simulator.OnExit(state, RecoveryExitReason.StopLoss, -5m, options);

        Assert.False(decision.ShouldOpenNextPosition);
        Assert.True(decision.IsHalted);
        Assert.Equal("RECOVERY_MAX_CUMULATIVE_LOSS", decision.ReasonCode);
        Assert.Equal(5m, decision.CumulativeLoss);
    }

    [Fact]
    public void BothFeaturesDisabledNeverReenterAfterStop()
    {
        var options = Options(reversal: false, martingale: false);
        var state = _simulator.Start(TradeSide.Buy, 0.01m, options);

        var decision = _simulator.OnExit(state, RecoveryExitReason.StopLoss, -1m, options);

        Assert.False(decision.ShouldOpenNextPosition);
        Assert.Equal("RECOVERY_DISABLED", decision.ReasonCode);
    }

    [Fact]
    public void InvalidOptionsAreRejected()
    {
        var invalid = Options(multiplier: 0.5m);
        Assert.Throws<ArgumentException>(() =>
            _simulator.Start(TradeSide.Buy, 0.01m, invalid));
    }

    [Fact]
    public void InitialVolumeAboveCeilingIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            _simulator.Start(TradeSide.Buy, 0.02m, Options(maxVolume: 0.01m)));
    }
}
