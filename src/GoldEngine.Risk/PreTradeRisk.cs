// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;

namespace GoldEngine.Risk;

public sealed record PreTradeRequest(
    InstrumentSpecification Spec,
    TradeSide Side,
    decimal Entry,
    decimal Stop,
    decimal RiskBudgetPerTrade,
    decimal EstimatedCostsPerLot = 0m);

public sealed record PreTradeResult(
    bool Approved,
    decimal Volume,
    decimal EstimatedLoss,
    decimal RemainingDailyRoom,
    string ReasonCode,
    string Explanation);

/// <summary>
/// Single pre-trade gate: account limits, then sizing, then the worst-case
/// loss of the new trade against the room left in the day. Any failure rejects.
/// Size is never increased to recover losses and never reduced to squeeze in.
/// </summary>
public static class PreTradeRisk
{
    public static PreTradeResult Evaluate(
        RiskLimits limits, RiskSnapshot snapshot, PreTradeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var guard = RiskGuard.Evaluate(limits, snapshot);
        var room = RiskGuard.RemainingDailyRoom(limits, snapshot);
        if (!guard.Approved)
            return Reject(room, guard.ReasonCode, guard.Explanation);

        var sizing = PositionSizer.Calculate(
            request.Spec, request.Side, request.Entry, request.Stop,
            request.RiskBudgetPerTrade, request.EstimatedCostsPerLot);

        if (!sizing.CanTrade)
            return Reject(room, sizing.ReasonCode, "Position sizing rejected the trade.");

        if (sizing.EstimatedLoss > room)
            return Reject(room, "RISK_DAILY_ROOM_INSUFFICIENT",
                $"Worst-case loss {sizing.EstimatedLoss} exceeds the {room} left before the daily loss ceiling.");

        return new(true, sizing.Volume, sizing.EstimatedLoss, room, sizing.ReasonCode,
            "Risk gates passed and worst-case loss fits the remaining daily room.");
    }

    private static PreTradeResult Reject(decimal room, string reason, string explanation) =>
        new(false, 0m, 0m, room, reason, explanation);
}
