// 📡 free trading signals — daily picks: https://194-242-56-10.sslip.io/m/gh
using System.Runtime.CompilerServices;
using GoldEngine.Backtesting;
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.PositionManager;
using GoldEngine.Risk;
using static GoldEngine.Tests.TestData;

namespace GoldEngine.Tests;

public sealed class HistoricalTradeLifecycleTests
{
    private readonly HistoricalTradeLifecycle _lifecycle = new();

    [Fact]
    public async Task OpensAndClosesLongPositionFromExplicitExecutableQuotes()
    {
        var candles = new[]
        {
            Candle(time: T0),
            Candle(time: T0.AddMinutes(1))
        };
        var result = await _lifecycle.RunAsync(
            Stream(candles),
            Spec(),
            new HistoricalBacktestOptions(0m, 2m),
            (candle, spec, _) => ValueTask.FromResult(candle.Time == T0
                ? ApprovedIntent(spec, candle.Time)
                : NoTrade(spec, candle.Time)),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(candle.Time == T0
                ? new HistoricalQuote("TEST.SYM", 99.99m, 100.01m, candle.Time)
                : new HistoricalQuote("TEST.SYM", 98.99m, 99.01m, candle.Time)),
            _ => "TEST_SESSION");

        Assert.Equal(2, result.CandlesProcessed);
        Assert.Null(result.OpenPosition);
        var trade = Assert.Single(result.ClosedTrades);
        Assert.Equal(TradeSide.Buy, trade.Side);
        Assert.Equal(100.01m, trade.EntryPrice);
        Assert.Equal(98.99m, trade.ExitPrice);
        Assert.Equal(-10.0m, trade.GrossPnl);
        Assert.Equal(0.2m, trade.SpreadCost);
        Assert.Equal(0.4m, trade.CommissionCost);
        Assert.Equal(0m, trade.SlippageCost);
        Assert.Equal(-10.6m, trade.NetPnl);
        Assert.Equal("StopLoss", trade.ExitReason);
        Assert.Equal(-10.6m, result.Accounting.Overall.NetPnl);
    }

    [Fact]
    public async Task ChargesRealizedTickRoundedSlippageSoNetMatchesFillPrices()
    {
        var candles = new[] { Candle(time: T0), Candle(time: T0.AddMinutes(1)) };
        var result = await _lifecycle.RunAsync(
            Stream(candles),
            Spec(),
            new HistoricalBacktestOptions(1.5m, 0m),
            (candle, spec, _) => ValueTask.FromResult(candle.Time == T0
                ? ApprovedIntent(spec, candle.Time)
                : NoTrade(spec, candle.Time)),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(candle.Time == T0
                ? new HistoricalQuote("TEST.SYM", 99.99m, 100.01m, candle.Time)
                : new HistoricalQuote("TEST.SYM", 98.99m, 99.01m, candle.Time)),
            _ => "TEST_SESSION");

        var trade = Assert.Single(result.ClosedTrades);
        // 1.5 requested ticks round adversely to 2 realized ticks on each fill.
        Assert.Equal(100.03m, trade.EntryPrice);
        Assert.Equal(98.97m, trade.ExitPrice);
        Assert.Equal(0.4m, trade.SlippageCost);
        Assert.Equal(0.2m, trade.SpreadCost);
        var fillPriceResult = (trade.ExitPrice - trade.EntryPrice) / 0.01m * 1m * trade.Volume;
        Assert.Equal(fillPriceResult, trade.NetPnl);
    }

    [Fact]
    public async Task LeavesPositionOpenWhenNoExecutableQuoteHasReachedExit()
    {
        var candles = new[] { Candle(time: T0), Candle(time: T0.AddMinutes(1)) };
        var result = await _lifecycle.RunAsync(
            Stream(candles),
            Spec(),
            new HistoricalBacktestOptions(0m, 0m),
            (candle, spec, _) => ValueTask.FromResult(candle.Time == T0
                ? ApprovedIntent(spec, candle.Time)
                : NoTrade(spec, candle.Time)),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(
                new HistoricalQuote("TEST.SYM", 100.00m, 100.02m, candle.Time)),
            _ => "TEST_SESSION");

        Assert.NotNull(result.OpenPosition);
        Assert.True(result.OpenPosition.IsOpen);
        Assert.Empty(result.ClosedTrades);
        Assert.Equal(0, result.Accounting.Overall.TradeCount);
    }

    [Fact]
    public async Task UsesExecutableAskToExitShortPosition()
    {
        var candles = new[] { Candle(time: T0), Candle(time: T0.AddMinutes(1)) };
        var result = await _lifecycle.RunAsync(
            Stream(candles),
            Spec(),
            new HistoricalBacktestOptions(0m, 0m),
            (candle, spec, _) => ValueTask.FromResult(candle.Time == T0
                ? ValueTaskEvent(spec, candle.Time, TradeSide.Sell)
                : NoTrade(spec, candle.Time)),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(candle.Time == T0
                ? new HistoricalQuote("TEST.SYM", 99.99m, 100.01m, candle.Time)
                : new HistoricalQuote("TEST.SYM", 101.99m, 102.01m, candle.Time)),
            _ => "TEST_SESSION");

        var trade = Assert.Single(result.ClosedTrades);
        Assert.Equal(TradeSide.Sell, trade.Side);
        Assert.Equal(99.99m, trade.EntryPrice);
        Assert.Equal(102.01m, trade.ExitPrice);
        Assert.Equal("StopLoss", trade.ExitReason);
    }

    [Fact]
    public async Task RejectsSecondEntryWhilePositionRemainsOpen()
    {
        var candles = new[] { Candle(time: T0), Candle(time: T0.AddMinutes(1)) };

        await Assert.ThrowsAsync<InvalidOperationException>(() => _lifecycle.RunAsync(
            Stream(candles),
            Spec(),
            new HistoricalBacktestOptions(0m, 0m),
            (candle, spec, _) => ValueTask.FromResult(ApprovedIntent(spec, candle.Time)),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(
                new HistoricalQuote("TEST.SYM", 100m, 100.02m, candle.Time)),
            _ => "TEST_SESSION"));
    }

    [Fact]
    public async Task RejectsVolumeThatDoesNotMatchBrokerStep()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => _lifecycle.RunAsync(
            Stream(Candle(time: T0)),
            Spec(),
            new HistoricalBacktestOptions(0m, 0m),
            (candle, spec, _) => ValueTask.FromResult(
                new HistoricalBacktestEvent("TEST.SYM", candle.Time, DecisionStatus.Approved,
                    "TEST_APPROVED", Intent(volume: 0.105m))),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(
                new HistoricalQuote("TEST.SYM", 99.99m, 100.01m, candle.Time)),
            _ => "TEST_SESSION"));
    }

    [Fact]
    public async Task RejectsMissingSessionLabelBeforeOpeningPosition()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => _lifecycle.RunAsync(
            Stream(Candle(time: T0)),
            Spec(),
            new HistoricalBacktestOptions(0m, 0m),
            (candle, spec, _) => ValueTask.FromResult(ApprovedIntent(spec, candle.Time)),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(
                new HistoricalQuote("TEST.SYM", 99.99m, 100.01m, candle.Time)),
            _ => ""));
    }

    [Fact]
    public async Task AcceptsSizerVolumeWhenMinimumIsNotAMultipleOfStep()
    {
        // Synthetic TEST.SYM grid: min 0.05, step 0.02 -> tradable 0.05, 0.07, 0.09, ...
        var spec = Spec(minimumVolume: 0.05m, volumeStep: 0.02m);
        var sizing = PositionSizer.Calculate(spec, TradeSide.Buy, 100m, 99m, 7.9m);
        Assert.Equal(0.07m, sizing.Volume);

        var result = await RunSingleEntryAsync(spec, sizing.Volume);

        var trade = Assert.Single(result.ClosedTrades);
        Assert.Equal(0.07m, trade.Volume);
    }

    [Fact]
    public async Task RejectsVolumeOffTheMinimumAnchoredStepGrid()
    {
        // 0.06 is a multiple of the 0.02 step but not reachable from the 0.05 minimum.
        var spec = Spec(minimumVolume: 0.05m, volumeStep: 0.02m);

        await Assert.ThrowsAsync<InvalidDataException>(() => RunSingleEntryAsync(spec, 0.06m));
    }

    private async Task<HistoricalBacktestResult> RunSingleEntryAsync(
        InstrumentSpecification spec,
        decimal volume) =>
        await _lifecycle.RunAsync(
            Stream(Candle(time: T0), Candle(time: T0.AddMinutes(1))),
            spec,
            new HistoricalBacktestOptions(0m, 0m),
            (candle, s, _) => ValueTask.FromResult(candle.Time == T0
                ? new HistoricalBacktestEvent(s.Symbol, candle.Time, DecisionStatus.Approved, "TEST_APPROVED",
                    Intent(volume: volume) with { CreatedAt = candle.Time })
                : NoTrade(s, candle.Time)),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(candle.Time == T0
                ? new HistoricalQuote("TEST.SYM", 99.99m, 100.01m, candle.Time)
                : new HistoricalQuote("TEST.SYM", 98.99m, 99.01m, candle.Time)),
            _ => "TEST_SESSION");

    [Fact]
    public async Task PositionAwareStrategySeesTheOpenPositionAndNeverPyramids()
    {
        var seen = new List<PositionState?>();
        var result = await _lifecycle.RunWithPositionAsync(
            Stream(Candle(time: T0), Candle(time: T0.AddMinutes(1)), Candle(time: T0.AddMinutes(2))),
            Spec(),
            new HistoricalBacktestOptions(0m, 0m),
            (candle, spec, open, _) =>
            {
                seen.Add(open);
                return ValueTask.FromResult(open is null
                    ? ApprovedIntent(spec, candle.Time)
                    : NoTrade(spec, candle.Time));
            },
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(candle.Time == T0.AddMinutes(2)
                ? new HistoricalQuote("TEST.SYM", 98.99m, 99.01m, candle.Time)
                : new HistoricalQuote("TEST.SYM", 99.99m, 100.01m, candle.Time)),
            _ => "TEST_SESSION",
            exitTicksProvider: null);

        Assert.Null(seen[0]);
        Assert.NotNull(seen[1]);
        Assert.Equal(100.01m, seen[1]!.EntryPrice);
        Assert.NotNull(seen[2]);
        Assert.Single(result.ClosedTrades);
        Assert.Null(result.OpenPosition);
    }

    private static HistoricalBacktestEvent ApprovedIntent(
        InstrumentSpecification spec,
        DateTimeOffset time,
        TradeSide side = TradeSide.Buy) =>
        new(spec.Symbol, time, DecisionStatus.Approved, "TEST_APPROVED",
            Intent(side: side, entry: 100m,
                stop: side == TradeSide.Buy ? 99m : 101m,
                volume: 0.10m) with { CreatedAt = time });

    private static HistoricalBacktestEvent ValueTaskEvent(
        InstrumentSpecification spec,
        DateTimeOffset time,
        TradeSide side) => ApprovedIntent(spec, time, side);

    private static HistoricalBacktestEvent NoTrade(
        InstrumentSpecification spec,
        DateTimeOffset time) =>
        new(spec.Symbol, time, DecisionStatus.NoTrade, "TEST_NO_TRADE");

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
