// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using System.Runtime.CompilerServices;
using GoldEngine.Backtesting;
using GoldEngine.Core;
using GoldEngine.MarketData;
using static GoldEngine.Tests.TestData;

namespace GoldEngine.Tests;

/// <summary>
/// Optional tick-level exits: stop/target evaluated on every recorded tick between
/// candle snapshots, in order, never using a tick from the future.
/// </summary>
public sealed class TickLevelExitTests
{
    private static readonly TimeSpan M1 = TimeSpan.FromMinutes(1);

    private static QuoteTick Tick(decimal bid, decimal ask, DateTimeOffset time) =>
        new("TEST.SYM", bid, ask, time);

    [Fact]
    public async Task ProviderExposesTheTicksConsumedForTheLatestCandleOnly()
    {
        await using var provider = new TickQuoteProvider(Stream(
            Tick(99.99m, 100.01m, T0.AddSeconds(30)),
            Tick(99.50m, 99.52m, T0.AddSeconds(70)),
            Tick(99.40m, 99.42m, T0.AddSeconds(119.999)),
            Tick(105.00m, 105.02m, T0.AddMinutes(2))),   // next candle: must not leak
            "TEST.SYM", M1, M1);

        await provider.GetQuoteAsync(Candle(time: T0), CancellationToken.None);
        var first = await provider.GetCandleTicksAsync(T0, CancellationToken.None);
        await provider.GetQuoteAsync(Candle(time: T0.AddMinutes(1)), CancellationToken.None);
        var second = await provider.GetCandleTicksAsync(T0.AddMinutes(1), CancellationToken.None);

        Assert.Equal(new[] { T0.AddSeconds(30) }, first.Select(t => t.Time));
        Assert.Equal(new[] { T0.AddSeconds(70), T0.AddSeconds(119.999) }, second.Select(t => t.Time));
    }

    [Fact]
    public async Task ProviderRejectsTickRequestForACandleThatWasNotTheLastQuoted()
    {
        await using var provider = new TickQuoteProvider(Stream(
            Tick(99.99m, 100.01m, T0.AddSeconds(30))), "TEST.SYM", M1, M1);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider.GetCandleTicksAsync(T0, CancellationToken.None).AsTask());

        await provider.GetQuoteAsync(Candle(time: T0), CancellationToken.None);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            provider.GetCandleTicksAsync(T0.AddMinutes(1), CancellationToken.None).AsTask());
    }

    [Fact]
    public async Task LongStopTouchedBetweenSnapshotsClosesOnlyInTickMode()
    {
        var ticks = new[]
        {
            Tick(99.99m, 100.01m, T0.AddSeconds(30)),   // entry snapshot (Ask 100.01)
            Tick(98.90m, 98.92m, T0.AddSeconds(70)),    // intrabar dip through stop 99
            Tick(99.80m, 99.82m, T0.AddSeconds(110))    // recovered by the snapshot
        };

        var snapshot = await RunAsync(ticks, Intent(entry: 100m, stop: 99m), tickExits: false);
        var tickMode = await RunAsync(ticks, Intent(entry: 100m, stop: 99m), tickExits: true);

        Assert.Empty(snapshot.ClosedTrades);
        Assert.NotNull(snapshot.OpenPosition);

        var trade = Assert.Single(tickMode.ClosedTrades);
        Assert.Null(tickMode.OpenPosition);
        Assert.Equal("StopLoss", trade.ExitReason);
        Assert.Equal(98.90m, trade.ExitPrice);              // long exits at Bid
        Assert.Equal(T0.AddSeconds(70), trade.ExitTime);    // real tick time
    }

    [Fact]
    public async Task ShortTargetTouchedBetweenSnapshotsExitsAtAskInTickMode()
    {
        var ticks = new[]
        {
            Tick(99.99m, 100.01m, T0.AddSeconds(30)),   // entry snapshot (Bid 99.99)
            Tick(98.97m, 98.99m, T0.AddSeconds(65)),    // Ask reaches target 99
            Tick(99.50m, 99.52m, T0.AddSeconds(110))
        };
        var intent = Intent(side: TradeSide.Sell, entry: 100m, stop: 101m) with { TargetPrice = 99m };

        var snapshot = await RunAsync(ticks, intent, tickExits: false);
        var tickMode = await RunAsync(ticks, intent, tickExits: true);

        Assert.Empty(snapshot.ClosedTrades);
        var trade = Assert.Single(tickMode.ClosedTrades);
        Assert.Equal("TakeProfit", trade.ExitReason);
        Assert.Equal(98.99m, trade.ExitPrice);
    }

    [Fact]
    public async Task FirstTouchedLevelWinsInTickModeWhileSnapshotSeesOnlyTheLast()
    {
        var ticks = new[]
        {
            Tick(99.99m, 100.01m, T0.AddSeconds(30)),
            Tick(101.00m, 101.02m, T0.AddSeconds(65)),  // target 101 first
            Tick(98.90m, 98.92m, T0.AddSeconds(110))    // stop later, also the snapshot
        };
        var intent = Intent(entry: 100m, stop: 99m) with { TargetPrice = 101m };

        var snapshot = await RunAsync(ticks, intent, tickExits: false);
        var tickMode = await RunAsync(ticks, intent, tickExits: true);

        Assert.Equal("StopLoss", Assert.Single(snapshot.ClosedTrades).ExitReason);
        var trade = Assert.Single(tickMode.ClosedTrades);
        Assert.Equal("TakeProfit", trade.ExitReason);
        Assert.Equal(101.00m, trade.ExitPrice);
    }

    [Fact]
    public async Task TicksBeforeTheEntrySnapshotNeverCloseThePosition()
    {
        var ticks = new[]
        {
            Tick(98.00m, 98.02m, T0.AddSeconds(5)),     // before entry: would hit stop 99
            Tick(99.99m, 100.01m, T0.AddSeconds(30)),   // entry snapshot
            Tick(99.80m, 99.82m, T0.AddSeconds(110))
        };

        var result = await RunAsync(ticks, Intent(entry: 100m, stop: 99m), tickExits: true);

        Assert.Empty(result.ClosedTrades);
        Assert.NotNull(result.OpenPosition);
    }

    [Theory]
    [InlineData("wrong-symbol")]
    [InlineData("backwards")]
    [InlineData("unusable")]
    public async Task InvalidExitTicksFailClosed(string fault)
    {
        var entryTick = Tick(99.99m, 100.01m, T0.AddSeconds(30));
        IReadOnlyList<QuoteTick> secondCandleTicks = fault switch
        {
            "wrong-symbol" => new[] { new QuoteTick("OTHER", 99.5m, 99.52m, T0.AddSeconds(70)) },
            "backwards" => new[] { Tick(99.5m, 99.52m, T0.AddSeconds(80)), Tick(99.5m, 99.52m, T0.AddSeconds(70)) },
            _ => new[] { Tick(99.5m, 99.40m, T0.AddSeconds(70)) }
        };

        await Assert.ThrowsAsync<InvalidDataException>(() => new HistoricalTradeLifecycle().RunAsync(
            Stream(Candle(time: T0), Candle(time: T0.AddMinutes(1))),
            Spec(),
            new HistoricalBacktestOptions(0m, 0m),
            EnterOnFirstCandle(Intent(entry: 100m, stop: 99m)),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(
                new HistoricalQuote("TEST.SYM", 99.99m, 100.01m, candle.Time)),
            _ => "TEST_SESSION",
            (time, _) => ValueTask.FromResult(time == T0
                ? (IReadOnlyList<QuoteTick>)new[] { entryTick }
                : secondCandleTicks)));
    }

    [Fact]
    public async Task ProviderAssignsATickExactlyAtTheCloseToTheNextCandle()
    {
        await using var provider = new TickQuoteProvider(Stream(
            Tick(99.99m, 100.01m, T0.AddSeconds(30)),
            Tick(99.50m, 99.52m, T0.AddMinutes(1))), "TEST.SYM", M1, M1);

        await provider.GetQuoteAsync(Candle(time: T0), CancellationToken.None);
        var first = await provider.GetCandleTicksAsync(T0, CancellationToken.None);
        await provider.GetQuoteAsync(Candle(time: T0.AddMinutes(1)), CancellationToken.None);
        var second = await provider.GetCandleTicksAsync(T0.AddMinutes(1), CancellationToken.None);

        Assert.Equal(new[] { T0.AddSeconds(30) }, first.Select(t => t.Time));
        Assert.Equal(new[] { T0.AddMinutes(1) }, second.Select(t => t.Time));
    }

    [Fact]
    public async Task ReEntryAfterATickExitInTheSameCandleIsNeverTimestampedBeforeThatExit()
    {
        var ticks = new[]
        {
            Tick(99.99m, 100.01m, T0.AddSeconds(30)),
            Tick(98.90m, 98.92m, T0.AddSeconds(70)),    // stop hit at 10:01:10
            Tick(99.99m, 100.01m, T0.AddSeconds(110))   // snapshot of the same candle
        };
        await using var provider = new TickQuoteProvider(Stream(ticks), "TEST.SYM", M1, M1);

        var result = await new HistoricalTradeLifecycle().RunAsync(
            Stream(Candle(time: T0), Candle(time: T0.AddMinutes(1))),
            Spec(),
            new HistoricalBacktestOptions(0m, 0m),
            (candle, spec, _) => ValueTask.FromResult(new HistoricalBacktestEvent(
                spec.Symbol, candle.Time, DecisionStatus.Approved, "TEST_APPROVED",
                Intent(entry: 100m, stop: 99m) with { CreatedAt = candle.Time })),
            provider.GetQuoteAsync,
            _ => "TEST_SESSION",
            provider.GetCandleTicksAsync);

        var exited = Assert.Single(result.ClosedTrades);
        Assert.Equal(T0.AddSeconds(70), exited.ExitTime);
        Assert.NotNull(result.OpenPosition);
        Assert.True(result.OpenPosition.OpenedAt >= exited.ExitTime,
            $"Re-entry at {result.OpenPosition.OpenedAt:O} precedes the exit at {exited.ExitTime:O}.");
    }

    [Fact]
    public async Task CandleWithoutNewTicksStillChecksTheSnapshotLikeTheDefaultMode()
    {
        var result = await new HistoricalTradeLifecycle().RunAsync(
            Stream(Candle(time: T0), Candle(time: T0.AddMinutes(1))),
            Spec(),
            new HistoricalBacktestOptions(0m, 0m),
            EnterOnFirstCandle(Intent(entry: 100m, stop: 99m)),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(candle.Time == T0
                ? new HistoricalQuote("TEST.SYM", 99.99m, 100.01m, candle.Time)
                : new HistoricalQuote("TEST.SYM", 98.90m, 98.92m, candle.Time)),
            _ => "TEST_SESSION",
            (_, _) => ValueTask.FromResult<IReadOnlyList<QuoteTick>>(Array.Empty<QuoteTick>()));

        var trade = Assert.Single(result.ClosedTrades);
        Assert.Equal("StopLoss", trade.ExitReason);
        Assert.Equal(T0.AddMinutes(1), trade.ExitTime);
    }

    [Fact]
    public async Task ExitTicksGoingBackInTimeAcrossCandlesFailClosed()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => new HistoricalTradeLifecycle().RunAsync(
            Stream(Candle(time: T0), Candle(time: T0.AddMinutes(1))),
            Spec(),
            new HistoricalBacktestOptions(0m, 0m),
            EnterOnFirstCandle(Intent(entry: 100m, stop: 99m)),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(
                new HistoricalQuote("TEST.SYM", 99.99m, 100.01m, candle.Time)),
            _ => "TEST_SESSION",
            (time, _) => ValueTask.FromResult<IReadOnlyList<QuoteTick>>(time == T0
                ? new[] { Tick(99.99m, 100.01m, T0.AddSeconds(50)) }
                : new[] { Tick(99.99m, 100.01m, T0.AddSeconds(40)) })));
    }

    private static async Task<HistoricalBacktestResult> RunAsync(
        QuoteTick[] ticks, TradeIntent intent, bool tickExits)
    {
        await using var provider = new TickQuoteProvider(Stream(ticks), "TEST.SYM", M1, M1);
        var lifecycle = new HistoricalTradeLifecycle();
        var candles = Stream(Candle(time: T0), Candle(time: T0.AddMinutes(1)));
        var options = new HistoricalBacktestOptions(0m, 0m);

        return tickExits
            ? await lifecycle.RunAsync(candles, Spec(), options, EnterOnFirstCandle(intent),
                provider.GetQuoteAsync, _ => "TEST_SESSION", provider.GetCandleTicksAsync)
            : await lifecycle.RunAsync(candles, Spec(), options, EnterOnFirstCandle(intent),
                provider.GetQuoteAsync, _ => "TEST_SESSION");
    }

    private static Func<Candle, InstrumentSpecification, CancellationToken, ValueTask<HistoricalBacktestEvent>>
        EnterOnFirstCandle(TradeIntent intent) =>
        (candle, spec, _) => ValueTask.FromResult(candle.Time == T0
            ? new HistoricalBacktestEvent(spec.Symbol, candle.Time, DecisionStatus.Approved, "TEST_APPROVED",
                intent with { CreatedAt = candle.Time })
            : new HistoricalBacktestEvent(spec.Symbol, candle.Time, DecisionStatus.NoTrade, "TEST_NO_TRADE"));

    private static IAsyncEnumerable<T> Stream<T>(params T[] items) => StreamCore(items);

    private static async IAsyncEnumerable<T> StreamCore<T>(
        T[] items,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var item in items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return item;
            await Task.Yield();
        }
    }
}
