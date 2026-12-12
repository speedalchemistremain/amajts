// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;

namespace GoldEngine.Costurada;

public enum CosturadaState
{
    Idle,
    AwaitingQualifiedOppositeSetup,

    /// <summary>
    /// A second stop arrived while a setup was pending. The rule for this case
    /// is not confirmed (knowledge base C-7), so the engine blocks until Reset.
    /// </summary>
    Blocked
}

/// <summary>
/// Owner's confirmation status of the Costurada rule set (knowledge base C-3f).
/// Set to <see cref="ConfirmedByOwner"/> only after every Costurada rule has a
/// written definition, chart examples and owner approval.
/// </summary>
public enum CosturadaRuleStatus
{
    Pending,
    ConfirmedByOwner
}

/// <summary>Auditable record of a stop hit (knowledge base C-3a).</summary>
public sealed record StopEvent(
    string Symbol,
    TradeSide StoppedSide,
    decimal StopPrice,
    DateTimeOffset Time);

/// <param name="CandleCloseTime">Close time of the confirming candle (recorded for audit, C-5).</param>
/// <param name="ClosedCandleConfirmed">The confirming candle is closed (C-3b).</param>
/// <param name="NeutralZoneBreakoutConfirmed">That candle validly broke the Zona Neutra (C-3c).</param>
/// <param name="OppositeFimatheDecision">The Fimathe decision for the opposite setup (C-3d).</param>
public sealed record CosturadaCandidate(
    string Symbol,
    TradeSide ProposedSide,
    DateTimeOffset CandleCloseTime,
    bool ClosedCandleConfirmed,
    bool NeutralZoneBreakoutConfirmed,
    Decision OppositeFimatheDecision);

public sealed record CosturadaEvaluation(
    bool IsEligible,
    string ReasonCode,
    string Explanation,
    TradeSide? EligibleSide = null,
    StopEvent? Stop = null);

/// <summary>
/// Validates a possible Costurada setup after a stopped position.
/// A stop hit never creates or submits an opposite trade. Eligibility is a
/// signal only; risk validation happens downstream (C-3e).
/// One engine instance per symbol. Not thread-safe.
/// </summary>
public sealed class CosturadaEngine
{
    private readonly CosturadaRuleStatus _ruleStatus;
    private readonly List<StopEvent> _stops = [];

    public CosturadaEngine(string symbol, CosturadaRuleStatus ruleStatus = CosturadaRuleStatus.Pending)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        Symbol = symbol;
        _ruleStatus = ruleStatus;
    }

    public string Symbol { get; }

    public CosturadaRuleStatus RuleStatus => _ruleStatus;

    public CosturadaState State { get; private set; } = CosturadaState.Idle;

    /// <summary>Stops recorded since the last Idle state, oldest first.</summary>
    public IReadOnlyList<StopEvent> RecordedStops => _stops;

    public void OnStopHit(StopEvent stop)
    {
        ArgumentNullException.ThrowIfNull(stop);
        if (!string.Equals(stop.Symbol, Symbol, StringComparison.Ordinal))
            throw new ArgumentException($"Stop for {stop.Symbol} sent to the {Symbol} engine.", nameof(stop));
        if (stop.StopPrice <= 0 || stop.Time == default || !Enum.IsDefined(stop.StoppedSide))
            throw new ArgumentOutOfRangeException(nameof(stop), "Stop event is incomplete.");

        _stops.Add(stop);
        State = State == CosturadaState.Idle
            ? CosturadaState.AwaitingQualifiedOppositeSetup
            : CosturadaState.Blocked; // never overwrite a pending stop
    }

    /// <summary>Clears all pending state. Call explicitly (for example at a session boundary).</summary>
    public void Reset()
    {
        _stops.Clear();
        State = CosturadaState.Idle;
    }

    public CosturadaEvaluation Evaluate(CosturadaCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(candidate.OppositeFimatheDecision);

        if (!string.Equals(candidate.Symbol, Symbol, StringComparison.Ordinal))
            return Reject("COSTURADA_SYMBOL_MISMATCH", "The candidate belongs to another symbol.");

        if (State == CosturadaState.Idle)
            return Reject("COSTURADA_NO_PRIOR_STOP", "There is no stopped position awaiting a Costurada setup.");

        if (State == CosturadaState.Blocked)
            return Reject("COSTURADA_SECOND_STOP_UNRESOLVED",
                "A second stop arrived while a setup was pending. The rule for this case is not confirmed.");

        var stop = _stops[^1];
        var expectedSide = stop.StoppedSide == TradeSide.Buy ? TradeSide.Sell : TradeSide.Buy;

        if (candidate.ProposedSide != expectedSide)
            return Reject("COSTURADA_WRONG_DIRECTION", "The candidate is not opposite to the stopped position.", stop);

        if (!candidate.ClosedCandleConfirmed)
            return Reject("COSTURADA_CANDLE_NOT_CLOSED", "The confirming candle is not closed.", stop);

        if (!candidate.NeutralZoneBreakoutConfirmed)
            return Reject("COSTURADA_ZN_NOT_BROKEN", "No valid Zona Neutra breakout is confirmed.", stop);

        var fimathe = candidate.OppositeFimatheDecision;
        if (fimathe.Status != DecisionStatus.Approved || fimathe.Intent?.Side != expectedSide)
            return Reject("COSTURADA_FIMATHE_NOT_APPROVED",
                "No approved opposite-side Fimathe setup.", stop);

        if (_ruleStatus != CosturadaRuleStatus.ConfirmedByOwner)
            return Reject("COSTURADA_RULES_PENDING",
                "The Costurada rule set is not confirmed by the owner. Failing closed.", stop);

        Reset();
        return new(true, "COSTURADA_SETUP_QUALIFIED",
            "The opposite setup passed every gate. This is only an eligible signal, not an order; risk must still approve it.",
            expectedSide, stop);
    }

    private static CosturadaEvaluation Reject(string reason, string explanation, StopEvent? stop = null) =>
        new(false, reason, explanation, null, stop);
}
