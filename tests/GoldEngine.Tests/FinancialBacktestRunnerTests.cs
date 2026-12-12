using System.Runtime.CompilerServices;
using GoldEngine.Accounting;
using GoldEngine.Backtesting;
using GoldEngine.Core;

namespace GoldEngine.Tests;

public sealed class FinancialBacktestRunnerTests
{
    [Fact]
    public async Task ReplaysCandlesSequentiallyAndAggregatesCallbackTrades()
    {
        var candles = new[]
        {
            TestData.Candle(time: TestData.T0),
            TestData.Candle(time: TestData.T0.AddMinutes(1)),
            TestData.Candle(time: TestData.T0.AddMinutes(2))
        };
        var callbackOrder = new List<DateTimeOffset>();
        var runner = new FinancialBacktestRunner();

        var result = await runner.RunAsync(
            Stream(candles),
            (candle, _) =>
            {
                callbackOrder.Add(candle.Time);
                IReadOnlyList<SimulatedTrade> closed = candle.Time == candles[1].Time
                    ? [Trade("first", candle.Time, 3m)]
                    : candle.Time == candles[2].Time
                        ? [Trade("second", candle.Time, -1m, commission: 0.25m)]
                        : Array.Empty<SimulatedTrade>();
                return ValueTask.FromResult(closed);
            });

        Assert.Equal(3, result.CandlesProcessed);
        Assert.Equal(candles.Select(c => c.Time), callbackOrder);
        Assert.Equal(new[] { "first", "second" }, result.Accounting.Trades.Select(t => t.TradeId));
        Assert.Equal(2m, result.Accounting.Overall.NetPnl);
    }

    [Fact]
    public async Task EmptyReplayReturnsEmptyAccountingReport()
    {
        var runner = new FinancialBacktestRunner();

        var result = await runner.RunAsync(
            Stream(Array.Empty<Candle>()),
            (_, _) => ValueTask.FromResult<IReadOnlyList<SimulatedTrade>>(Array.Empty<SimulatedTrade>()));

        Assert.Equal(0, result.CandlesProcessed);
        Assert.Equal(0, result.Accounting.Overall.TradeCount);
        Assert.Null(result.Accounting.Overall.Expectancy);
    }

    [Fact]
    public async Task DuplicateTradeIdAcrossCallbacksFailsInsteadOfOverwriting()
    {
        var candles = new[]
        {
            TestData.Candle(time: TestData.T0),
            TestData.Candle(time: TestData.T0.AddMinutes(1))
        };
        var runner = new FinancialBacktestRunner();

        await Assert.ThrowsAsync<ArgumentException>(() => runner.RunAsync(
            Stream(candles),
            (candle, _) => ValueTask.FromResult<IReadOnlyList<SimulatedTrade>>(
                [Trade("duplicate", candle.Time, 1m)])));
    }

    [Fact]
    public async Task InvalidCandlesFailThroughWithoutProducingAResult()
    {
        var candles = new[]
        {
            TestData.Candle(time: TestData.T0),
            new Candle(TestData.T0.AddMinutes(1), 100m, 99m, 98m, 99m, 1m)
        };
        var calls = 0;
        var runner = new FinancialBacktestRunner();

        await Assert.ThrowsAsync<InvalidDataException>(() => runner.RunAsync(
            Stream(candles),
            (_, _) =>
            {
                calls++;
                return ValueTask.FromResult<IReadOnlyList<SimulatedTrade>>(Array.Empty<SimulatedTrade>());
            }));

        Assert.Equal(1, calls);
    }

    private static SimulatedTrade Trade(
        string id,
        DateTimeOffset exit,
        decimal netPnl,
        decimal commission = 0m) =>
        new(id, "TEST", "USD", TradeSide.Buy, 0.01m, TestData.T0, exit, 100m, 101m,
            netPnl + commission, 0m, commission, 0m, "provided", "provided");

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
