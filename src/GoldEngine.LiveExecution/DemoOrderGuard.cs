// 📡 free trading signals — daily picks: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;

namespace GoldEngine.LiveExecution;

public enum AccountMode
{
    Unknown,
    Demo,
    Contest,
    Real
}

/// <summary>What the terminal reports about the logged-in account. No login, name or server.</summary>
public sealed record DemoAccountState(AccountMode Mode, string Currency, decimal Balance, decimal Equity);

/// <summary>
/// Today's closed result (since 00:00 UTC, costs included) and the current open result
/// of this engine's positions, in the account currency, plus how many are open.
/// </summary>
public sealed record DemoRiskState(decimal RealizedToday, decimal Floating, int OpenPositions);

/// <summary>
/// Hard limits chosen by the user. Every order is checked against them; nothing in the
/// engine raises them.
/// </summary>
public sealed record DemoOrderLimits(
    decimal MaxVolume,
    int MaxOpenPositions,
    decimal MaxDailyLoss,
    int DeviationPoints,
    long MagicNumber)
{
    public const int MaxDeviationPoints = 1000;

    /// <remarks>The open-position and daily-loss limits apply per symbol and magic number, not to the whole account.</remarks>
    public bool IsValid =>
        MaxVolume > 0m && MaxOpenPositions >= 1 && MaxDailyLoss > 0m &&
        DeviationPoints is >= 0 and <= MaxDeviationPoints && MagicNumber > 0;
}

/// <summary>
/// Pre-send checks for an order on the demo account. Returns null when the intent may
/// be sent, otherwise the reason it must not be. The worker checks the account mode
/// again, independently, before every order.
/// </summary>
public static class DemoOrderGuard
{
    public static string? Check(
        TradeIntent intent,
        InstrumentSpecification specification,
        DemoAccountState account,
        DemoRiskState risk,
        DemoOrderLimits limits,
        bool killSwitchActive)
    {
        ArgumentNullException.ThrowIfNull(intent);
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(account);
        ArgumentNullException.ThrowIfNull(risk);
        ArgumentNullException.ThrowIfNull(limits);

        if (killSwitchActive)
            return "The kill switch is active; no orders are sent.";
        if (!limits.IsValid)
            return "Demo order limits are invalid.";
        if (!specification.IsValid)
            return "The instrument specification is invalid.";
        if (account.Mode != AccountMode.Demo)
            return $"Orders are allowed only on a demo account; this is a {account.Mode} account.";
        if (!string.Equals(account.Currency, specification.AccountCurrency, StringComparison.Ordinal))
            return "Account currency does not match the instrument specification.";

        return CheckIntent(intent, specification, limits) ?? CheckRisk(intent, specification, risk, limits);
    }

    private static string? CheckIntent(TradeIntent intent, InstrumentSpecification spec, DemoOrderLimits limits)
    {
        if (!string.Equals(intent.Symbol, spec.Symbol, StringComparison.Ordinal))
            return "Intent symbol does not match the instrument specification.";
        if (!Enum.IsDefined(intent.Side))
            return "Intent side is invalid.";
        if (!spec.IsTradableVolume(intent.Volume))
            return "Intent volume is not on the broker volume grid.";
        if (intent.Volume > limits.MaxVolume)
            return "Intent volume is above the volume limit.";
        if (intent.EntryPrice <= 0m || intent.StopPrice <= 0m)
            return "Intent needs a positive entry and stop price.";
        if (intent.EntryPrice % spec.TickSize != 0m || intent.StopPrice % spec.TickSize != 0m ||
            (intent.TargetPrice is { } t && t % spec.TickSize != 0m))
            return "Intent prices must be on the broker tick grid.";

        var isBuy = intent.Side == TradeSide.Buy;
        if (isBuy ? intent.StopPrice >= intent.EntryPrice : intent.StopPrice <= intent.EntryPrice)
            return "Intent stop must be on the losing side of the entry.";
        if (spec.StopsLevelDistance is { } minimum && Math.Abs(intent.EntryPrice - intent.StopPrice) < minimum)
            return "Intent stop is inside the broker stops level.";
        if (intent.TargetPrice is { } target && (isBuy ? target <= intent.EntryPrice : target >= intent.EntryPrice))
            return "Intent target must be on the profitable side of the entry.";
        return null;
    }

    private static string? CheckRisk(
        TradeIntent intent,
        InstrumentSpecification spec,
        DemoRiskState risk,
        DemoOrderLimits limits)
    {
        if (risk.OpenPositions >= limits.MaxOpenPositions)
            return "The open positions limit is reached.";

        // Worst case for today: closed result, open losses (open profit gives no extra room)
        // and this trade stopped out at its requested stop after filling the full allowed
        // slippage away from the intent's entry. The live spread is not known here.
        var point = spec.Point is { } p && p > 0m ? p : spec.TickSize;
        var distance = Math.Abs(intent.EntryPrice - intent.StopPrice) + limits.DeviationPoints * point;
        var stopLoss = distance / spec.TickSize * spec.LossTickValue * intent.Volume;
        var worstCase = risk.RealizedToday + Math.Min(risk.Floating, 0m) - stopLoss;
        return worstCase < -limits.MaxDailyLoss
            ? "This order could take today's result past the daily loss limit."
            : null;
    }
}
