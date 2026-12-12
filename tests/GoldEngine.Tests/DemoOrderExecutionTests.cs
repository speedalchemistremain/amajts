using GoldEngine.Core;
using GoldEngine.LiveExecution;

namespace GoldEngine.Tests;

public sealed class DemoOrderExecutorTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);

    private static readonly InstrumentSpecification Spec = new(
        "TEST.SYM", 100m, 0.01m, 1m, 0.01m, 0.01m, AccountCurrency: "USD", MaximumVolume: 100m);

    private static readonly DemoOrderLimits Limits = new(0.05m, 1, 50m, 10, 7_310_001);

    private readonly string _journal = Path.Combine(Path.GetTempPath(), $"goldengine-journal-{Guid.NewGuid():N}.jsonl");

    public void Dispose()
    {
        if (File.Exists(_journal))
            File.Delete(_journal);
    }

    [Fact]
    public async Task SendsAnApprovedIntentWithTheLimitsMagicAndDeviationAndJournalsIt()
    {
        var transport = new FakeTransport();
        var executor = new DemoOrderExecutor(transport, Limits, () => false, new DemoOrderJournal(_journal));

        var outcome = await executor.ExecuteAsync(Buy(), Spec, CancellationToken.None);

        Assert.True(outcome.Sent);
        Assert.Null(outcome.RejectionReason);
        var order = Assert.Single(transport.Sent);
        Assert.Equal(new DemoMarketOrder("TEST.SYM", TradeSide.Buy, 0.05m, 99.50m, 100.50m, 7_310_001, 10, "TEST"), order);
        var line = Assert.Single(await File.ReadAllLinesAsync(_journal));
        Assert.Contains("\"outcome\":\"sent\"", line);
        Assert.Contains("\"deal\":11", line);
    }

    [Fact]
    public async Task ARejectedIntentIsNeverSentButIsJournaled()
    {
        var transport = new FakeTransport { Account = new DemoAccountState(AccountMode.Real, "USD", 1m, 1m) };
        var executor = new DemoOrderExecutor(transport, Limits, () => false, new DemoOrderJournal(_journal));

        var outcome = await executor.ExecuteAsync(Buy(), Spec, CancellationToken.None);

        Assert.False(outcome.Sent);
        Assert.Contains("demo", outcome.RejectionReason);
        Assert.Empty(transport.Sent);
        Assert.Contains("\"outcome\":\"rejected\"", Assert.Single(await File.ReadAllLinesAsync(_journal)));
    }

    [Fact]
    public async Task TheKillSwitchIsReadForEveryOrder()
    {
        var killed = false;
        var transport = new FakeTransport();
        var executor = new DemoOrderExecutor(transport, Limits, () => killed, new DemoOrderJournal(_journal));

        await executor.ExecuteAsync(Buy(), Spec, CancellationToken.None);
        killed = true;
        var second = await executor.ExecuteAsync(Buy(), Spec, CancellationToken.None);

        Assert.Single(transport.Sent);
        Assert.Contains("kill switch", second.RejectionReason);
    }

    [Fact]
    public async Task ASendFailureIsJournaledAndRethrown()
    {
        var transport = new FakeTransport { SendFailure = new InvalidOperationException("order_check rejected") };
        var executor = new DemoOrderExecutor(transport, Limits, () => false, new DemoOrderJournal(_journal));

        await Assert.ThrowsAsync<InvalidOperationException>(() => executor.ExecuteAsync(Buy(), Spec, CancellationToken.None));

        Assert.Contains("\"outcome\":\"failed\"", Assert.Single(await File.ReadAllLinesAsync(_journal)));
    }

    [Fact]
    public async Task CloseAllClosesOnlyThisEnginesPositionsEvenWithTheKillSwitchOn()
    {
        var transport = new FakeTransport
        {
            Positions = [Position(1), Position(2)]
        };
        var executor = new DemoOrderExecutor(transport, Limits, () => true, new DemoOrderJournal(_journal));

        var results = await executor.CloseAllAsync("TEST.SYM", CancellationToken.None);

        Assert.Equal(2, results.Count);
        Assert.Equal([1L, 2L], transport.Closed);
        Assert.Equal(2, (await File.ReadAllLinesAsync(_journal)).Length);
    }

    [Fact]
    public async Task CloseAllRefusesANonDemoAccount()
    {
        var transport = new FakeTransport
        {
            Account = new DemoAccountState(AccountMode.Real, "USD", 1m, 1m),
            Positions = [Position(1)]
        };
        var executor = new DemoOrderExecutor(transport, Limits, () => false, new DemoOrderJournal(_journal));

        await Assert.ThrowsAsync<InvalidOperationException>(() => executor.CloseAllAsync("TEST.SYM", CancellationToken.None));
        Assert.Empty(transport.Closed);
    }

    [Fact]
    public async Task AJournalFailureAfterASendStillReportsTheSentOrder()
    {
        var transport = new FakeTransport();
        var badJournal = new DemoOrderJournal(Path.Combine(_journal + ".missing-dir", "orders.jsonl"));
        var executor = new DemoOrderExecutor(transport, Limits, () => false, badJournal);

        var outcome = await executor.ExecuteAsync(Buy(), Spec, CancellationToken.None);

        Assert.True(outcome.Sent);
        Assert.Equal(11, outcome.Result!.Deal);
        Assert.NotNull(outcome.JournalWarning);
        Assert.Single(transport.Sent);
    }

    [Fact]
    public async Task ASendWithoutAnAnswerIsJournaledAsUnknown()
    {
        var transport = new FakeTransport { SendFailure = new TimeoutException("no answer") };
        var executor = new DemoOrderExecutor(transport, Limits, () => false, new DemoOrderJournal(_journal));

        await Assert.ThrowsAsync<TimeoutException>(() => executor.ExecuteAsync(Buy(), Spec, CancellationToken.None));

        Assert.Contains("\"outcome\":\"unknown\"", Assert.Single(await File.ReadAllLinesAsync(_journal)));
    }

    [Fact]
    public async Task ConcurrentIntentsAreCheckedAndSentOneAtATime()
    {
        var transport = new FakeTransport { RiskFollowsSends = true, SendDelay = TimeSpan.FromMilliseconds(100) };
        var executor = new DemoOrderExecutor(transport, Limits, () => false, new DemoOrderJournal(_journal));

        var outcomes = await Task.WhenAll(
            executor.ExecuteAsync(Buy(), Spec, CancellationToken.None),
            executor.ExecuteAsync(Buy(), Spec, CancellationToken.None));

        Assert.Single(transport.Sent);
        Assert.Single(outcomes, outcome => outcome.Sent);
    }

    [Fact]
    public async Task CloseAllTriesEveryPositionAndJournalsFailures()
    {
        var transport = new FakeTransport { Positions = [Position(1), Position(2), Position(3)], FailClose = 2 };
        var executor = new DemoOrderExecutor(transport, Limits, () => false, new DemoOrderJournal(_journal));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            executor.CloseAllAsync("TEST.SYM", CancellationToken.None));

        Assert.Equal([1L, 2L, 3L], transport.CloseAttempts);
        Assert.Contains("1 of 3", error.Message);
        var lines = await File.ReadAllLinesAsync(_journal);
        Assert.Equal(3, lines.Length);
        Assert.Single(lines, line => line.Contains("\"outcome\":\"failed\""));
    }

    [Fact]
    public void InvalidLimitsAreRejectedUpFront() =>
        Assert.Throws<ArgumentException>(() => new DemoOrderExecutor(
            new FakeTransport(), Limits with { MaxVolume = 0m }, () => false, new DemoOrderJournal(_journal)));

    private static TradeIntent Buy() =>
        new("TEST.SYM", TradeSide.Buy, 100.00m, 99.50m, 100.50m, 0.05m, T0, "TEST", "Test intent.");

    private static DemoPosition Position(long ticket) =>
        new(ticket, "TEST.SYM", TradeSide.Buy, 0.01m, 100m, 99m, 101m, -1m);

    private sealed class FakeTransport : IDemoTradeTransport
    {
        public DemoAccountState Account { get; init; } = new(AccountMode.Demo, "USD", 1000m, 1000m);
        public DemoRiskState Risk { get; init; } = new(0m, 0m, 0);
        public IReadOnlyList<DemoPosition> Positions { get; init; } = [];
        public Exception? SendFailure { get; init; }
        public bool RiskFollowsSends { get; init; }
        public TimeSpan SendDelay { get; init; }
        public long FailClose { get; init; }
        public List<DemoMarketOrder> Sent { get; } = [];
        public List<long> Closed { get; } = [];
        public List<long> CloseAttempts { get; } = [];

        public Task ConnectAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public Task<DemoAccountState> GetAccountAsync(CancellationToken cancellationToken) => Task.FromResult(Account);
        public async Task<DemoRiskState> GetRiskStateAsync(string symbol, long magic, CancellationToken cancellationToken)
        {
            await Task.Yield();
            return RiskFollowsSends ? Risk with { OpenPositions = Sent.Count } : Risk;
        }

        public Task<IReadOnlyList<DemoPosition>> GetPositionsAsync(string symbol, long magic, CancellationToken cancellationToken) =>
            Task.FromResult(Positions);

        public async Task<DemoOrderResult> SendMarketAsync(DemoMarketOrder order, CancellationToken cancellationToken)
        {
            if (SendFailure is not null)
                throw SendFailure;
            if (SendDelay > TimeSpan.Zero)
                await Task.Delay(SendDelay, cancellationToken);
            Sent.Add(order);
            return new DemoOrderResult(10009, 11, 22, 100.02m, order.Volume, "done");
        }

        public Task<DemoOrderResult> ClosePositionAsync(long ticket, long magic, int deviation, CancellationToken cancellationToken)
        {
            CloseAttempts.Add(ticket);
            if (ticket == FailClose)
                throw new InvalidOperationException("close rejected");
            Closed.Add(ticket);
            return Task.FromResult(new DemoOrderResult(10009, 30 + ticket, 40 + ticket, 100m, 0.01m, "done"));
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}

public sealed class Mt5DemoTradeProcessTransportTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"goldengine-demo-trade-{Guid.NewGuid():N}");

    public Mt5DemoTradeProcessTransportTests() => Directory.CreateDirectory(_folder);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private const string FakeWorker = """
        import json
        import sys

        def emit(value):
            print(json.dumps(value), flush=True)

        sent = []
        for line in sys.stdin:
            request = json.loads(line)
            op = request.get("op")
            if op == "initialize":
                emit({"type": "ready"})
            elif op == "account":
                emit({"type": "account", "mode": "demo", "currency": "USD", "balance": 1000.5, "equity": 990.25})
            elif op == "risk_state" and request["symbol"] != "WRONG.TYPE":
                emit({"type": "risk_state", "realizedToday": -3.5, "floating": 1.25, "openPositions": 1})
            elif op == "positions":
                emit({"type": "positions", "positions": [{"ticket": 5, "symbol": "TEST.SYM", "side": "sell",
                      "volume": 0.02, "priceOpen": 100.1, "sl": 100.6, "tp": 0.0, "profit": -0.4}]})
            elif op == "send_market":
                if request["sl"] <= 0 or request["magic"] != 7310001:
                    emit({"type": "error", "message": "bad request"})
                else:
                    emit({"type": "order_result", "retcode": 10010 if request["volume"] > 0.01 else 10009,
                          "deal": 11, "order": 22, "price": 100.02, "volume": 0.01, "comment": request["side"],
                          "partial": request["volume"] > 0.01})
            elif op == "risk_state" and request["symbol"] == "WRONG.TYPE":
                emit({"type": "positions", "positions": []})
            elif op == "close_position":
                emit({"type": "error", "message": "No open position %d with this engine's magic number." % request["ticket"]})
            elif op == "hang":
                pass
        """;

    [Fact]
    public async Task ReadsAccountRiskAndPositionsAndSendsOrders()
    {
        await using var transport = await ConnectAsync(FakeWorker);

        Assert.Equal(new DemoAccountState(AccountMode.Demo, "USD", 1000.5m, 990.25m),
            await transport.GetAccountAsync(CancellationToken.None));
        Assert.Equal(new DemoRiskState(-3.5m, 1.25m, 1),
            await transport.GetRiskStateAsync("TEST.SYM", 7_310_001, CancellationToken.None));
        var position = Assert.Single(await transport.GetPositionsAsync("TEST.SYM", 7_310_001, CancellationToken.None));
        Assert.Equal(new DemoPosition(5, "TEST.SYM", TradeSide.Sell, 0.02m, 100.1m, 100.6m, null, -0.4m), position);

        var result = await transport.SendMarketAsync(
            new DemoMarketOrder("TEST.SYM", TradeSide.Buy, 0.01m, 99.5m, null, 7_310_001, 10, "TEST"),
            CancellationToken.None);
        Assert.Equal(new DemoOrderResult(10009, 11, 22, 100.02m, 0.01m, "buy"), result);
    }

    [Fact]
    public async Task APartialFillIsReported()
    {
        await using var transport = await ConnectAsync(FakeWorker);

        var result = await transport.SendMarketAsync(
            new DemoMarketOrder("TEST.SYM", TradeSide.Buy, 0.02m, 99.5m, null, 7_310_001, 10, "TEST"),
            CancellationToken.None);

        Assert.True(result.Partial);
        Assert.Equal(0.01m, result.Volume);
    }

    [Fact]
    public async Task AnUnexpectedResponseStopsTheWorkerSoNoLaterRequestReadsAStaleLine()
    {
        await using var transport = await ConnectAsync(FakeWorker);

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            transport.GetRiskStateAsync("WRONG.TYPE", 7_310_001, CancellationToken.None));

        await Assert.ThrowsAsync<InvalidOperationException>(() => transport.GetAccountAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ACancelledOrderStopsTheWorker()
    {
        var worker = FakeWorker.Replace("elif op == \"send_market\":", "elif op == \"send_market_disabled\":")
            .Replace("elif op == \"hang\":", "elif op == \"send_market\":");
        await using var transport = await ConnectAsync(worker);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => transport.SendMarketAsync(
            new DemoMarketOrder("TEST.SYM", TradeSide.Buy, 0.01m, 99.5m, null, 7_310_001, 10, "TEST"), cancel.Token));

        await Assert.ThrowsAsync<InvalidOperationException>(() => transport.GetAccountAsync(CancellationToken.None));
    }

    [Fact]
    public async Task WorkerErrorsSurfaceAsInvalidOperation()
    {
        await using var transport = await ConnectAsync(FakeWorker);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            transport.ClosePositionAsync(9, 7_310_001, 10, CancellationToken.None));
        Assert.Contains("No open position 9", error.Message);
    }

    [Fact]
    public async Task AnUnansweredOrderTimesOutAsUnknownAndStopsTheWorker()
    {
        var worker = FakeWorker.Replace("elif op == \"send_market\":", "elif op == \"send_market_disabled\":")
            .Replace("elif op == \"hang\":", "elif op == \"send_market\":");
        await using var transport = await ConnectAsync(worker, requestTimeoutSeconds: 1);

        var error = await Assert.ThrowsAsync<TimeoutException>(() => transport.SendMarketAsync(
            new DemoMarketOrder("TEST.SYM", TradeSide.Buy, 0.01m, 99.5m, null, 7_310_001, 10, "TEST"),
            CancellationToken.None));

        Assert.Contains("unknown", error.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => transport.GetAccountAsync(CancellationToken.None));
    }

    private async Task<Mt5DemoTradeProcessTransport> ConnectAsync(string script, int requestTimeoutSeconds = 30)
    {
        var path = Path.Combine(_folder, "fake_demo_worker.py");
        await File.WriteAllTextAsync(path, script);
        var transport = new Mt5DemoTradeProcessTransport(
            new Mt5DemoTradeOptions("python", path, RequestTimeoutSeconds: requestTimeoutSeconds));
        await transport.ConnectAsync(CancellationToken.None);
        return transport;
    }
}
