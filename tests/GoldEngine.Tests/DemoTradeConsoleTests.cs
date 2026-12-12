// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using System.Reflection;
using GoldEngine.Core;
using GoldEngine.LiveExecution;
using GoldEngine.Tools.DemoTrade;

namespace GoldEngine.Tests;

public sealed class DemoTradeConsoleTests : IDisposable
{
    private readonly string _journal = Path.Combine(Path.GetTempPath(), $"goldengine-console-journal-{Guid.NewGuid():N}.jsonl");

    public void Dispose()
    {
        if (File.Exists(_journal))
            File.Delete(_journal);
    }

    [Fact]
    public async Task StatusPrintsAccountRiskAndPositionsWithoutSendingAnything()
    {
        var transport = new FakeTransport { Positions = [Position(5)] };

        var (code, output, _) = await RunAsync(transport,
            "status", "--worker", "w.py", "--symbol", "TEST.SYM", "--magic", "7310001");

        Assert.Equal(0, code);
        Assert.Contains("account=Demo currency=USD", output);
        Assert.Contains("realizedToday=-3.5", output);
        Assert.Contains("ticket=5", output);
        Assert.Empty(transport.Closed);
        Assert.True(transport.Connected);
        Assert.True(transport.Disposed);
    }

    [Fact]
    public async Task CloseAllClosesThisEnginesPositionsAndJournalsThem()
    {
        var transport = new FakeTransport { Positions = [Position(5), Position(6)] };

        var (code, output, _) = await RunAsync(transport,
            "close-all", "--worker", "w.py", "--symbol", "TEST.SYM", "--magic", "7310001", "--journal", _journal);

        Assert.Equal(0, code);
        Assert.Equal([5L, 6L], transport.Closed);
        Assert.Contains("closed=2", output);
        Assert.Equal(2, (await File.ReadAllLinesAsync(_journal)).Length);
    }

    [Fact]
    public async Task CloseAllOnARealAccountFailsWithoutClosing()
    {
        var transport = new FakeTransport
        {
            Account = new DemoAccountState(AccountMode.Real, "USD", 1m, 1m),
            Positions = [Position(5)]
        };

        var (code, _, error) = await RunAsync(transport,
            "close-all", "--worker", "w.py", "--symbol", "TEST.SYM", "--magic", "7310001", "--journal", _journal);

        Assert.Equal(1, code);
        Assert.Contains("demo", error);
        Assert.Empty(transport.Closed);
    }

    [Fact]
    public async Task CancellationEndsWithExitCodeOne()
    {
        var transport = new FakeTransport { ConnectFailure = new OperationCanceledException() };

        var (code, _, error) = await RunAsync(transport,
            "status", "--worker", "w.py", "--symbol", "TEST.SYM", "--magic", "7310001");

        Assert.Equal(1, code);
        Assert.Contains("cancelled", error);
    }

    [Theory]
    [InlineData("status", "--symbol", "TEST.SYM", "--magic", "1")]
    [InlineData("status", "--worker", "w.py", "--magic", "1")]
    [InlineData("status", "--worker", "w.py", "--symbol", "TEST.SYM", "--magic", "0")]
    [InlineData("close-all", "--worker", "w.py", "--symbol", "TEST.SYM", "--magic", "1")]
    [InlineData("open", "--worker", "w.py", "--symbol", "TEST.SYM", "--magic", "1")]
    [InlineData("status", "--worker", "w.py", "--symbol", "TEST.SYM", "--magic", "1", "--password", "x")]
    public async Task InvalidArgumentsExitWithUsage(params string[] args)
    {
        var transport = new FakeTransport();

        var (code, _, error) = await RunAsync(transport, args);

        Assert.Equal(2, code);
        Assert.Contains("Usage", error);
        Assert.False(transport.Connected);
    }

    [Fact]
    public void OnlyTheDemoConsoleReferencesTheOrderAssemblyAndNeitherReferencesAStrategy()
    {
        var orderAssembly = typeof(DemoOrderExecutor).Assembly.GetName().Name;
        string[] strategyAssemblies =
        [
            "GoldEngine.Strategy", "GoldEngine.Fimathe", "GoldEngine.Costurada", "GoldEngine.Backtesting",
            "GoldEngine.Execution", "GoldEngine.Tools.Backtest"
        ];
        string[] otherProduction =
        [
            "GoldEngine.Core", "GoldEngine.MarketData", "GoldEngine.Fimathe", "GoldEngine.Costurada",
            "GoldEngine.Strategy", "GoldEngine.Risk", "GoldEngine.Execution", "GoldEngine.Accounting",
            "GoldEngine.Backtesting", "GoldEngine.PositionManager", "GoldEngine.MT5", "GoldEngine.Session",
            "GoldEngine.Dashboard", "GoldEngine.Tools.TickExport", "GoldEngine.Tools.Backtest"
        ];

        var leaking = otherProduction
            .Where(name => References(Assembly.Load(name), orderAssembly!))
            .ToArray();
        var wired = new[] { typeof(DemoOrderExecutor).Assembly, typeof(DemoTradeCommand).Assembly }
            .SelectMany(assembly => strategyAssemblies.Where(name => References(assembly, name)))
            .ToArray();

        Assert.Empty(leaking);
        Assert.Empty(wired);
    }

    private static bool References(Assembly assembly, string name) =>
        assembly.GetReferencedAssemblies().Any(reference => reference.Name == name);

    private static async Task<(int Code, string Output, string Error)> RunAsync(FakeTransport transport, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var code = await DemoTradeCommand.RunAsync(args, output, error, CancellationToken.None, _ => transport);
        return (code, output.ToString(), error.ToString());
    }

    private static DemoPosition Position(long ticket) =>
        new(ticket, "TEST.SYM", TradeSide.Buy, 0.01m, 100m, 99m, null, -0.4m);

    private sealed class FakeTransport : IDemoTradeTransport
    {
        public DemoAccountState Account { get; init; } = new(AccountMode.Demo, "USD", 1000m, 990m);
        public IReadOnlyList<DemoPosition> Positions { get; init; } = [];
        public List<long> Closed { get; } = [];
        public bool Connected { get; private set; }
        public bool Disposed { get; private set; }
        public Exception? ConnectFailure { get; init; }

        public Task ConnectAsync(CancellationToken cancellationToken)
        {
            if (ConnectFailure is not null)
                throw ConnectFailure;
            Connected = true;
            return Task.CompletedTask;
        }

        public Task<DemoAccountState> GetAccountAsync(CancellationToken cancellationToken) => Task.FromResult(Account);
        public Task<DemoRiskState> GetRiskStateAsync(string symbol, long magic, CancellationToken cancellationToken) =>
            Task.FromResult(new DemoRiskState(-3.5m, -0.4m, Positions.Count));
        public Task<IReadOnlyList<DemoPosition>> GetPositionsAsync(string symbol, long magic, CancellationToken cancellationToken) =>
            Task.FromResult(Positions);
        public Task<DemoOrderResult> SendMarketAsync(DemoMarketOrder order, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The console must never open positions.");

        public Task<DemoOrderResult> ClosePositionAsync(long ticket, long magic, int deviation, CancellationToken cancellationToken)
        {
            Closed.Add(ticket);
            return Task.FromResult(new DemoOrderResult(10009, ticket + 100, ticket + 200, 100m, 0.01m, "done"));
        }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}
