// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;

namespace GoldEngine.Fimathe;

public sealed record ReferenceChannel(decimal Low, decimal High)
{
    public decimal Width => High - Low;
    public decimal Midpoint => Low + (Width / 2m);
    public bool IsValid => Low > 0 && High > Low;
}

/// <summary>
/// Inputs an entry must consider (knowledge base rule E-1). Each flag is supplied
/// by the caller; how they combine into an entry is still pending (E-3).
/// </summary>
/// <param name="PriceInsideNeutralZone">True when price is inside the Zona Neutra (no-trade region, ZN-1).</param>
/// <param name="PriceLevelConditionValidated">Price position versus the CR and its 50%/100% levels is validated.</param>
/// <param name="ClosedCandleBreakoutConfirmed">The breakout is confirmed by a closed candle.</param>
/// <param name="PullbackRequirementSatisfied">The pullback is satisfied, or the setup does not require one.</param>
/// <param name="EntryRuleValidated">The complete entry rule is validated against original material.</param>
public sealed record FimatheContext(
    ReferenceChannel? Channel,
    bool TrendConfirmed,
    bool PriceInsideNeutralZone,
    bool PriceLevelConditionValidated,
    bool ClosedCandleBreakoutConfirmed,
    bool PullbackRequirementSatisfied,
    bool EntryRuleValidated);

public sealed class FimatheAnalyzer
{
    // Deliberately fail-closed: no signal until the exact Fimathe rule set
    // and its chart examples have been validated and implemented.
    public Decision Evaluate(FimatheContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Channel is null || !context.Channel.IsValid)
            return NoTrade("FIMATHE_CHANNEL_UNDEFINED", "No valid Canal de Referência is available.");

        if (!context.TrendConfirmed)
            return NoTrade("FIMATHE_TREND_UNCONFIRMED", "Trend context is not confirmed.");

        if (context.PriceInsideNeutralZone)
            return NoTrade("FIMATHE_NEUTRAL_ZONE", "Price is inside the no-trade Zona Neutra.");

        if (!context.PriceLevelConditionValidated)
            return NoTrade("FIMATHE_LEVEL_CONDITION_MISSING",
                "Price position versus the CR and its 50%/100% levels is not validated.");

        if (!context.ClosedCandleBreakoutConfirmed)
            return NoTrade("FIMATHE_BREAKOUT_NOT_CONFIRMED",
                "The breakout is not confirmed by a closed candle.");

        if (!context.PullbackRequirementSatisfied)
            return NoTrade("FIMATHE_PULLBACK_MISSING", "The required pullback has not occurred.");

        if (!context.EntryRuleValidated)
            return NoTrade("FIMATHE_RULES_UNVALIDATED",
                "Entry rules are not yet fully validated against primary course material.");

        // Even with every input present, how they combine (E-3) is pending.
        return NoTrade("FIMATHE_SIGNAL_ENGINE_PENDING",
            "The exact entry trigger is intentionally not implemented yet.");
    }

    private static Decision NoTrade(string reason, string explanation) =>
        new(DecisionStatus.NoTrade, reason, explanation);
}
