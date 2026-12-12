// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;

namespace GoldEngine.Risk;

public sealed record SizingResult(bool CanTrade, decimal Volume, decimal EstimatedLoss, string ReasonCode);

/// <summary>
/// Fixed-risk position sizing. Volume is always rounded down, so the
/// estimated loss never exceeds the risk budget. No loss-recovery sizing.
/// </summary>
public static class PositionSizer
{
    public static SizingResult Calculate(
        InstrumentSpecification spec,
        TradeSide side,
        decimal entry,
        decimal stop,
        decimal riskBudget,
        decimal estimatedCostsPerLot = 0m)
    {
        ArgumentNullException.ThrowIfNull(spec);

        if (!spec.IsValid || !Enum.IsDefined(side) || entry <= 0 || stop <= 0 ||
            riskBudget <= 0 || estimatedCostsPerLot < 0)
            return Reject("INVALID_INPUT");

        if (entry % spec.TickSize != 0 || stop % spec.TickSize != 0)
            return Reject("PRICE_NOT_ON_TICK");

        // The stop must sit on the losing side of the entry. Equal prices are rejected too.
        var stopOnLosingSide = side == TradeSide.Buy ? stop < entry : stop > entry;
        if (!stopOnLosingSide)
            return Reject("STOP_WRONG_SIDE");

        var distance = Math.Abs(entry - stop);

        // Broker minimum distance. Simulation treats the entry as the current price.
        // A stops level of 0 means no fixed minimum; the one-tick floor above still applies.
        if (spec.StopsLevelDistance is { } minimum && distance < minimum)
            return Reject("STOP_INSIDE_STOPS_LEVEL");

        var ticks = distance / spec.TickSize;
        var lossPerLot = ticks * spec.LossTickValue + estimatedCostsPerLot;

        var rawVolume = riskBudget / lossPerLot;
        var volume = spec.FloorToVolumeStep(rawVolume);
        var reason = "RISK_BUDGET_OK";

        // Capping only lowers risk, so it never breaks the budget.
        if (spec.MaximumVolume is { } maximum && volume > maximum)
        {
            volume = spec.FloorToVolumeStep(maximum);
            reason = "VOLUME_CAPPED_AT_MAXIMUM";
        }

        if (volume < spec.MinimumVolume)
            return Reject("MIN_VOLUME_EXCEEDS_RISK_BUDGET");

        return new(true, volume, volume * lossPerLot, reason);
    }

    private static SizingResult Reject(string reasonCode) => new(false, 0m, 0m, reasonCode);
}
