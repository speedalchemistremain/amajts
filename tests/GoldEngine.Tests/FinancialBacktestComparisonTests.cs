// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using System.Runtime.CompilerServices;
using GoldEngine.Accounting;
using GoldEngine.Backtesting;
using GoldEngine.Core;

namespace GoldEngine.Tests;

public sealed class FinancialBacktestComparisonTests
{
    [Fact]
    public async Task ScenariosReceiveSameCandlesAndProduceSeparateReportsInCallerOrder()
    {
        var candles = new[]
        {
            TestData.Candle(time: TestData.T0),
            TestData.Candle(time: TestData.T0.AddMinutes(1))
        };
        var fixedLotCandles = new List<Candle>();
        var martingaleCandles = new List<Candle>();
        var runner = new FinancialBacktestRunner();
        var scenarios = new[]
        {
            new BacktestScenario("fixed-lot", (candle, _) =>
            {
                fixedLotCandles.Add(candle);
                IReadOnlyList<SimulatedTrade> trades = candle.Time == candles[1].Time
                    ? [Trade("trade", 2m)]
                    : Array.Empty<SimulatedTrade>();
                return ValueTask.FromResult(trades);
            }),
            new BacktestScenario("martingale", (candle, _) =>
            {
                martingaleCandles.Add(candle);
                IReadOnlyList<SimulatedTrade> trades = candle.Time == candles[1].Time
                    ? [Trade("trade", 4m)]
                    : Array.Empty<SimulatedTrade>();
                return ValueTask.FromResult(trades);
            })
        };

        var comparison = await runner.CompareAsync(Stream(candles), scenarios);

        Assert.Equal(2, comparison.CandlesProcessed);
        Assert.Equal(candles, fixedLotCandles);
        Assert.Equal(candles, martingaleCandles);
        Assert.Equal(new[] { "fixed-lot", "martingale" }, comparison.Scenarios.Select(s => s.Name));
        Assert.Equal(2m, comparison.Scenarios[0].Result.Accounting.Overall.NetPnl);
        Assert.Equal(4m, comparison.Scenarios[1].Result.Accounting.Overall.NetPnl);
        Assert.NotSame(comparison.Scenarios[0].Result.Accounting, comparison.Scenarios[1].Result.Accounting);
    }

    [Fact]
    public async Task EmptyReplayReturnsEmptyReportForEachScenario()
    {
        var runner = new FinancialBacktestRunner();
        var comparison = await runner.CompareAsync(
            Stream(Array.Empty<Candle>()),
            [new BacktestScenario("empty", (_, _) => ValueTask.FromResult<IReadOnlyList<SimulatedTrade>>(
                Array.Empty<SimulatedTrade>()))]);

        Assert.Equal(0, comparison.CandlesProcessed);
        Assert.Equal(0, comparison.Scenarios[0].Result.Accounting.Overall.TradeCount);
        Assert.Null(comparison.Scenarios[0].Result.Accounting.Overall.ProfitFactor);
    }

    [Fact]
    public async Task RejectsNoScenariosOrDuplicateNamesBeforeReadingCandles()
    {
        var calls = 0;
        var candles = Stream(TestData.Candle(time: TestData.T0));
        var callback = new BacktestScenario("same", (_, _) =>
        {
            calls++;
            return ValueTask.FromResult<IReadOnlyList<SimulatedTrade>>(Array.Empty<SimulatedTrade>());
        });
        var runner = new FinancialBacktestRunner();

        await Assert.ThrowsAsync<ArgumentException>(() => runner.CompareAsync(candles, Array.Empty<BacktestScenario>()));
        await Assert.ThrowsAsync<ArgumentException>(() => runner.CompareAsync(candles, [callback, callback]));

        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task DuplicateTradeIdWithinScenarioAbortsComparison()
    {
        var candles = new[]
        {
            TestData.Candle(time: TestData.T0),
            TestData.Candle(time: TestData.T0.AddMinutes(1))
        };
        var runner = new FinancialBacktestRunner();
        var scenarios = new[]
        {
            new BacktestScenario("duplicate", (candle, _) => ValueTask.FromResult<IReadOnlyList<SimulatedTrade>>(
                [Trade("same", candle.Time == TestData.T0 ? 1m : 2m)])),
            new BacktestScenario("isolated", (candle, _) => ValueTask.FromResult<IReadOnlyList<SimulatedTrade>>(
                [Trade($"isolated-{candle.Time.Minute}", 1m)]))
        };

        await Assert.ThrowsAsync<ArgumentException>(() => runner.CompareAsync(Stream(candles), scenarios));
    }

    private static SimulatedTrade Trade(string id, decimal netPnl) =>
        new(id, "TEST", "USD", TradeSide.Buy, 0.01m, TestData.T0, TestData.T0.AddMinutes(1),
            100m, 101m, netPnl, 0m, 0m, 0m, "provided", "provided");

    private static async IAsyncEnumerable<Candle> Stream(
        [EnumeratorCancellation] CancellationToken cancellationToken = default,
        params Candle[] candles)
    {
        foreach (var candle in candles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return candle;
            await Task.Yield();
        }
    }

    private static IAsyncEnumerable<Candle> Stream(params Candle[] candles) =>
        Stream(cancellationToken: default, candles);
}
