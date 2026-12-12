using GoldEngine.Core;

namespace GoldEngine.PositionManager;

public enum PositionExitReason
{
    StopLoss,
    TakeProfit
}

public sealed record PositionExit(
    string Symbol,
    TradeSide Side,
    PositionExitReason Reason,
    decimal FillPrice,
    DateTimeOffset Time);

public sealed record PositionState(
    string Symbol,
    TradeSide Side,
    decimal EntryPrice,
    decimal StopPrice,
    decimal Volume,
    DateTimeOffset OpenedAt,
    bool IsOpen,
    decimal? TargetPrice = null);

public static class PositionRules
{
    /// <summary>
    /// Evaluates a stop only for an open position and only after its entry candle.
    /// </summary>
    public static bool IsStopHit(PositionState position, Candle candle)
    {
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(candle);

        if (!position.IsOpen || candle.Time <= position.OpenedAt || !candle.IsValid)
            return false;

        return IsStopTouched(position, candle);
    }

    /// <summary>
    /// Evaluates exits from a candle strictly after the entry candle.
    /// If both stop and target are touched in one candle, stop wins (conservative).
    /// A gap through a stop is filled at the candle open, not at the stop price.
    /// </summary>
    public static PositionExit? EvaluateExit(PositionState position, Candle candle)
    {
        ArgumentNullException.ThrowIfNull(position);
        ArgumentNullException.ThrowIfNull(candle);

        if (!position.IsOpen || candle.Time <= position.OpenedAt)
            return null;

        if (!candle.IsValid)
            throw new ArgumentException("Cannot evaluate exits on an invalid candle.", nameof(candle));

        if (IsStopTouched(position, candle))
        {
            var stopFill = position.Side == TradeSide.Buy
                ? candle.Open <= position.StopPrice ? candle.Open : position.StopPrice
                : candle.Open >= position.StopPrice ? candle.Open : position.StopPrice;

            return new PositionExit(
                position.Symbol,
                position.Side,
                PositionExitReason.StopLoss,
                stopFill,
                candle.Time);
        }

        if (position.TargetPrice is { } target && IsTargetTouched(position, candle, target))
        {
            return new PositionExit(
                position.Symbol,
                position.Side,
                PositionExitReason.TakeProfit,
                target,
                candle.Time);
        }

        return null;
    }

    /// <summary>
    /// Evaluates exits using an explicit executable quote snapshot. Long positions
    /// close against Bid; short positions close against Ask. This avoids inferring
    /// intrabar order from OHLC, but only detects levels reached at the supplied
    /// quote timestamp.
    /// </summary>
    public static PositionExit? EvaluateQuoteExit(
        PositionState position,
        decimal bid,
        decimal ask,
        DateTimeOffset quoteTime)
    {
        ArgumentNullException.ThrowIfNull(position);

        if (!position.IsOpen || quoteTime <= position.OpenedAt)
            return null;
        if (bid <= 0m || ask <= 0m || ask < bid)
            throw new ArgumentOutOfRangeException(nameof(bid), "Quote requires positive Bid and Ask with Ask >= Bid.");

        var executableExitPrice = position.Side == TradeSide.Buy ? bid : ask;
        var stopTouched = position.Side == TradeSide.Buy
            ? executableExitPrice <= position.StopPrice
            : executableExitPrice >= position.StopPrice;

        if (stopTouched)
            return new PositionExit(position.Symbol, position.Side, PositionExitReason.StopLoss,
                executableExitPrice, quoteTime);

        if (position.TargetPrice is { } target)
        {
            var targetTouched = position.Side == TradeSide.Buy
                ? executableExitPrice >= target
                : executableExitPrice <= target;
            if (targetTouched)
                return new PositionExit(position.Symbol, position.Side, PositionExitReason.TakeProfit,
                    executableExitPrice, quoteTime);
        }

        return null;
    }

    private static bool IsStopTouched(PositionState position, Candle candle) =>
        position.Side == TradeSide.Buy
            ? candle.Low <= position.StopPrice
            : candle.High >= position.StopPrice;

    private static bool IsTargetTouched(PositionState position, Candle candle, decimal target) =>
        position.Side == TradeSide.Buy
            ? candle.High >= target
            : candle.Low <= target;
}
