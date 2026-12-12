// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Accounting;
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.Tools.Backtest;

namespace GoldEngine.Tests;

public sealed class BacktestConsoleTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "goldengine-backtest-" + Guid.NewGuid().ToString("N"));

    public BacktestConsoleTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public async Task PlumbingTestRunsTheWholePipelineAndSavesTrades()
    {
        var (ticks, spec) = await WriteInputs(
            Tick(0, 100.00m, 100.02m),   // flat -> buy at 100.02, stop 99.90, target 100.12
            Tick(60, 100.20m, 100.22m),  // Bid reaches target -> take profit
            Tick(120, 100.20m, 100.22m), // flat -> sell at 100.20, stop 100.32, target 100.10
            Tick(180, 100.40m, 100.42m)); // Ask reaches stop -> stop loss
        var trades = Path.Combine(_directory, "trades.jsonl");
        var output = new StringWriter();

        var code = await BacktestCommand.RunAsync(
            ["run", "--ticks", ticks, "--spec", spec, "--timeframe", "M1", "--strategy", "plumbing-test",
             "--stop-ticks", "10", "--target-ticks", "10", "--trades-out", trades],
            output, new StringWriter(), CancellationToken.None);

        Assert.Equal(0, code);
        var text = output.ToString();
        Assert.Contains("candles=4 trades=2 open=none", text);
        Assert.Contains("not a trading strategy", text);
        var saved = JsonlTradeStore.ReadAll(trades);
        Assert.Equal([TradeSide.Buy, TradeSide.Sell], saved.Select(t => t.Side));
        Assert.True(saved[0].NetPnl > 0m);
        Assert.True(saved[1].NetPnl < 0m);
        Assert.Equal(["TakeProfit", "StopLoss"], saved.Select(t => t.ExitReason));
    }

    [Fact]
    public async Task TickExitsCloseInsideTheCandle()
    {
        var (ticks, spec) = await WriteInputs(
            Tick(0, 100.00m, 100.02m),
            Tick(60.5, 100.20m, 100.22m),   // reaches target inside candle 1 ...
            Tick(61, 100.05m, 100.07m));    // ... but not at its close
        var output = new StringWriter();

        var snapshot = await BacktestCommand.RunAsync(
            ["run", "--ticks", ticks, "--spec", spec, "--timeframe", "M1", "--strategy", "plumbing-test",
             "--stop-ticks", "10", "--target-ticks", "10"],
            new StringWriter(), new StringWriter(), CancellationToken.None);
        var tickMode = await BacktestCommand.RunAsync(
            ["run", "--ticks", ticks, "--spec", spec, "--timeframe", "M1", "--strategy", "plumbing-test",
             "--stop-ticks", "10", "--target-ticks", "10", "--tick-exits"],
            output, new StringWriter(), CancellationToken.None);

        Assert.Equal(0, snapshot);
        Assert.Equal(0, tickMode);
        Assert.Contains("trades=1", output.ToString());
    }

    [Fact]
    public async Task NoneStrategyProcessesCandlesWithoutTrading()
    {
        var (ticks, spec) = await WriteInputs(Tick(0, 100m, 100.02m), Tick(300, 100.1m, 100.12m));
        var output = new StringWriter();

        var code = await BacktestCommand.RunAsync(
            ["run", "--ticks", ticks, "--spec", spec, "--timeframe", "M5", "--strategy", "none"],
            output, new StringWriter(), CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Contains("candles=2 trades=0 open=none", output.ToString());
    }

    [Fact]
    public async Task InvalidDataFailsWithExitCodeOneAndAMessage()
    {
        var (ticks, spec) = await WriteInputs();
        await File.WriteAllTextAsync(ticks,
            "time,bid,ask\n2026-01-05T10:01:00.000Z,100.00,100.02\n2026-01-05T10:00:00.000Z,100.00,100.02\n");
        var error = new StringWriter();

        var code = await BacktestCommand.RunAsync(
            ["run", "--ticks", ticks, "--spec", spec, "--timeframe", "M1", "--strategy", "none"],
            new StringWriter(), error, CancellationToken.None);

        Assert.Equal(1, code);
        Assert.Contains("Backtest failed:", error.ToString());
    }

    [Theory]
    [InlineData]
    [InlineData("run")]
    [InlineData("run", "--ticks", "t.csv", "--spec", "s.json", "--strategy", "fimathe")]
    [InlineData("run", "--ticks", "t.csv", "--spec", "s.json", "--strategy", "plumbing-test")]
    [InlineData("run", "--ticks", "t.csv", "--spec", "s.json", "--strategy", "none", "--timeframe", "H4")]
    [InlineData("run", "--ticks", "t.csv", "--spec", "s.json", "--strategy", "none", "--slippage-ticks", "-1")]
    [InlineData("quality", "--ticks", "t.csv", "--symbol", "X")]
    [InlineData("trade", "--ticks", "t.csv")]
    public async Task InvalidArgumentsGiveUsageAndExitCodeTwo(params string[] args)
    {
        var error = new StringWriter();

        var code = await BacktestCommand.RunAsync(args, new StringWriter(), error, CancellationToken.None);

        Assert.Equal(2, code);
        Assert.Contains("Usage:", error.ToString());
    }

    [Fact]
    public async Task QualityPrintsTheTickReport()
    {
        var (ticks, _) = await WriteInputs(Tick(0, 100m, 100.02m), Tick(120, 100m, 101m), Tick(120, 100m, 100.02m));
        var output = new StringWriter();

        var code = await BacktestCommand.RunAsync(
            ["quality", "--ticks", ticks, "--symbol", "TEST.SYM", "--max-spread", "0.5", "--gap-seconds", "60"],
            output, new StringWriter(), CancellationToken.None);

        Assert.Equal(0, code);
        var text = output.ToString();
        Assert.Contains("TEST.SYM ticks=3", text);
        Assert.Contains("gaps=1", text);
        Assert.Contains("wide spreads=1", text);
        Assert.Contains("same-millisecond ticks=1", text);
    }

    [Fact]
    public async Task TradesOutMustNotBeAnInputFile()
    {
        var (ticks, spec) = await WriteInputs(Tick(0, 100m, 100.02m));
        var error = new StringWriter();

        var code = await BacktestCommand.RunAsync(
            ["run", "--ticks", ticks, "--spec", spec, "--strategy", "none", "--trades-out", ticks],
            new StringWriter(), error, CancellationToken.None);

        Assert.Equal(2, code);
        Assert.Contains("--trades-out", error.ToString());
        Assert.StartsWith("time,bid,ask", await File.ReadAllTextAsync(ticks));
    }

    [Fact]
    public async Task ExistingTradesFileIsKeptUnlessOverwrite()
    {
        var (ticks, spec) = await WriteInputs(Tick(0, 100m, 100.02m));
        var trades = Path.Combine(_directory, "trades.jsonl");
        await File.WriteAllTextAsync(trades, "keep");
        string[] args = ["run", "--ticks", ticks, "--spec", spec, "--strategy", "none", "--trades-out", trades];

        var refused = await BacktestCommand.RunAsync(args, new StringWriter(), new StringWriter(), CancellationToken.None);
        var kept = await File.ReadAllTextAsync(trades);
        var replaced = await BacktestCommand.RunAsync(
            [.. args, "--overwrite"], new StringWriter(), new StringWriter(), CancellationToken.None);

        Assert.Equal(1, refused);
        Assert.Equal("keep", kept);
        Assert.Equal(0, replaced);
        Assert.Equal("", await File.ReadAllTextAsync(trades));
    }

    [Fact]
    public async Task ATickFileWithoutCandlesFails()
    {
        var (ticks, spec) = await WriteInputs();
        var error = new StringWriter();

        var code = await BacktestCommand.RunAsync(
            ["run", "--ticks", ticks, "--spec", spec, "--strategy", "none"],
            new StringWriter(), error, CancellationToken.None);

        Assert.Equal(1, code);
        Assert.Contains("no candles", error.ToString());
    }

    [Fact]
    public async Task QualityFailuresAreReportedAsQualityFailures()
    {
        var (ticks, _) = await WriteInputs();
        await File.WriteAllTextAsync(ticks, "wrong header\n");
        var error = new StringWriter();

        var code = await BacktestCommand.RunAsync(
            ["quality", "--ticks", ticks, "--symbol", "TEST.SYM", "--max-spread", "0.5"],
            new StringWriter(), error, CancellationToken.None);

        Assert.Equal(1, code);
        Assert.Contains("Tick quality failed:", error.ToString());
    }

    private static QuoteTick Tick(double seconds, decimal bid, decimal ask) =>
        new("TEST.SYM", bid, ask, T0.AddSeconds(seconds));

    private async Task<(string Ticks, string Spec)> WriteInputs(params QuoteTick[] ticks)
    {
        var tickPath = Path.Combine(_directory, "ticks.csv");
        await using (var stream = File.Create(tickPath))
            await HistoricalTickCsv.WriteAsync(stream, "TEST.SYM", ToAsync(ticks));

        var specPath = Path.Combine(_directory, "spec.json");
        await InstrumentSpecificationJson.WriteFileAsync(specPath,
            new InstrumentSpecification("TEST.SYM", 100m, 0.01m, 1m, 0.01m, 0.01m, AccountCurrency: "USD"));
        return (tickPath, specPath);
    }

    private static async IAsyncEnumerable<QuoteTick> ToAsync(QuoteTick[] ticks)
    {
        foreach (var tick in ticks)
        {
            await Task.Yield();
            yield return tick;
        }
    }
}
