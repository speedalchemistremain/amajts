// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using System.Runtime.CompilerServices;
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.MT5;

namespace GoldEngine.Tests;

public sealed class Mt5ReadOnlyAdapterTests
{
    [Fact]
    public async Task ConnectIsIdempotentAndExposesConnectionState()
    {
        var transport = new FakeMarketDataTransport();
        await using var adapter = new Mt5ReadOnlyAdapter(transport);

        Assert.False(adapter.IsConnected);

        await adapter.ConnectAsync(CancellationToken.None);
        await adapter.ConnectAsync(CancellationToken.None);

        Assert.True(adapter.IsConnected);
        Assert.Equal(1, transport.ConnectCalls);
    }

    [Fact]
    public async Task SpecificationCannotBeReadBeforeConnection()
    {
        await using var adapter = new Mt5ReadOnlyAdapter(new FakeMarketDataTransport());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            adapter.GetInstrumentSpecificationAsync("TEST.SYM", CancellationToken.None));
    }

    [Fact]
    public async Task BrokerSpecificationIsReturnedOnlyWhenValidAndForRequestedSymbol()
    {
        var transport = new FakeMarketDataTransport();
        await using var adapter = new Mt5ReadOnlyAdapter(transport);
        await adapter.ConnectAsync(CancellationToken.None);

        var specification = await adapter.GetInstrumentSpecificationAsync(
            "TEST.SYM", CancellationToken.None);

        Assert.Equal("TEST.SYM", specification.Symbol);
        Assert.True(specification.IsValid);
    }

    [Fact]
    public async Task InvalidBrokerSpecificationFailsClosed()
    {
        var transport = new FakeMarketDataTransport
        {
            Specification = new InstrumentSpecification(
                "TEST.SYM", 0m, 0.01m, 1m, 0.01m, 0.01m, AccountCurrency: "ACC")
        };
        await using var adapter = new Mt5ReadOnlyAdapter(transport);
        await adapter.ConnectAsync(CancellationToken.None);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            adapter.GetInstrumentSpecificationAsync("TEST.SYM", CancellationToken.None));
    }

    [Fact]
    public async Task SpecificationForAnotherSymbolFailsClosed()
    {
        var transport = new FakeMarketDataTransport
        {
            Specification = new InstrumentSpecification(
                "OTHER.SYM", 100m, 0.01m, 1m, 0.01m, 0.01m, AccountCurrency: "ACC")
        };
        await using var adapter = new Mt5ReadOnlyAdapter(transport);
        await adapter.ConnectAsync(CancellationToken.None);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            adapter.GetInstrumentSpecificationAsync("TEST.SYM", CancellationToken.None));
    }

    [Fact]
    public async Task CandleSubscriptionPassesThroughValidChronologicalCandles()
    {
        var expected = new[]
        {
            new Candle(TestData.T0, 100m, 101m, 99m, 100.5m, 1m),
            new Candle(TestData.T0.AddMinutes(1), 100.5m, 102m, 100m, 101m, 2m)
        };
        var transport = new FakeMarketDataTransport { Candles = expected };
        await using var adapter = new Mt5ReadOnlyAdapter(transport);
        await adapter.ConnectAsync(CancellationToken.None);

        var actual = new List<Candle>();
        await foreach (var candle in adapter.SubscribeCandlesAsync(
            "TEST.SYM", "M1", CancellationToken.None))
        {
            actual.Add(candle);
        }

        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task InvalidCandleFailsClosed()
    {
        var transport = new FakeMarketDataTransport
        {
            Candles = [new Candle(TestData.T0, 100m, 99m, 101m, 100m, 1m)]
        };
        await using var adapter = new Mt5ReadOnlyAdapter(transport);
        await adapter.ConnectAsync(CancellationToken.None);

        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await foreach (var _ in adapter.SubscribeCandlesAsync(
                "TEST.SYM", "M1", CancellationToken.None))
            {
            }
        });
    }

    [Fact]
    public async Task OutOfOrderCandlesFailClosed()
    {
        var transport = new FakeMarketDataTransport
        {
            Candles =
            [
                new Candle(TestData.T0.AddMinutes(1), 100m, 101m, 99m, 100.5m, 1m),
                new Candle(TestData.T0, 100m, 101m, 99m, 100.5m, 1m)
            ]
        };
        await using var adapter = new Mt5ReadOnlyAdapter(transport);
        await adapter.ConnectAsync(CancellationToken.None);

        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await foreach (var _ in adapter.SubscribeCandlesAsync(
                "TEST.SYM", "M1", CancellationToken.None))
            {
            }
        });
    }

    [Fact]
    public async Task HistoricalTicksAreReturnedInOrderWithinRequestedRange()
    {
        var transport = new FakeMarketDataTransport
        {
            Ticks =
            [
                new QuoteTick("TEST.SYM", 100.00m, 100.02m, TestData.T0),
                new QuoteTick("TEST.SYM", 100.01m, 100.03m, TestData.T0),
                new QuoteTick("TEST.SYM", 100.02m, 100.04m, TestData.T0.AddSeconds(1))
            ]
        };
        await using var adapter = new Mt5ReadOnlyAdapter(transport);
        await adapter.ConnectAsync(CancellationToken.None);

        var ticks = new List<QuoteTick>();
        await foreach (var tick in adapter.GetHistoricalTicksAsync(
            "TEST.SYM", TestData.T0, TestData.T0.AddMinutes(1), CancellationToken.None))
            ticks.Add(tick);

        Assert.Equal(3, ticks.Count);
        Assert.Equal(100.04m, ticks[2].Ask);
    }

    public static TheoryData<string, decimal, decimal, int> InvalidTicks => new()
    {
        { "OTHER.SYM", 100m, 100.02m, 0 },   // wrong symbol
        { "TEST.SYM", 100.02m, 100m, 0 },    // Ask < Bid
        { "TEST.SYM", 0m, 100m, 0 },         // non-positive Bid
        { "TEST.SYM", 100m, 100.02m, -1 },   // before range
        { "TEST.SYM", 100m, 100.02m, 60 },   // at range end (exclusive)
    };

    [Theory]
    [MemberData(nameof(InvalidTicks))]
    public async Task InvalidHistoricalTicksFailClosed(string symbol, decimal bid, decimal ask, int offsetSeconds)
    {
        var transport = new FakeMarketDataTransport
        {
            Ticks = [new QuoteTick(symbol, bid, ask, TestData.T0.AddSeconds(offsetSeconds))]
        };
        await using var adapter = new Mt5ReadOnlyAdapter(transport);
        await adapter.ConnectAsync(CancellationToken.None);

        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await foreach (var _ in adapter.GetHistoricalTicksAsync(
                "TEST.SYM", TestData.T0, TestData.T0.AddMinutes(1), CancellationToken.None))
            {
            }
        });
    }

    [Fact]
    public async Task OutOfOrderHistoricalTicksFailClosed()
    {
        var transport = new FakeMarketDataTransport
        {
            Ticks =
            [
                new QuoteTick("TEST.SYM", 100m, 100.02m, TestData.T0.AddSeconds(2)),
                new QuoteTick("TEST.SYM", 100m, 100.02m, TestData.T0.AddSeconds(1))
            ]
        };
        await using var adapter = new Mt5ReadOnlyAdapter(transport);
        await adapter.ConnectAsync(CancellationToken.None);

        await Assert.ThrowsAsync<InvalidDataException>(async () =>
        {
            await foreach (var _ in adapter.GetHistoricalTicksAsync(
                "TEST.SYM", TestData.T0, TestData.T0.AddMinutes(1), CancellationToken.None))
            {
            }
        });
    }

    [Fact]
    public async Task HistoricalTicksRequireConnectionAndValidRange()
    {
        await using var adapter = new Mt5ReadOnlyAdapter(new FakeMarketDataTransport());

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await foreach (var _ in adapter.GetHistoricalTicksAsync(
                "TEST.SYM", TestData.T0, TestData.T0.AddMinutes(1), CancellationToken.None))
            {
            }
        });

        await adapter.ConnectAsync(CancellationToken.None);
        await Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            await foreach (var _ in adapter.GetHistoricalTicksAsync(
                "TEST.SYM", TestData.T0, TestData.T0, CancellationToken.None))
            {
            }
        });
    }

    [Fact]
    public async Task DisposedAdapterRejectsFurtherUse()
    {
        var adapter = new Mt5ReadOnlyAdapter(new FakeMarketDataTransport());
        await adapter.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            adapter.ConnectAsync(CancellationToken.None));
    }

    private sealed class FakeMarketDataTransport : IReadOnlyMt5MarketDataTransport
    {
        public int ConnectCalls { get; private set; }

        public InstrumentSpecification Specification { get; init; } =
            new("TEST.SYM", 100m, 0.01m, 1m, 0.01m, 0.01m, AccountCurrency: "ACC");

        public IReadOnlyList<Candle> Candles { get; init; } =
        [
            new Candle(TestData.T0, 100m, 101m, 99m, 100.5m, 1m)
        ];

        public IReadOnlyList<QuoteTick> Ticks { get; init; } = [];

        public async IAsyncEnumerable<QuoteTick> GetHistoricalTicksAsync(
            string symbol,
            DateTimeOffset fromUtc,
            DateTimeOffset toUtc,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var tick in Ticks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return tick;
                await Task.Yield();
            }
        }

        public Task ConnectAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ConnectCalls++;
            return Task.CompletedTask;
        }

        public Task<InstrumentSpecification> GetInstrumentSpecificationAsync(
            string symbol,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(Specification);
        }

        public async IAsyncEnumerable<Candle> SubscribeCandlesAsync(
            string symbol,
            string timeframe,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var candle in Candles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return candle;
                await Task.Yield();
            }
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
