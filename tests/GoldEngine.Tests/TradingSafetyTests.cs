// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.Costurada;
using GoldEngine.Execution;
using GoldEngine.Fimathe;
using GoldEngine.MarketData;
using GoldEngine.Risk;

namespace GoldEngine.Tests;

public sealed class TradingSafetyTests
{
    [Fact]
    public void InvalidCandleIsRejected()
    {
        var candle = new Candle(TestData.T0, 100m, 95m, 98m, 97m, 1m);
        Assert.False(CandleValidation.IsUsable(candle));
    }

    [Fact]
    public void FimatheAnalyzerFailsClosedWhenEntryRuleIsNotValidated()
    {
        var analyzer = new FimatheAnalyzer();
        var context = new FimatheContext(
            new ReferenceChannel(2000m, 2010m),
            TrendConfirmed: true,
            PriceInsideNeutralZone: false,
            PriceLevelConditionValidated: true,
            ClosedCandleBreakoutConfirmed: true,
            PullbackRequirementSatisfied: true,
            EntryRuleValidated: false);

        var decision = analyzer.Evaluate(context);

        Assert.Equal(DecisionStatus.NoTrade, decision.Status);
        Assert.Equal("FIMATHE_RULES_UNVALIDATED", decision.ReasonCode);
    }

    [Fact]
    public void StopHitAloneDoesNotCreateCosturadaSignal()
    {
        var engine = new CosturadaEngine("TEST.SYM", CosturadaRuleStatus.ConfirmedByOwner);
        engine.OnStopHit(new StopEvent("TEST.SYM", TradeSide.Buy, 99m, TestData.T0));

        Assert.Equal(CosturadaState.AwaitingQualifiedOppositeSetup, engine.State);
        var result = engine.Evaluate(CosturadaEngineTests.Candidate(TradeSide.Sell, closed: false));

        Assert.False(result.IsEligible);
        Assert.Equal("COSTURADA_CANDLE_NOT_CLOSED", result.ReasonCode);
    }

    [Fact]
    public void CosturadaRequiresApprovedOppositeFimatheSetup()
    {
        var engine = new CosturadaEngine("TEST.SYM", CosturadaRuleStatus.ConfirmedByOwner);
        engine.OnStopHit(new StopEvent("TEST.SYM", TradeSide.Buy, 99m, TestData.T0));

        var result = engine.Evaluate(CosturadaEngineTests.Candidate(TradeSide.Sell, fimatheApproved: false));

        Assert.False(result.IsEligible);
        Assert.Equal("COSTURADA_FIMATHE_NOT_APPROVED", result.ReasonCode);
    }

    [Fact]
    public void CosturadaFailsClosedWhileRulesArePending()
    {
        var engine = new CosturadaEngine("TEST.SYM");
        engine.OnStopHit(new StopEvent("TEST.SYM", TradeSide.Buy, 99m, TestData.T0));

        var result = engine.Evaluate(CosturadaEngineTests.Candidate(TradeSide.Sell));

        Assert.False(result.IsEligible);
        Assert.Equal("COSTURADA_RULES_PENDING", result.ReasonCode);
    }

    [Fact]
    public void DailyLossIncludesUnrealizedPnl()
    {
        var limits = new RiskLimits(10m, 1, 2);
        var snapshot = new RiskSnapshot(-6m, -4m, 1, 0);

        var result = RiskGuard.Evaluate(limits, snapshot);

        Assert.False(result.Approved);
        Assert.Equal("RISK_DAILY_LOSS_LIMIT", result.ReasonCode);
    }

    [Fact]
    public void PositionSizerRejectsWhenMinimumVolumeExceedsRiskBudget()
    {
        var result = PositionSizer.Calculate(TestData.Spec(), TradeSide.Buy, 2000m, 1990m, 2.50m);

        Assert.False(result.CanTrade);
        Assert.Equal("MIN_VOLUME_EXCEEDS_RISK_BUDGET", result.ReasonCode);
    }

    [Fact]
    public void SimulationExecutorAppliesSlippageWithoutBrokerRouting()
    {
        var executor = new SimulationExecutor();
        var intent = new TradeIntent(
            "TEST.SYM", TradeSide.Buy, 100m, 99m, null, 0.01m,
            TestData.T0, "TEST", "Unit test simulated intent.");

        var fill = executor.Fill(
            intent, TestData.Spec(), 99.99m, 100.01m,
            2m, 0m, TestData.T0, ExecutionMode.Backtest);

        Assert.Equal(100.03m, fill.FillPrice);
        Assert.Equal(ExecutionMode.Backtest, fill.Mode);
    }
}
