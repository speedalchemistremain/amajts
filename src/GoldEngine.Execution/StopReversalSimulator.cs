using GoldEngine.Core;

namespace GoldEngine.Execution;

public enum RecoveryExitReason
{
    StopLoss,
    TakeProfit
}

/// <summary>
/// Explicitly opt-in, local-only recovery experiment. This type cannot submit orders.
/// </summary>
public sealed record RecoverySequenceOptions(
    bool EnableStopReversal,
    bool EnableMartingale,
    decimal MartingaleMultiplier,
    int MaximumRecoveryLevels,
    decimal MaximumVolume,
    decimal MaximumCumulativeLoss)
{
    public bool IsValid =>
        MartingaleMultiplier >= 1m &&
        MaximumRecoveryLevels >= 0 &&
        MaximumVolume > 0m &&
        MaximumCumulativeLoss > 0m;
}

public sealed record RecoverySequenceState(
    TradeSide OriginalSide,
    TradeSide CurrentSide,
    decimal InitialVolume,
    decimal CurrentVolume,
    int RecoveryLevel,
    decimal CumulativeLoss,
    bool IsHalted = false,
    string? HaltReason = null);

public sealed record RecoveryDecision(
    bool ShouldOpenNextPosition,
    TradeSide? NextSide,
    decimal? NextVolume,
    int RecoveryLevel,
    decimal CumulativeLoss,
    bool IsHalted,
    string ReasonCode,
    string Explanation,
    RecoverySequenceState NextState);

/// <summary>
/// Models stop-triggered direction reversal and optional martingale sizing for
/// historical/backtest experiments only. A stop is not a Fimathe or Costurada signal.
/// </summary>
public sealed class StopReversalSimulator
{
    public RecoverySequenceState Start(
        TradeSide initialSide,
        decimal initialVolume,
        RecoverySequenceOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateOptions(options);

        if (!Enum.IsDefined(initialSide))
            throw new ArgumentOutOfRangeException(nameof(initialSide));

        if (initialVolume <= 0m || initialVolume > options.MaximumVolume)
            throw new ArgumentOutOfRangeException(nameof(initialVolume));

        return new RecoverySequenceState(
            initialSide,
            initialSide,
            initialVolume,
            initialVolume,
            0,
            0m);
    }

    public RecoveryDecision OnExit(
        RecoverySequenceState state,
        RecoveryExitReason exitReason,
        decimal realizedNetPnl,
        RecoverySequenceOptions options)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(options);
        ValidateOptions(options);
        ValidateState(state, options);

        if (state.IsHalted)
            return Blocked(state, "RECOVERY_SEQUENCE_HALTED",
                state.HaltReason ?? "The recovery sequence is halted.");

        if (!Enum.IsDefined(exitReason))
            throw new ArgumentOutOfRangeException(nameof(exitReason));

        if (exitReason == RecoveryExitReason.TakeProfit)
        {
            var reset = state with
            {
                CurrentSide = state.OriginalSide,
                CurrentVolume = state.InitialVolume,
                RecoveryLevel = 0,
                CumulativeLoss = 0m,
                IsHalted = false,
                HaltReason = null
            };

            return new RecoveryDecision(
                false, null, null, reset.RecoveryLevel, reset.CumulativeLoss, false,
                "RECOVERY_SEQUENCE_RESET",
                "Take profit resets the experimental sequence; it does not open a new position.",
                reset);
        }

        var nextCumulativeLoss = state.CumulativeLoss + Math.Max(0m, -realizedNetPnl);
        if (nextCumulativeLoss >= options.MaximumCumulativeLoss)
            return Halt(state, nextCumulativeLoss, "RECOVERY_MAX_CUMULATIVE_LOSS",
                "The configured cumulative-loss ceiling would be reached.");

        if (!options.EnableStopReversal && !options.EnableMartingale)
        {
            var unchanged = state with { CumulativeLoss = nextCumulativeLoss };
            return new RecoveryDecision(
                false, null, null, unchanged.RecoveryLevel, nextCumulativeLoss, false,
                "RECOVERY_DISABLED",
                "Stop reversal and martingale are disabled; no next simulated position is proposed.",
                unchanged);
        }

        var nextLevel = checked(state.RecoveryLevel + 1);
        if (nextLevel > options.MaximumRecoveryLevels)
            return Halt(state, nextCumulativeLoss, "RECOVERY_MAX_LEVELS",
                "The configured maximum recovery level has been reached.");

        var nextSide = options.EnableStopReversal
            ? Opposite(state.CurrentSide)
            : state.CurrentSide;

        decimal nextVolume;
        try
        {
            nextVolume = options.EnableMartingale
                ? state.CurrentVolume * options.MartingaleMultiplier
                : state.CurrentVolume;
        }
        catch (OverflowException)
        {
            return Halt(state, nextCumulativeLoss, "RECOVERY_VOLUME_OVERFLOW",
                "The next simulated volume exceeded the decimal calculation range.");
        }

        if (nextVolume > options.MaximumVolume)
            return Halt(state, nextCumulativeLoss, "RECOVERY_MAX_VOLUME",
                "The next simulated volume would exceed the configured volume ceiling.");

        var nextState = state with
        {
            CurrentSide = nextSide,
            CurrentVolume = nextVolume,
            RecoveryLevel = nextLevel,
            CumulativeLoss = nextCumulativeLoss
        };

        return new RecoveryDecision(
            true,
            nextSide,
            nextVolume,
            nextLevel,
            nextCumulativeLoss,
            false,
            "RECOVERY_NEXT_POSITION",
            "A capped next position is proposed for simulation only.",
            nextState);
    }

    private static void ValidateOptions(RecoverySequenceOptions options)
    {
        if (!options.IsValid)
            throw new ArgumentException("Recovery sequence options are invalid.", nameof(options));
    }

    private static void ValidateState(RecoverySequenceState state, RecoverySequenceOptions options)
    {
        if (!Enum.IsDefined(state.OriginalSide) ||
            !Enum.IsDefined(state.CurrentSide) ||
            state.InitialVolume <= 0m ||
            state.CurrentVolume <= 0m ||
            state.CurrentVolume > options.MaximumVolume ||
            state.RecoveryLevel < 0 ||
            state.CumulativeLoss < 0m)
            throw new ArgumentException("Recovery sequence state is invalid.", nameof(state));
    }

    private static TradeSide Opposite(TradeSide side) =>
        side == TradeSide.Buy ? TradeSide.Sell : TradeSide.Buy;

    private static RecoveryDecision Halt(
        RecoverySequenceState state,
        decimal cumulativeLoss,
        string reasonCode,
        string explanation)
    {
        var halted = state with
        {
            CumulativeLoss = cumulativeLoss,
            IsHalted = true,
            HaltReason = reasonCode
        };

        return new RecoveryDecision(
            false, null, null, halted.RecoveryLevel, cumulativeLoss, true,
            reasonCode, explanation, halted);
    }

    private static RecoveryDecision Blocked(
        RecoverySequenceState state,
        string reasonCode,
        string explanation) =>
        new(false, null, null, state.RecoveryLevel, state.CumulativeLoss, true,
            reasonCode, explanation, state);
}
