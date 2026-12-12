namespace GoldEngine.Risk;

public sealed record RiskLimits(
    decimal MaximumDailyLoss,
    int MaximumOpenPositions,
    int MaximumConsecutiveLosses);

/// <param name="RealizedDailyPnl">Realized P/L of the day, gross of trading costs.</param>
/// <param name="UnrealizedPnl">Current unrealized P/L of open positions.</param>
/// <param name="DailyTradingCosts">Commissions, fees and swap paid today (non-negative).</param>
/// <param name="OpenRiskToStops">Extra loss open positions would add if every stop is hit
/// from current prices (non-negative). Zero when no positions are open.</param>
/// <param name="KillSwitchEngaged">Simulation kill switch: blocks all new intents.</param>
public sealed record RiskSnapshot(
    decimal RealizedDailyPnl,
    decimal UnrealizedPnl,
    int ConsecutiveLosses,
    int OpenPositions,
    decimal DailyTradingCosts = 0m,
    decimal OpenRiskToStops = 0m,
    bool KillSwitchEngaged = false)
{
    /// <summary>Daily P/L now: realized + unrealized - costs.</summary>
    public decimal CurrentDailyPnl => RealizedDailyPnl + UnrealizedPnl - DailyTradingCosts;

    /// <summary>Daily P/L if every open stop is hit.</summary>
    public decimal WorstCaseDailyPnl => CurrentDailyPnl - OpenRiskToStops;
}

public sealed record RiskCheck(bool Approved, string ReasonCode, string Explanation);

public static class RiskGuard
{
    public static RiskCheck Evaluate(RiskLimits limits, RiskSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(snapshot);

        if (snapshot.KillSwitchEngaged)
            return new(false, "RISK_KILL_SWITCH",
                "The simulation kill switch is engaged. No new intents are accepted.");

        if (limits.MaximumDailyLoss <= 0 ||
            limits.MaximumOpenPositions < 1 ||
            limits.MaximumConsecutiveLosses < 1 ||
            snapshot.ConsecutiveLosses < 0 ||
            snapshot.OpenPositions < 0 ||
            snapshot.DailyTradingCosts < 0 ||
            snapshot.OpenRiskToStops < 0)
            return new(false, "RISK_CONFIGURATION_INVALID",
                "Risk limits or account snapshot contain invalid values.");

        if (snapshot.CurrentDailyPnl <= -limits.MaximumDailyLoss)
            return new(false, "RISK_DAILY_LOSS_LIMIT",
                "Realized plus unrealized daily P/L, net of costs, has reached the configured loss ceiling.");

        if (snapshot.ConsecutiveLosses >= limits.MaximumConsecutiveLosses)
            return new(false, "RISK_CONSECUTIVE_LOSS_LIMIT",
                "The configured consecutive-loss limit has been reached.");

        if (snapshot.OpenPositions >= limits.MaximumOpenPositions)
            return new(false, "RISK_MAX_OPEN_POSITIONS",
                "The maximum number of simultaneous positions has been reached.");

        return new(true, "RISK_CHECK_PASSED", "All configured pre-trade risk gates passed.");
    }

    /// <summary>
    /// Loss still allowed today if every open stop is hit. Never negative.
    /// </summary>
    public static decimal RemainingDailyRoom(RiskLimits limits, RiskSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(snapshot);
        return Math.Max(0m, limits.MaximumDailyLoss + snapshot.WorstCaseDailyPnl);
    }
}
