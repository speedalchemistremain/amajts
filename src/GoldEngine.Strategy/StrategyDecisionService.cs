// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using System.Text.Json;
using System.Text.Json.Serialization;
using GoldEngine.Core;
using GoldEngine.Costurada;
using GoldEngine.Fimathe;
using GoldEngine.Risk;

namespace GoldEngine.Strategy;

/// <summary>
/// Coordinates the strategy layer and writes an audit record for every completed
/// Fimathe or Costurada decision. A failed audit write prevents a decision from
/// being returned to downstream components.
/// </summary>
public sealed class StrategyDecisionService
{
    private static readonly JsonSerializerOptions AuditJsonOptions = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly string[] FimatheRuleIds =
        ["F-1", "F-2", "ZN-1", "ZN-2", "E-1", "E-2", "E-3"];

    private static readonly string[] CosturadaRuleIds =
        ["C-1", "C-2", "C-3", "C-4", "C-7", "R-1", "R-2"];

    private readonly FimatheAnalyzer _analyzer;
    private readonly IDecisionAuditLog _auditLog;
    private readonly TimeProvider _timeProvider;
    private readonly string _configurationVersion;

    public StrategyDecisionService(
        FimatheAnalyzer analyzer,
        IDecisionAuditLog auditLog,
        TimeProvider timeProvider,
        string configurationVersion)
    {
        ArgumentNullException.ThrowIfNull(analyzer);
        ArgumentNullException.ThrowIfNull(auditLog);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentException.ThrowIfNullOrWhiteSpace(configurationVersion);

        _analyzer = analyzer;
        _auditLog = auditLog;
        _timeProvider = timeProvider;
        _configurationVersion = configurationVersion;
    }

    public Decision Evaluate(FimatheContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var decision = _analyzer.Evaluate(context);
        return Audit("FIMATHE", context, FimatheRuleIds, decision);
    }

    /// <summary>
    /// Final Costurada decision: eligibility AND independent pre-trade risk.
    /// All outcomes are audited. The resulting intent is simulation-only.
    /// </summary>
    public Decision EvaluateCosturada(
        CosturadaEngine engine,
        CosturadaCandidate candidate,
        RiskLimits limits,
        RiskSnapshot snapshot,
        PreTradeRequest risk)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(risk);

        var inputs = new
        {
            EngineSymbol = engine.Symbol,
            EngineStateBeforeEvaluation = engine.State,
            RuleStatus = engine.RuleStatus,
            RecordedStops = engine.RecordedStops,
            Candidate = candidate,
            Limits = limits,
            Snapshot = snapshot,
            RiskRequest = risk
        };

        var costurada = engine.Evaluate(candidate);
        if (!costurada.IsEligible)
        {
            return Audit("COSTURADA", inputs, CosturadaRuleIds,
                new Decision(DecisionStatus.NoTrade, costurada.ReasonCode, costurada.Explanation));
        }

        if (risk.Side != costurada.EligibleSide || risk.Spec.Symbol != engine.Symbol)
        {
            return Audit("COSTURADA", inputs, CosturadaRuleIds,
                new Decision(DecisionStatus.NoTrade, "COSTURADA_RISK_REQUEST_MISMATCH",
                    "The risk request does not match the eligible Costurada side or symbol."));
        }

        var gate = PreTradeRisk.Evaluate(limits, snapshot, risk);
        if (!gate.Approved)
        {
            return Audit("COSTURADA", inputs, CosturadaRuleIds,
                new Decision(DecisionStatus.NoTrade, gate.ReasonCode, gate.Explanation));
        }

        var intent = new TradeIntent(
            engine.Symbol,
            risk.Side,
            risk.Entry,
            risk.Stop,
            null,
            gate.Volume,
            _timeProvider.GetUtcNow(),
            "COSTURADA",
            "Costurada setup qualified and risk approved (simulation only).");

        return Audit("COSTURADA", inputs, CosturadaRuleIds,
            new Decision(DecisionStatus.Approved, "COSTURADA_RISK_APPROVED",
                intent.Explanation, intent));
    }

    private Decision Audit(
        string operation,
        object inputs,
        IReadOnlyList<string> ruleIds,
        Decision decision)
    {
        var record = new DecisionAuditRecord(
            _timeProvider.GetUtcNow(),
            operation,
            JsonSerializer.Serialize(inputs, AuditJsonOptions),
            ruleIds,
            decision.ReasonCode,
            decision.Status,
            _configurationVersion);

        _auditLog.Append(record);
        return decision;
    }
}
