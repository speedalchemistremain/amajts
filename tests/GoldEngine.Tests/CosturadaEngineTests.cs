// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.Costurada;
using GoldEngine.Fimathe;
using GoldEngine.Risk;
using GoldEngine.Strategy;
using static GoldEngine.Tests.TestData;

namespace GoldEngine.Tests;

public sealed class CosturadaEngineTests
{
    private const string Sym = "TEST.SYM";

    internal static StopEvent Stop(TradeSide side = TradeSide.Buy, decimal price = 99m, DateTimeOffset? time = null) =>
        new(Sym, side, price, time ?? T0);

    /// <summary>Fake approved Fimathe decision. The real analyzer never approves yet.</summary>
    internal static Decision ApprovedFimathe(TradeSide side) =>
        new(DecisionStatus.Approved, "TEST_APPROVED", "Test-only approval.", Intent(side));

    internal static CosturadaCandidate Candidate(
        TradeSide side,
        bool closed = true,
        bool znBroken = true,
        bool fimatheApproved = true,
        string symbol = Sym) =>
        new(symbol, side, T0.AddMinutes(15), closed, znBroken,
            fimatheApproved
                ? ApprovedFimathe(side)
                : new Decision(DecisionStatus.NoTrade, "FIMATHE_SIGNAL_ENGINE_PENDING", "Pending."));

    private static CosturadaEngine Confirmed() => new(Sym, CosturadaRuleStatus.ConfirmedByOwner);

    [Fact]
    public void NewEngineIsIdleAndPendingByDefault()
    {
        var engine = new CosturadaEngine(Sym);
        engine.OnStopHit(Stop());

        Assert.Equal("COSTURADA_RULES_PENDING", engine.Evaluate(Candidate(TradeSide.Sell)).ReasonCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void EngineNeedsSymbol(string? symbol)
    {
        Assert.ThrowsAny<ArgumentException>(() => new CosturadaEngine(symbol!));
    }

    [Fact]
    public void StopIsRecordedWithSymbolSidePriceAndTime()
    {
        var engine = Confirmed();
        var stop = Stop(TradeSide.Sell, 101.5m);
        engine.OnStopHit(stop);

        Assert.Equal([stop], engine.RecordedStops);
        Assert.Equal(stop, engine.Evaluate(Candidate(TradeSide.Buy)).Stop);
    }

    [Fact]
    public void StopForAnotherSymbolThrows()
    {
        var engine = Confirmed();
        Assert.Throws<ArgumentException>(() => engine.OnStopHit(Stop() with { Symbol = "OTHER" }));
        Assert.Equal(CosturadaState.Idle, engine.State);
    }

    public static TheoryData<StopEvent> IncompleteStops() => new()
    {
        Stop(price: 0m),
        Stop(price: -1m),
        Stop() with { Time = default },
        Stop() with { StoppedSide = (TradeSide)9 },
    };

    [Theory]
    [MemberData(nameof(IncompleteStops))]
    public void IncompleteStopThrows(StopEvent stop)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Confirmed().OnStopHit(stop));
    }

    [Fact]
    public void SecondStopBlocksInsteadOfOverwriting()
    {
        var engine = Confirmed();
        var first = Stop(TradeSide.Buy, 99m, T0);
        var second = Stop(TradeSide.Sell, 101m, T0.AddHours(1));
        engine.OnStopHit(first);
        engine.OnStopHit(second);

        Assert.Equal(CosturadaState.Blocked, engine.State);
        Assert.Equal([first, second], engine.RecordedStops);

        foreach (var side in new[] { TradeSide.Buy, TradeSide.Sell })
            Assert.Equal("COSTURADA_SECOND_STOP_UNRESOLVED", engine.Evaluate(Candidate(side)).ReasonCode);
    }

    [Fact]
    public void ResetClearsBlockedState()
    {
        var engine = Confirmed();
        engine.OnStopHit(Stop());
        engine.OnStopHit(Stop());
        engine.Reset();

        Assert.Equal(CosturadaState.Idle, engine.State);
        Assert.Empty(engine.RecordedStops);
        Assert.Equal("COSTURADA_NO_PRIOR_STOP", engine.Evaluate(Candidate(TradeSide.Sell)).ReasonCode);
    }

    [Fact]
    public void NoPriorStopIsRejected()
    {
        Assert.Equal("COSTURADA_NO_PRIOR_STOP", Confirmed().Evaluate(Candidate(TradeSide.Sell)).ReasonCode);
    }

    [Fact]
    public void OtherSymbolCandidateIsRejected()
    {
        var engine = Confirmed();
        engine.OnStopHit(Stop());
        Assert.Equal("COSTURADA_SYMBOL_MISMATCH",
            engine.Evaluate(Candidate(TradeSide.Sell, symbol: "OTHER")).ReasonCode);
    }

    [Theory]
    [InlineData(TradeSide.Buy)]
    [InlineData(TradeSide.Sell)]
    public void SameDirectionAsStopIsRejected(TradeSide stopped)
    {
        var engine = Confirmed();
        engine.OnStopHit(Stop(stopped));
        Assert.Equal("COSTURADA_WRONG_DIRECTION", engine.Evaluate(Candidate(stopped)).ReasonCode);
    }

    [Fact]
    public void CandleCloseAndZoneBreakoutAreSeparateGates()
    {
        var engine = Confirmed();
        engine.OnStopHit(Stop());

        Assert.Equal("COSTURADA_CANDLE_NOT_CLOSED",
            engine.Evaluate(Candidate(TradeSide.Sell, closed: false)).ReasonCode);
        Assert.Equal("COSTURADA_ZN_NOT_BROKEN",
            engine.Evaluate(Candidate(TradeSide.Sell, znBroken: false)).ReasonCode);
    }

    [Fact]
    public void FimatheApprovalForWrongSideIsRejected()
    {
        var engine = Confirmed();
        engine.OnStopHit(Stop(TradeSide.Buy));
        var candidate = Candidate(TradeSide.Sell) with { OppositeFimatheDecision = ApprovedFimathe(TradeSide.Buy) };

        Assert.Equal("COSTURADA_FIMATHE_NOT_APPROVED", engine.Evaluate(candidate).ReasonCode);
    }

    [Fact]
    public void RealFimatheAnalyzerNeverLetsCosturadaThrough()
    {
        var engine = Confirmed();
        engine.OnStopHit(Stop());
        var everythingTrue = new FimatheContext(new ReferenceChannel(2000m, 2010m),
            true, false, true, true, true, true);
        var realDecision = new FimatheAnalyzer().Evaluate(everythingTrue);

        var result = engine.Evaluate(Candidate(TradeSide.Sell) with { OppositeFimatheDecision = realDecision });

        Assert.False(result.IsEligible);
        Assert.Equal("COSTURADA_FIMATHE_NOT_APPROVED", result.ReasonCode);
    }

    public static TheoryData<bool, bool, bool> GateCombinations()
    {
        var data = new TheoryData<bool, bool, bool>();
        for (var i = 0; i < 7; i++)
            data.Add((i & 1) != 0, (i & 2) != 0, (i & 4) != 0);
        return data;
    }

    [Theory]
    [MemberData(nameof(GateCombinations))]
    public void AnyMissingConditionMeansNotEligible(bool closed, bool znBroken, bool fimathe)
    {
        var engine = Confirmed();
        engine.OnStopHit(Stop());
        Assert.False(engine.Evaluate(Candidate(TradeSide.Sell, closed, znBroken, fimathe)).IsEligible);
    }

    [Fact]
    public void RejectedCandidateKeepsEngineAwaiting()
    {
        var engine = Confirmed();
        engine.OnStopHit(Stop());
        engine.Evaluate(Candidate(TradeSide.Sell, closed: false));

        Assert.Equal(CosturadaState.AwaitingQualifiedOppositeSetup, engine.State);
        Assert.True(engine.Evaluate(Candidate(TradeSide.Sell)).IsEligible);
    }

    [Fact]
    public void QualifiedSetupIsConsumedOnce()
    {
        var engine = Confirmed();
        engine.OnStopHit(Stop(TradeSide.Sell));

        var result = engine.Evaluate(Candidate(TradeSide.Buy));

        Assert.True(result.IsEligible);
        Assert.Equal(TradeSide.Buy, result.EligibleSide);
        Assert.Equal(CosturadaState.Idle, engine.State);
        Assert.False(engine.Evaluate(Candidate(TradeSide.Buy)).IsEligible);
    }

    [Fact]
    public void NullCandidateThrows()
    {
        Assert.Throws<ArgumentNullException>(() => Confirmed().Evaluate(null!));
    }

    [Fact]
    public void EligibleResultIsSignalOnly()
    {
        var props = typeof(CosturadaEvaluation).GetProperties().Select(p => p.Name).ToArray();
        Assert.DoesNotContain("Volume", props);
        Assert.DoesNotContain("Intent", props);
    }
}

public sealed class CosturadaRiskIntegrationTests
{
    private static readonly RiskLimits Limits = new(10m, 1, 2);
    private static readonly RiskSnapshot CleanDay = new(0m, 0m, 0, 0);

    private static CosturadaEngine EngineAfterBuyStop()
    {
        var engine = new CosturadaEngine("TEST.SYM", CosturadaRuleStatus.ConfirmedByOwner);
        engine.OnStopHit(CosturadaEngineTests.Stop(TradeSide.Buy));
        return engine;
    }

    // Sell 100, stop 101: 100 per lot, 2.5 budget -> 0.02 lots.
    private static PreTradeRequest SellRequest(decimal stop = 101m) =>
        new(Spec(), TradeSide.Sell, 100m, stop, 2.5m);

    [Fact]
    public void EligibleAndRiskApprovedGivesSimulatedIntent()
    {
        var decision = CreateStrategyService().EvaluateCosturada(
            EngineAfterBuyStop(), CosturadaEngineTests.Candidate(TradeSide.Sell),
            Limits, CleanDay, SellRequest());

        Assert.Equal(DecisionStatus.Approved, decision.Status);
        Assert.Equal(TradeSide.Sell, decision.Intent!.Side);
        Assert.Equal(0.02m, decision.Intent.Volume);
        Assert.Equal("COSTURADA", decision.Intent.StrategyRule);
        Assert.Equal(T0, decision.Intent.CreatedAt);
    }

    [Fact]
    public void EligibleButRiskRejectedIsNoTrade()
    {
        var decision = CreateStrategyService().EvaluateCosturada(
            EngineAfterBuyStop(), CosturadaEngineTests.Candidate(TradeSide.Sell),
            Limits, CleanDay with { ConsecutiveLosses = 2 }, SellRequest());

        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("RISK_CONSECUTIVE_LOSS_LIMIT", decision.ReasonCode);
        Assert.Null(decision.Intent);
    }

    [Fact]
    public void RiskRequestForWrongSideIsNoTrade()
    {
        var request = SellRequest() with { Side = TradeSide.Buy, Stop = 99m };
        var decision = CreateStrategyService().EvaluateCosturada(
            EngineAfterBuyStop(), CosturadaEngineTests.Candidate(TradeSide.Sell),
            Limits, CleanDay, request);

        Assert.Equal("COSTURADA_RISK_REQUEST_MISMATCH", decision.ReasonCode);
    }

    [Fact]
    public void PendingRulesNeverReachRisk()
    {
        var engine = new CosturadaEngine("TEST.SYM");
        engine.OnStopHit(CosturadaEngineTests.Stop(TradeSide.Buy));

        var decision = CreateStrategyService().EvaluateCosturada(
            engine, CosturadaEngineTests.Candidate(TradeSide.Sell), Limits, CleanDay, SellRequest());

        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("COSTURADA_RULES_PENDING", decision.ReasonCode);
    }

    [Fact]
    public void StopHitNeverChangesNextTradeSize()
    {
        var before = PreTradeRisk.Evaluate(Limits, CleanDay, SellRequest());
        var decision = CreateStrategyService().EvaluateCosturada(
            EngineAfterBuyStop(), CosturadaEngineTests.Candidate(TradeSide.Sell),
            Limits, CleanDay with { RealizedDailyPnl = -2m, ConsecutiveLosses = 1 }, SellRequest());

        Assert.Equal(before.Volume, decision.Intent!.Volume);
    }
}
