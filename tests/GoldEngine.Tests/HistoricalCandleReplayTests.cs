using System.Runtime.CompilerServices;
using GoldEngine.Core;
using GoldEngine.MarketData;
using static GoldEngine.Tests.TestData;

namespace GoldEngine.Tests;

public sealed class HistoricalCandleReplayTests
{
    private readonly HistoricalCandleReplay _replay = new();

    [Fact]
    public async Task ReplaysValidCandlesSequentiallyInSourceOrder()
    {
        var candles = new[]
        {
            Candle(time: T0),
            Candle(time: T0.AddMinutes(1), close: 100.6m),
            Candle(time: T0.AddMinutes(2), close: 100.7m)
        };
        var received = new List<Candle>();

        var count = await _replay.ReplayAsync(
            Stream(candles),
            (candle, _) =>
            {
                received.Add(candle);
                return ValueTask.CompletedTask;
            });

        Assert.Equal(candles.Length, count);
        Assert.Equal(candles, received);
    }

    [Fact]
    public async Task RejectsInvalidCandleAndDoesNotDeliverIt()
    {
        var valid = Candle(time: T0);
        var invalid = Candle(open: 100m, high: 99m, low: 98m, close: 99m, time: T0.AddMinutes(1));
        var received = new List<Candle>();

        await Assert.ThrowsAsync<InvalidDataException>(() => _replay.ReplayAsync(
            Stream(valid, invalid),
            (candle, _) =>
            {
                received.Add(candle);
                return ValueTask.CompletedTask;
            }));

        Assert.Equal(new[] { valid }, received);
    }

    [Fact]
    public async Task RejectsDuplicateTimestamp()
    {
        var first = Candle(time: T0);
        var duplicate = Candle(time: T0);
        var received = new List<Candle>();

        await Assert.ThrowsAsync<InvalidDataException>(() => _replay.ReplayAsync(
            Stream(first, duplicate),
            (candle, _) =>
            {
                received.Add(candle);
                return ValueTask.CompletedTask;
            }));

        Assert.Equal(new[] { first }, received);
    }

    [Fact]
    public async Task RejectsOutOfOrderTimestampWithoutSortingSource()
    {
        var later = Candle(time: T0.AddMinutes(2));
        var earlier = Candle(time: T0.AddMinutes(1));
        var received = new List<Candle>();

        await Assert.ThrowsAsync<InvalidDataException>(() => _replay.ReplayAsync(
            Stream(later, earlier),
            (candle, _) =>
            {
                received.Add(candle);
                return ValueTask.CompletedTask;
            }));

        Assert.Equal(new[] { later }, received);
    }

    [Fact]
    public async Task PropagatesConsumerFailure()
    {
        var expected = new InvalidOperationException("consumer failed");
        var calls = 0;

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _replay.ReplayAsync(
                Stream(Candle(time: T0), Candle(time: T0.AddMinutes(1))),
                (_, _) =>
                {
                    calls++;
                    return ValueTask.FromException(expected);
                }));

        Assert.Same(expected, actual);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task HonorsCancellationBeforeStartingReplay()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _replay.ReplayAsync(
                Stream(Candle(time: T0)),
                (_, _) => ValueTask.CompletedTask,
                cancellation.Token));
    }

    [Fact]
    public async Task EmptySourceReturnsZero()
    {
        var count = await _replay.ReplayAsync(
            Stream(),
            (_, _) => ValueTask.CompletedTask);

        Assert.Equal(0, count);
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
