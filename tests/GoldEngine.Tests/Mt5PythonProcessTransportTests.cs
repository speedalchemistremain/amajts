// 📡 free trading signals — daily picks: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.MT5;

namespace GoldEngine.Tests;

public sealed class Mt5PythonProcessTransportTests
{
    [Fact]
    public async Task ProcessBridgeReadsMetadataAndOnlyCompletedCandles()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"gold-engine-mt5-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        var worker = Path.Combine(folder, "fake_worker.py");
        await File.WriteAllTextAsync(worker, """
            import json
            import sys

            def emit(value):
                print(json.dumps(value), flush=True)

            for line in sys.stdin:
                request = json.loads(line)
                op = request.get("op")
                if op == "initialize":
                    emit({"type": "ready"})
                elif op == "symbol_info":
                    emit({
                        "type": "instrument", "symbol": "TEST.SYM",
                        "contractSize": 100, "tickSize": 0.01, "tickValue": 1,
                        "minimumVolume": 0.01, "volumeStep": 0.01, "maximumVolume": 10,
                        "stopsLevelPoints": 0, "point": 0.01,
                        "accountCurrency": "USD", "tickValueLoss": 1
                    })
                elif op == "subscribe_candles":
                    emit({"type": "subscribed", "symbol": "TEST.SYM", "timeframe": "M1"})
                    emit({"type": "candle", "time": "2026-01-05T10:00:00Z",
                          "open": 100, "high": 101, "low": 99, "close": 100.5, "volume": 2})
                    emit({"type": "candle", "time": "2026-01-05T10:01:00Z",
                          "open": 100.5, "high": 102, "low": 100, "close": 101, "volume": 3})
                    for next_line in sys.stdin:
                        if json.loads(next_line).get("op") == "unsubscribe":
                            emit({"type": "unsubscribed"})
                            break
            """);

        try
        {
            await using var transport = new Mt5PythonProcessTransport(
                new Mt5PythonTransportOptions("python", worker));

            await transport.ConnectAsync(CancellationToken.None);
            var spec = await transport.GetInstrumentSpecificationAsync("TEST.SYM", CancellationToken.None);
            Assert.True(spec.IsValid);
            Assert.Equal(100m, spec.ContractSize);
            Assert.Equal("USD", spec.AccountCurrency);

            var candles = new List<Candle>();
            await foreach (var candle in transport.SubscribeCandlesAsync("TEST.SYM", "M1", CancellationToken.None))
            {
                candles.Add(candle);
                if (candles.Count == 2)
                    break;
            }

            Assert.Equal(2, candles.Count);
            Assert.Equal(DateTimeOffset.Parse("2026-01-05T10:00:00Z"), candles[0].Time);
            Assert.Equal(DateTimeOffset.Parse("2026-01-05T10:01:00Z"), candles[1].Time);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private const string FakeTickWorker = """
        import json
        import sys

        def emit(value):
            print(json.dumps(value), flush=True)

        for line in sys.stdin:
            request = json.loads(line)
            op = request.get("op")
            if op == "initialize":
                emit({"type": "ready"})
            elif op == "symbol_info":
                emit({
                    "type": "instrument", "symbol": request["symbol"],
                    "contractSize": 100, "tickSize": 0.01, "tickValue": 1,
                    "minimumVolume": 0.01, "volumeStep": 0.01,
                    "stopsLevelPoints": 0, "point": 0.01, "accountCurrency": "USD"
                })
            elif op == "copy_ticks":
                mode = request["symbol"]
                start = request["fromMsc"]
                emit({"type": "ticks_begin"})
                emit({"type": "ticks", "timeMsc": [start, start + 250],
                      "bid": [2650.12, 2650.13], "ask": [2650.31, 2650.33]})
                if mode == "CANCEL":
                    if json.loads(sys.stdin.readline()).get("op") == "cancel_ticks":
                        emit({"type": "ticks_cancelled", "count": 2})
                    continue
                emit({"type": "ticks", "timeMsc": [start + 1000],
                      "bid": [2650.10], "ask": [2650.30]})
                emit({"type": "ticks_end", "count": 3 if mode == "FULL" else 99})
            elif op == "cancel_ticks":
                pass
        """;

    [Fact]
    public async Task ProcessBridgeStreamsHistoricalTickBatchesAsExactDecimals()
    {
        await WithWorkerAsync(FakeTickWorker, async transport =>
        {
            var from = DateTimeOffset.Parse("2026-01-05T10:00:00Z");
            var ticks = new List<QuoteTick>();
            await foreach (var tick in transport.GetHistoricalTicksAsync(
                "FULL", from, from.AddMinutes(1), CancellationToken.None))
                ticks.Add(tick);

            Assert.Equal(3, ticks.Count);
            Assert.Equal(from, ticks[0].Time);
            Assert.Equal(from.AddMilliseconds(250), ticks[1].Time);
            Assert.Equal(2650.13m, ticks[1].Bid);
            Assert.Equal(2650.33m, ticks[1].Ask);
            Assert.All(ticks, t => Assert.Equal("FULL", t.Symbol));
        });
    }

    [Fact]
    public async Task StoppingTickDownloadEarlyCancelsWorkerAndKeepsBridgeUsable()
    {
        await WithWorkerAsync(FakeTickWorker, async transport =>
        {
            var from = DateTimeOffset.Parse("2026-01-05T10:00:00Z");
            await foreach (var _ in transport.GetHistoricalTicksAsync(
                "CANCEL", from, from.AddHours(1), CancellationToken.None))
                break;

            var spec = await transport.GetInstrumentSpecificationAsync("TEST.SYM", CancellationToken.None);
            Assert.Equal("TEST.SYM", spec.Symbol);
        });
    }

    [Fact]
    public async Task TickCountMismatchFailsClosed()
    {
        await WithWorkerAsync(FakeTickWorker, async transport =>
        {
            var from = DateTimeOffset.Parse("2026-01-05T10:00:00Z");
            await Assert.ThrowsAsync<InvalidDataException>(async () =>
            {
                await foreach (var _ in transport.GetHistoricalTicksAsync(
                    "BADCOUNT", from, from.AddMinutes(1), CancellationToken.None))
                {
                }
            });
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1441)]
    public void InvalidTickChunksAreRejected(int minutes)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Mt5PythonProcessTransport(
                new Mt5PythonTransportOptions("python", "worker.py", TickChunkMinutes: minutes)));
    }

    private static async Task WithWorkerAsync(string script, Func<Mt5PythonProcessTransport, Task> test)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"gold-engine-mt5-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        var worker = Path.Combine(folder, "fake_worker.py");
        await File.WriteAllTextAsync(worker, script);
        try
        {
            await using var transport = new Mt5PythonProcessTransport(
                new Mt5PythonTransportOptions("python", worker));
            await transport.ConnectAsync(CancellationToken.None);
            await test(transport);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // Simulates mt5.initialize() waiting for a terminal that is not running.
    private const string SilentWorker = """
        import sys
        import time

        sys.stdin.readline()
        time.sleep(3600)
        """;

    [Fact]
    public async Task ConnectTimesOutAndStopsTheWorkerWhenInitializeNeverAnswers()
    {
        await WithSilentWorkerAsync(async worker =>
        {
            await using var transport = new Mt5PythonProcessTransport(
                new Mt5PythonTransportOptions("python", worker, ConnectTimeoutSeconds: 1));
            var clock = System.Diagnostics.Stopwatch.StartNew();

            var exception = await Assert.ThrowsAsync<TimeoutException>(
                () => transport.ConnectAsync(CancellationToken.None));

            // The worker was stopped: the transport is not left half-connected.
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => transport.GetInstrumentSpecificationAsync("TEST.SYM", CancellationToken.None));
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"Took {clock.Elapsed}.");
            Assert.Contains("1 s", exception.Message);
            Assert.Contains("MT5", exception.Message);
        });
    }

    [Fact]
    public async Task CallerCancellationDuringConnectIsNotReportedAsATimeout()
    {
        await WithSilentWorkerAsync(async worker =>
        {
            await using var transport = new Mt5PythonProcessTransport(
                new Mt5PythonTransportOptions("python", worker, ConnectTimeoutSeconds: 120));
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
            var clock = System.Diagnostics.Stopwatch.StartNew();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => transport.ConnectAsync(cancellation.Token));

            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"Took {clock.Elapsed}.");
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(601)]
    public void InvalidConnectTimeoutsAreRejected(int seconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Mt5PythonProcessTransport(
                new Mt5PythonTransportOptions("python", "worker.py", ConnectTimeoutSeconds: seconds)));
    }

    private static async Task WithSilentWorkerAsync(Func<string, Task> test)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"gold-engine-mt5-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        var worker = Path.Combine(folder, "silent_worker.py");
        await File.WriteAllTextAsync(worker, SilentWorker);
        try
        {
            await test(worker);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(99)]
    [InlineData(60_001)]
    public void InvalidPollIntervalsAreRejected(int pollIntervalMilliseconds)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new Mt5PythonProcessTransport(
                new Mt5PythonTransportOptions("python", "worker.py", PollIntervalMilliseconds: pollIntervalMilliseconds)));
    }
}
