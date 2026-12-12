// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using System.Runtime.CompilerServices;
using System.Text;
using GoldEngine.Backtesting;
using GoldEngine.Core;
using GoldEngine.MarketData;
using static GoldEngine.Tests.TestData;

namespace GoldEngine.Tests;

public sealed class HistoricalTickTests
{
    private static readonly TimeSpan M1 = TimeSpan.FromMinutes(1);

    [Fact]
    public async Task TickCsvRoundTripsExactDecimalsAndMilliseconds()
    {
        var ticks = new[]
        {
            new QuoteTick("TEST.SYM", 2650.12m, 2650.31m, T0.AddMilliseconds(5)),
            new QuoteTick("TEST.SYM", 2650.13m, 2650.33m, T0.AddMilliseconds(5)),
            new QuoteTick("TEST.SYM", 2650.10m, 2650.30m, T0.AddSeconds(1))
        };
        using var stream = new MemoryStream();

        var written = await HistoricalTickCsv.WriteAsync(stream, "TEST.SYM", Stream(ticks));
        stream.Position = 0;
        var text = Encoding.UTF8.GetString(stream.ToArray());
        stream.Position = 0;
        var read = await ToListAsync(HistoricalTickCsv.ReadAsync(stream, "TEST.SYM"));

        Assert.Equal(3, written);
        Assert.StartsWith("time,bid,ask\n2026-01-05T10:00:00.005Z,2650.12,2650.31\n", text);
        Assert.Equal(ticks, read);
    }

    [Theory]
    [InlineData("time,bid\n")]
    [InlineData("time,bid,ask\n2026-01-05T10:00:00,100,100.02\n")]
    [InlineData("time,bid,ask\n2026-01-05T10:00:00Z,100.02,100\n")]
    [InlineData("time,bid,ask\n2026-01-05T10:00:00Z,-1,100\n")]
    [InlineData("time,bid,ask\n2026-01-05T10:00:00Z,100,abc\n")]
    [InlineData("time,bid,ask\n2026-01-05T10:00:00Z,100,100.02,1\n")]
    public async Task TickCsvRejectsMalformedInput(string csv)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            ToListAsync(HistoricalTickCsv.ReadAsync(stream, "TEST.SYM")));
    }

    [Fact]
    public async Task TickCsvWriterRejectsBackwardsTimeAndMixedSymbols()
    {
        using var stream = new MemoryStream();
        await Assert.ThrowsAsync<InvalidDataException>(() => HistoricalTickCsv.WriteAsync(
            stream, "TEST.SYM", Stream(
                new QuoteTick("TEST.SYM", 100m, 100.02m, T0.AddSeconds(1)),
                new QuoteTick("TEST.SYM", 100m, 100.02m, T0))));
        await Assert.ThrowsAsync<InvalidDataException>(() => HistoricalTickCsv.WriteAsync(
            new MemoryStream(), "TEST.SYM", Stream(new QuoteTick("OTHER", 100m, 100.02m, T0))));
    }

    [Fact]
    public async Task ProviderUsesLastTickBeforeCandleCloseAndNeverAFutureTick()
    {
        await using var provider = new TickQuoteProvider(Stream(
            new QuoteTick("TEST.SYM", 99.98m, 100.00m, T0.AddSeconds(10)),
            new QuoteTick("TEST.SYM", 100.01m, 100.03m, T0.AddSeconds(59.999)),
            new QuoteTick("TEST.SYM", 105.00m, 105.02m, T0.AddMinutes(1))),   // belongs to next candle
            "TEST.SYM", M1, TimeSpan.FromMinutes(5));

        var first = await provider.GetQuoteAsync(Candle(time: T0), CancellationToken.None);
        Assert.NotNull(first);
        Assert.Equal(100.01m, first.Bid);
        Assert.Equal(100.03m, first.Ask);
        Assert.Equal(T0, first.Time);
        Assert.Equal(T0.AddSeconds(59.999), provider.LastSourceTickTime);

        var second = await provider.GetQuoteAsync(Candle(time: T0.AddMinutes(1)), CancellationToken.None);
        Assert.Equal(105.00m, second!.Bid);
    }

    [Fact]
    public async Task ProviderReturnsNullWhenNoTickOrTickIsTooOld()
    {
        await using var provider = new TickQuoteProvider(Stream(
            new QuoteTick("TEST.SYM", 100m, 100.02m, T0.AddSeconds(30))),
            "TEST.SYM", M1, TimeSpan.FromMinutes(2));

        Assert.Null(await provider.GetQuoteAsync(Candle(time: T0.AddMinutes(-1)), CancellationToken.None));
        Assert.NotNull(await provider.GetQuoteAsync(Candle(time: T0), CancellationToken.None));
        Assert.NotNull(await provider.GetQuoteAsync(Candle(time: T0.AddMinutes(1)), CancellationToken.None));
        // Close at T0+3m; last tick at T0+30s is 2m30s old > 2m allowed.
        Assert.Null(await provider.GetQuoteAsync(Candle(time: T0.AddMinutes(2)), CancellationToken.None));
        Assert.Null(provider.LastSourceTickTime);
    }

    [Fact]
    public async Task ProviderRejectsOutOfOrderTicksWrongSymbolAndRepeatedCandles()
    {
        await using (var provider = new TickQuoteProvider(Stream(
            new QuoteTick("TEST.SYM", 100m, 100.02m, T0.AddSeconds(2)),
            new QuoteTick("TEST.SYM", 100m, 100.02m, T0.AddSeconds(1))),
            "TEST.SYM", M1, M1))
        {
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                provider.GetQuoteAsync(Candle(time: T0), CancellationToken.None).AsTask());
        }

        await using (var provider = new TickQuoteProvider(Stream(
            new QuoteTick("OTHER", 100m, 100.02m, T0)), "TEST.SYM", M1, M1))
        {
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                provider.GetQuoteAsync(Candle(time: T0), CancellationToken.None).AsTask());
        }

        await using (var provider = new TickQuoteProvider(Stream(
            new QuoteTick("TEST.SYM", 100m, 100.02m, T0)), "TEST.SYM", M1, M1))
        {
            await provider.GetQuoteAsync(Candle(time: T0), CancellationToken.None);
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                provider.GetQuoteAsync(Candle(time: T0), CancellationToken.None).AsTask());
        }
    }

    [Fact]
    public async Task RecordedTicksDriveQuoteBasedLifecycleEndToEnd()
    {
        const string ticksCsv = """
            time,bid,ask
            2026-01-05T10:00:30.000Z,99.99,100.01
            2026-01-05T10:01:10.500Z,99.50,99.52
            2026-01-05T10:01:59.900Z,98.99,99.01
            """;
        using var tickStream = new MemoryStream(Encoding.UTF8.GetBytes(ticksCsv.Replace("\r\n", "\n")));
        await using var provider = new TickQuoteProvider(
            HistoricalTickCsv.ReadAsync(tickStream, "TEST.SYM"), "TEST.SYM", M1, M1);

        var result = await new HistoricalTradeLifecycle().RunAsync(
            Stream(Candle(time: T0), Candle(time: T0.AddMinutes(1))),
            Spec(),
            new HistoricalBacktestOptions(0m, 0m),
            (candle, spec, _) => ValueTask.FromResult(candle.Time == T0
                ? new HistoricalBacktestEvent(spec.Symbol, candle.Time, DecisionStatus.Approved, "TEST_APPROVED",
                    Intent(entry: 100m, stop: 99m, volume: 0.10m) with { CreatedAt = candle.Time })
                : new HistoricalBacktestEvent(spec.Symbol, candle.Time, DecisionStatus.NoTrade, "TEST_NO_TRADE")),
            provider.GetQuoteAsync,
            _ => "TEST_SESSION");

        var trade = Assert.Single(result.ClosedTrades);
        Assert.Equal(100.01m, trade.EntryPrice);   // Ask of last tick before first close
        Assert.Equal(98.99m, trade.ExitPrice);     // Bid of last tick before second close
        Assert.Equal("StopLoss", trade.ExitReason);
    }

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

    private static async Task<List<T>> ToListAsync<T>(IAsyncEnumerable<T> source)
    {
        var list = new List<T>();
        await foreach (var item in source)
            list.Add(item);
        return list;
    }
}
