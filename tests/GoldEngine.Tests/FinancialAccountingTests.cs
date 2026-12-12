// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Accounting;
using GoldEngine.Core;
using GoldEngine.Execution;

namespace GoldEngine.Tests;

public sealed class FinancialAccountingTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static SimulatedTrade Trade(
        string id,
        int exitMinute,
        decimal gross,
        decimal spread = 0m,
        decimal commission = 0m,
        decimal slippage = 0m,
        decimal swap = 0m,
        decimal fees = 0m,
        string session = "session-a") =>
        new(id, "TEST", "USD", TradeSide.Buy, 0.01m, T0, T0.AddMinutes(exitMinute), 100m, 101m,
            gross, spread, commission, slippage, session, "manual", swap, fees);

    [Fact]
    public void NetPnlIncludesEveryExplicitCostAndDuration()
    {
        var trade = Trade("t1", 90, 12m, 1m, 2m, 1.5m, 0.5m, 1m);

        Assert.Equal(6m, trade.NetPnl);
        Assert.Equal(TimeSpan.FromMinutes(90), trade.Duration);
    }

    [Fact]
    public void CalculatorUsesMidpointGrossAndSeparatesSpreadSlippageAndCommission()
    {
        var entry = new SimulatedFill("TEST.SYM", TradeSide.Buy, 100m, 100.01m, 100.02m,
            2m, 0.02m, 1m, 0.50m, T0, ExecutionMode.Backtest);
        var exit = new SimulatedFill("TEST.SYM", TradeSide.Sell, 100m, 100.08m, 100.06m,
            2m, 0.04m, 2m, 0.50m, T0.AddMinutes(5), ExecutionMode.Backtest);

        var trade = SimulatedTradeCalculator.CreateClosedTrade(
            "calculated", entry, exit, TestData.Spec(), "session-a", "stop",
            swapCost: 0.25m, otherFees: 0.75m);

        Assert.Equal(20m, trade.GrossPnl);
        Assert.Equal(6m, trade.SpreadCost);
        Assert.Equal(1m, trade.CommissionCost);
        Assert.Equal(6m, trade.SlippageCost);
        Assert.Equal(0.25m, trade.SwapCost);
        Assert.Equal(0.75m, trade.OtherFees);
        Assert.Equal(6m, trade.NetPnl);
        Assert.Equal(2m, trade.Volume);
        Assert.Equal("ACC", trade.AccountCurrency);
    }

    // Synthetic TEST.SYM values: profit and loss tick values differ, as they can
    // when the account currency differs from the quote currency.
    private static InstrumentSpecification SpecWithDistinctLossTickValue() =>
        TestData.Spec() with { TickValueLoss = 1.25m };

    private static (SimulatedFill Entry, SimulatedFill Exit) LongRoundTrip(decimal exitQuote) =>
        (new SimulatedFill("TEST.SYM", TradeSide.Buy, 100m, 100.01m, 100.02m,
            1m, 0.02m, 1m, 0m, T0, ExecutionMode.Backtest),
         new SimulatedFill("TEST.SYM", TradeSide.Sell, exitQuote, exitQuote, exitQuote,
            1m, 0.02m, 0m, 0m, T0.AddMinutes(1), ExecutionMode.Backtest));

    [Fact]
    public void CalculatorConvertsLosingGrossAndCostsWithLossTickValue()
    {
        // Midpoints 100.00 -> 99.00: -100 ticks.
        var (entry, exit) = LongRoundTrip(98.99m);

        var trade = SimulatedTradeCalculator.CreateClosedTrade(
            "loss", entry, exit, SpecWithDistinctLossTickValue(), "session-a", "stop");

        Assert.Equal(-125m, trade.GrossPnl);
        Assert.Equal(2.5m, trade.SpreadCost);   // 2 ticks x 1.25
        Assert.Equal(1.25m, trade.SlippageCost); // 1 tick x 1.25
        Assert.Equal(-128.75m, trade.NetPnl);
    }

    [Fact]
    public void CalculatorConvertsWinningGrossWithTickValueAndCostsWithLossTickValue()
    {
        // Midpoints 100.00 -> 101.00: +100 ticks.
        var (entry, exit) = LongRoundTrip(100.99m);

        var trade = SimulatedTradeCalculator.CreateClosedTrade(
            "win", entry, exit, SpecWithDistinctLossTickValue(), "session-a", "target");

        Assert.Equal(100m, trade.GrossPnl);
        Assert.Equal(2.5m, trade.SpreadCost);
        Assert.Equal(1.25m, trade.SlippageCost);
        Assert.Equal(96.25m, trade.NetPnl);
    }

    [Fact]
    public void CalculatorAppliesTradeDirectionAndRejectsMismatchedFills()
    {
        var sellEntry = new SimulatedFill("TEST.SYM", TradeSide.Sell, 100m, 100m, 100m,
            1m, 0.02m, 0m, 0m, T0, ExecutionMode.Backtest);
        var buyExit = new SimulatedFill("TEST.SYM", TradeSide.Buy, 100m, 100.10m, 100.10m,
            1m, 0.04m, 0m, 0m, T0.AddMinutes(1), ExecutionMode.Backtest);
        var trade = SimulatedTradeCalculator.CreateClosedTrade(
            "short-loss", sellEntry, buyExit, TestData.Spec(), "session-a", "stop");

        Assert.Equal(-7m, trade.GrossPnl);

        var sameSideExit = buyExit with { Side = TradeSide.Sell };
        Assert.Throws<ArgumentException>(() => SimulatedTradeCalculator.CreateClosedTrade(
            "bad-side", sellEntry, sameSideExit, TestData.Spec(), "session-a", "stop"));
    }

    [Fact]
    public void LedgerRegistersClosedTradesAndRejectsDuplicateIds()
    {
        var ledger = new SimulatedTradeLedger();
        var trade = Trade("t1", 1, 2m);

        ledger.Record(trade);

        Assert.Equal(1, ledger.Count);
        Assert.Equal(trade, Assert.Single(ledger.CreateReport().Trades));
        Assert.Throws<ArgumentException>(() => ledger.Record(trade));
    }

    [Fact]
    public void ReportSortsChronologicallyAndCalculatesAggregateMetrics()
    {
        var report = AccountingReportBuilder.Build(new[]
        {
            Trade("loss-2", 3, -5m, session: "Asia"),
            Trade("win", 2, 10m, spread: 1m, session: "Europe"),
            Trade("loss-1", 1, -3m, session: "Asia"),
            Trade("flat", 4, 0m, session: "Asia")
        });

        Assert.Equal(new[] { "loss-1", "win", "loss-2", "flat" }, report.Trades.Select(t => t.TradeId));
        Assert.Equal(4, report.Overall.TradeCount);
        Assert.Equal("USD", report.Overall.AccountCurrency);
        Assert.Equal(1m, report.Overall.NetPnl);
        Assert.Equal(9m / 8m, report.Overall.ProfitFactor);
        Assert.Equal(5m, report.Overall.MaximumDrawdown);
        Assert.Equal(5m / 6m * 100m, report.Overall.MaximumDrawdownPercent);
        Assert.Equal(25m, report.Overall.WinRate);
        Assert.Equal(0.25m, report.Overall.Expectancy);
        Assert.Equal(1, report.Overall.MaximumConsecutiveLosses);
        Assert.Equal(new[] { "Asia", "Europe" }, report.Sessions.Select(s => s.Session));
        Assert.Equal(2, report.Sessions[0].Metrics.MaximumConsecutiveLosses);
    }

    [Fact]
    public void ProfitFactorIsNullWithoutTradesOrLossesAndZeroWhenOnlyLosses()
    {
        var empty = AccountingReportBuilder.Build(Array.Empty<SimulatedTrade>()).Overall;
        Assert.Null(empty.ProfitFactor);
        Assert.Null(empty.AccountCurrency);
        Assert.Null(empty.WinRate);
        Assert.Null(empty.Expectancy);
        Assert.Null(empty.MaximumDrawdownPercent);

        var noLosses = AccountingReportBuilder.Build(new[] { Trade("win", 1, 2m) }).Overall;
        Assert.Null(noLosses.ProfitFactor);

        var onlyLosses = AccountingReportBuilder.Build(new[] { Trade("loss", 1, -2m) }).Overall;
        Assert.Equal(0m, onlyLosses.ProfitFactor);
        Assert.Equal(0m, onlyLosses.WinRate);
        Assert.Equal(2m, onlyLosses.MaximumDrawdown);
        Assert.Null(onlyLosses.MaximumDrawdownPercent);
    }

    [Fact]
    public void EqualExitTimesUseTradeIdAsDeterministicTieBreaker()
    {
        var report = AccountingReportBuilder.Build(new[]
        {
            Trade("z", 1, 1m), Trade("a", 1, -1m)
        });

        Assert.Equal(new[] { "a", "z" }, report.Trades.Select(t => t.TradeId));
    }

    [Fact]
    public void InvalidTradeAndDuplicateIdsAreRejected()
    {
        Assert.Throws<ArgumentException>(() => Trade("bad", -1, 1m).Validate());
        Assert.Throws<ArgumentException>(() => AccountingReportBuilder.Build(new[]
        {
            Trade("same", 1, 1m), Trade("same", 2, 1m)
        }));
        Assert.Throws<ArgumentOutOfRangeException>(() => Trade("cost", 1, 1m, spread: -1m).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => (Trade("volume", 1, 1m) with { Volume = 0m }).Validate());
    }

    [Fact]
    public void ReportRejectsMixedAccountCurrenciesWithoutFxConversion()
    {
        var usd = Trade("usd", 1, 10m);
        var eur = Trade("eur", 2, 10m) with { AccountCurrency = "EUR" };

        Assert.Throws<ArgumentException>(() => AccountingReportBuilder.Build([usd, eur]));
    }

    [Fact]
    public void JsonlRoundTripsTradesAndRejectsMalformedOrInvalidRecords()
    {
        var path = Path.Combine(Path.GetTempPath(), $"accounting-{Guid.NewGuid():N}.jsonl");
        try
        {
            var trades = new[] { Trade("one", 1, 4.25m, commission: 0.25m), Trade("two", 2, -2m) };
            JsonlTradeStore.WriteAll(path, trades);
            Assert.Equal(trades, JsonlTradeStore.ReadAll(path));

            File.WriteAllText(path, "{malformed}\n");
            var error = Assert.Throws<FormatException>(() => JsonlTradeStore.ReadAll(path));
            Assert.Contains("line 1", error.Message, StringComparison.OrdinalIgnoreCase);

            File.WriteAllText(path, "{\"TradeId\":\"x\",\"Symbol\":\"TEST\"}\n");
            Assert.Throws<FormatException>(() => JsonlTradeStore.ReadAll(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void JsonlAppendAddsSeparateLinesAndLeavesFileUnchangedForInvalidTrade()
    {
        var path = Path.Combine(Path.GetTempPath(), $"accounting-append-{Guid.NewGuid():N}.jsonl");
        try
        {
            var first = Trade("first", 1, 2m);
            var second = Trade("second", 2, -1m);
            File.WriteAllText(path, JsonlTradeStore.SerializeLine(first));

            JsonlTradeStore.Append(path, second);

            Assert.Equal(new[] { first, second }, JsonlTradeStore.ReadAll(path));
            var before = File.ReadAllBytes(path);
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                JsonlTradeStore.Append(path, Trade("invalid", 3, 1m) with { Volume = 0m }));
            Assert.Equal(before, File.ReadAllBytes(path));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
