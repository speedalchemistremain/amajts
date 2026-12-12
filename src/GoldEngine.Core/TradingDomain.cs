// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
namespace GoldEngine.Core;

public enum TradeSide { Buy, Sell }
public enum DecisionStatus { NoTrade, Candidate, Rejected, Approved }
public enum ExecutionMode { Research, Backtest, Paper }

public sealed record Candle(
    DateTimeOffset Time,
    decimal Open,
    decimal High,
    decimal Low,
    decimal Close,
    decimal Volume)
{
    public bool IsValid =>
        Low > 0m &&
        High >= Low &&
        High >= Open && High >= Close &&
        Low <= Open && Low <= Close &&
        Volume >= 0m;
}

/// <summary>
/// Broker symbol specification. Every value must be read from the connected
/// broker (MT5 symbol properties); none may be assumed or hardcoded.
/// </summary>
/// <param name="TickValue">Tick value per lot in account currency (MT5 SYMBOL_TRADE_TICK_VALUE).</param>
/// <param name="StopsLevelPoints">Minimum stop distance in points (SYMBOL_TRADE_STOPS_LEVEL). Needs <paramref name="Point"/>.</param>
/// <param name="AccountCurrency">Account deposit currency. Required, no default.</param>
/// <param name="TickValueLoss">Tick value for a losing position (SYMBOL_TRADE_TICK_VALUE_LOSS). Preferred for sizing.</param>
/// <param name="MaximumVolume">Maximum volume per deal (SYMBOL_VOLUME_MAX).</param>
/// <param name="Point">Point size in price units (SYMBOL_POINT).</param>
public sealed record InstrumentSpecification(
    string Symbol,
    decimal ContractSize,
    decimal TickSize,
    decimal TickValue,
    decimal MinimumVolume,
    decimal VolumeStep,
    decimal? StopsLevelPoints = null,
    string? AccountCurrency = null,
    decimal? TickValueLoss = null,
    decimal? MaximumVolume = null,
    decimal? Point = null)
{
    /// <summary>
    /// Tick value for losing price moves and trading costs; falls back to
    /// <see cref="TickValue"/> when the broker reports no separate loss value.
    /// </summary>
    public decimal LossTickValue => TickValueLoss ?? TickValue;

    /// <summary>
    /// Broker volume grid: at least <see cref="MinimumVolume"/>, at most
    /// <see cref="MaximumVolume"/> when known, and a whole number of
    /// <see cref="VolumeStep"/>s above the minimum (min + k * step).
    /// Always false for a non-positive step; callers should check <see cref="IsValid"/> first.
    /// </summary>
    public bool IsTradableVolume(decimal volume) =>
        VolumeStep > 0m &&
        volume >= MinimumVolume &&
        (volume - MinimumVolume) % VolumeStep == 0m &&
        (MaximumVolume is not { } maximum || volume <= maximum);

    /// <summary>
    /// Largest volume on the broker grid (min + k * step) that does not exceed
    /// <paramref name="volume"/>, ignoring the maximum. Returns 0 below the minimum
    /// or for a non-positive step; callers should check <see cref="IsValid"/> first.
    /// </summary>
    public decimal FloorToVolumeStep(decimal volume) =>
        VolumeStep <= 0m || volume < MinimumVolume
            ? 0m
            : MinimumVolume + decimal.Floor((volume - MinimumVolume) / VolumeStep) * VolumeStep;

    /// <summary>Broker minimum stop distance in price units, or null if unknown.</summary>
    public decimal? StopsLevelDistance =>
        StopsLevelPoints is { } points && Point is { } point ? points * point : null;

    public bool IsValid =>
        !string.IsNullOrWhiteSpace(Symbol) &&
        !string.IsNullOrWhiteSpace(AccountCurrency) &&
        ContractSize > 0 && TickSize > 0 && TickValue > 0 &&
        MinimumVolume > 0 && VolumeStep > 0 &&
        TickValueLoss is null or > 0 &&
        Point is null or > 0 &&
        StopsLevelPoints is null or >= 0 &&
        (StopsLevelPoints is null or 0 || Point is not null) &&
        (MaximumVolume is null || MaximumVolume >= MinimumVolume);
}

public sealed record TradeIntent(
    string Symbol,
    TradeSide Side,
    decimal EntryPrice,
    decimal StopPrice,
    decimal? TargetPrice,
    decimal Volume,
    DateTimeOffset CreatedAt,
    string StrategyRule,
    string Explanation);

public sealed record Decision(
    DecisionStatus Status,
    string ReasonCode,
    string Explanation,
    TradeIntent? Intent = null);
