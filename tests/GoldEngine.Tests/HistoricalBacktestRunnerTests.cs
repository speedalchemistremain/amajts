using System.Runtime.CompilerServices;
using GoldEngine.Core;
using GoldEngine.MarketData;
using static GoldEngine.Tests.TestData;

namespace GoldEngine.Tests;

public sealed class HistoricalBacktestRunnerTests
{
    private readonly HistoricalBacktestRunner _runner = new();

    [Fact]
    public async Task ProcessesCandlesSequentiallyWithExplicitQuotesAndEvents()
    {
        var candles = new[] { Candle(time: T0), Candle(time: T0.AddMinutes(1)) };
        var observed = new List<DateTimeOffset>();
        var callbacks = 0;

        var count = await _runner.RunAsync(
            Stream(candles),
            Spec(),
            (candle, spec, _) =>
            {
                callbacks++;
                Assert.Equal("TEST.SYM", spec.Symbol);
                return ValueTask.FromResult(new HistoricalBacktestEvent(
                    spec.Symbol, candle.Time, DecisionStatus.NoTrade, "TEST_NO_TRADE"));
            },
            (candle, _) =>
            {
                observed.Add(candle.Time);
                return ValueTask.FromResult<HistoricalQuote?>(
                    new HistoricalQuote("TEST.SYM", 99.99m, 100.01m, candle.Time));
            },
            (backtestEvent, quote, spec, _) =>
            {
                Assert.Equal(backtestEvent.Time, quote.Time);
                Assert.Equal(spec.Symbol, quote.Symbol);
                return ValueTask.CompletedTask;
            });

        Assert.Equal(2, count);
        Assert.Equal(2, callbacks);
        Assert.Equal(candles.Select(c => c.Time), observed);
    }

    [Fact]
    public async Task MissingQuoteFailsClosedBeforeStrategyCallback()
    {
        var strategyCalls = 0;

        await Assert.ThrowsAsync<InvalidDataException>(() => _runner.RunAsync(
            Stream(Candle(time: T0)),
            Spec(),
            (candle, spec, _) =>
            {
                strategyCalls++;
                return ValueTask.FromResult(new HistoricalBacktestEvent(
                    spec.Symbol, candle.Time, DecisionStatus.NoTrade, "TEST"));
            },
            (_, _) => ValueTask.FromResult<HistoricalQuote?>(null),
            (_, _, _, _) => ValueTask.CompletedTask));

        Assert.Equal(0, strategyCalls);
    }

    [Fact]
    public async Task RejectsQuoteWithMismatchedSymbol()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => _runner.RunAsync(
            Stream(Candle(time: T0)),
            Spec(),
            (candle, spec, _) => ValueTask.FromResult(new HistoricalBacktestEvent(
                spec.Symbol, candle.Time, DecisionStatus.NoTrade, "TEST")),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(
                new HistoricalQuote("OTHER", 99m, 100m, candle.Time)),
            (_, _, _, _) => ValueTask.CompletedTask));
    }

    [Fact]
    public async Task RejectsQuoteWithMismatchedTimestamp()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => _runner.RunAsync(
            Stream(Candle(time: T0)),
            Spec(),
            (candle, spec, _) => ValueTask.FromResult(new HistoricalBacktestEvent(
                spec.Symbol, candle.Time, DecisionStatus.NoTrade, "TEST")),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(
                new HistoricalQuote("TEST.SYM", 99m, 100m, candle.Time.AddSeconds(1))),
            (_, _, _, _) => ValueTask.CompletedTask));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(101, 100)]
    public async Task RejectsInvalidBidAsk(decimal bid, decimal ask)
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => _runner.RunAsync(
            Stream(Candle(time: T0)),
            Spec(),
            (candle, spec, _) => ValueTask.FromResult(new HistoricalBacktestEvent(
                spec.Symbol, candle.Time, DecisionStatus.NoTrade, "TEST")),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(
                new HistoricalQuote("TEST.SYM", bid, ask, candle.Time)),
            (_, _, _, _) => ValueTask.CompletedTask));
    }

    [Fact]
    public async Task RejectsInvalidInstrumentSpecification()
    {
        var invalid = Spec() with { TickSize = 0m };

        await Assert.ThrowsAsync<ArgumentException>(() => _runner.RunAsync(
            Stream(Candle(time: T0)),
            invalid,
            (candle, spec, _) => ValueTask.FromResult(new HistoricalBacktestEvent(
                spec.Symbol, candle.Time, DecisionStatus.NoTrade, "TEST")),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(
                new HistoricalQuote("TEST.SYM", 99m, 100m, candle.Time)),
            (_, _, _, _) => ValueTask.CompletedTask));
    }

    [Fact]
    public async Task RejectsOutOfOrderCandlesWithoutSorting()
    {
        var received = new List<DateTimeOffset>();
        var candles = new[] { Candle(time: T0.AddMinutes(1)), Candle(time: T0) };

        await Assert.ThrowsAsync<InvalidDataException>(() => _runner.RunAsync(
            Stream(candles),
            Spec(),
            (candle, spec, _) =>
            {
                received.Add(candle.Time);
                return ValueTask.FromResult(new HistoricalBacktestEvent(
                    spec.Symbol, candle.Time, DecisionStatus.NoTrade, "TEST"));
            },
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(
                new HistoricalQuote("TEST.SYM", 99m, 100m, candle.Time)),
            (_, _, _, _) => ValueTask.CompletedTask));

        Assert.Equal(new[] { T0.AddMinutes(1) }, received);
    }

    [Fact]
    public async Task RejectsApprovedIntentWithInvalidEventTimestamp()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => _runner.RunAsync(
            Stream(Candle(time: T0)),
            Spec(),
            (candle, spec, _) => ValueTask.FromResult(new HistoricalBacktestEvent(
                spec.Symbol,
                candle.Time,
                DecisionStatus.Approved,
                "TEST_APPROVED",
                new TradeIntent(spec.Symbol, TradeSide.Buy, 100m, 99m, null, 0.1m,
                    candle.Time.AddSeconds(1), "TEST", "Synthetic fixture"))),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(
                new HistoricalQuote("TEST.SYM", 99m, 100m, candle.Time)),
            (_, _, _, _) => ValueTask.CompletedTask));
    }

    [Fact]
    public async Task OnEventIsAwaitedBeforeNextQuoteIsRequested()
    {
        var sequence = new List<string>();
        var candles = new[] { Candle(time: T0), Candle(time: T0.AddMinutes(1)) };

        await _runner.RunAsync(
            Stream(candles),
            Spec(),
            (candle, spec, _) =>
            {
                sequence.Add($"strategy:{candle.Time.Minute}");
                return ValueTask.FromResult(new HistoricalBacktestEvent(
                    spec.Symbol, candle.Time, DecisionStatus.NoTrade, "TEST"));
            },
            (candle, _) =>
            {
                sequence.Add($"quote:{candle.Time.Minute}");
                return ValueTask.FromResult<HistoricalQuote?>(
                    new HistoricalQuote("TEST.SYM", 99m, 100m, candle.Time));
            },
            async (backtestEvent, _, _, _) =>
            {
                sequence.Add($"event-start:{backtestEvent.Time.Minute}");
                await Task.Yield();
                sequence.Add($"event-end:{backtestEvent.Time.Minute}");
            });

        Assert.Equal(new[]
        {
            "quote:0", "strategy:0", "event-start:0", "event-end:0",
            "quote:1", "strategy:1", "event-start:1", "event-end:1"
        }, sequence);
    }

    [Fact]
    public async Task CancellationIsPropagated()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _runner.RunAsync(
            Stream(Candle(time: T0)),
            Spec(),
            (candle, spec, _) => ValueTask.FromResult(new HistoricalBacktestEvent(
                spec.Symbol, candle.Time, DecisionStatus.NoTrade, "TEST")),
            (candle, _) => ValueTask.FromResult<HistoricalQuote?>(
                new HistoricalQuote("TEST.SYM", 99m, 100m, candle.Time)),
            (_, _, _, _) => ValueTask.CompletedTask,
            cts.Token));
    }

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
