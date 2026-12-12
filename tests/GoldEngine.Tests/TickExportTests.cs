// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using System.Runtime.CompilerServices;
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.MT5;
using GoldEngine.Tools.TickExport;
using static GoldEngine.Tests.TestData;

namespace GoldEngine.Tests;

public sealed class TickExportTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "goldengine-tick-export-" + Guid.NewGuid().ToString("N"));

    public TickExportTests() => Directory.CreateDirectory(_directory);

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }

    private static readonly string[] ValidArgs =
    [
        "--symbol", "XAUUSDm",
        "--from", "2026-01-05T00:00:00Z",
        "--to", "2026-01-06T00:00:00Z",
        "--out", "ticks.csv"
    ];

    [Fact]
    public void ParsesRequiredOptionsAndDefaults()
    {
        Assert.True(TickExportArguments.TryParse(ValidArgs, out var options, out var error), error);

        Assert.Equal("XAUUSDm", options!.Symbol);
        Assert.Equal(new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero), options.FromUtc);
        Assert.Equal(new DateTimeOffset(2026, 1, 6, 0, 0, 0, TimeSpan.Zero), options.ToUtc);
        Assert.Equal("ticks.csv", options.OutputPath);
        Assert.Equal("python", options.PythonExecutable);
        Assert.Equal(Path.Combine("tools", "mt5-readonly", "mt5_readonly_worker.py"), options.WorkerScriptPath);
        Assert.Null(options.TerminalPath);
        Assert.Equal(60, options.TickChunkMinutes);
        Assert.False(options.Overwrite);
    }

    [Fact]
    public void ParsesOptionalSettingsAndNormalizesOffsetsToUtc()
    {
        string[] args =
        [
            "--symbol", "XAUUSDm",
            "--from", "2026-01-05T01:00:00+01:00",
            "--to", "2026-01-05T12:00:00Z",
            "--out", "x.csv",
            "--python", "py",
            "--worker", "w.py",
            "--terminal", @"C:\MT5\terminal64.exe",
            "--chunk-minutes", "15",
            "--overwrite"
        ];

        Assert.True(TickExportArguments.TryParse(args, out var options, out var error), error);

        Assert.Equal(new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero), options!.FromUtc);
        Assert.Equal(TimeSpan.Zero, options.FromUtc.Offset);
        Assert.Equal("py", options.PythonExecutable);
        Assert.Equal("w.py", options.WorkerScriptPath);
        Assert.Equal(@"C:\MT5\terminal64.exe", options.TerminalPath);
        Assert.Equal(15, options.TickChunkMinutes);
        Assert.True(options.Overwrite);
    }

    [Theory]
    [InlineData("--symbol")]
    [InlineData("--from")]
    [InlineData("--to")]
    [InlineData("--out")]
    public void RejectsMissingRequiredOption(string missing)
    {
        var args = new List<string>();
        for (var i = 0; i < ValidArgs.Length; i += 2)
        {
            if (ValidArgs[i] != missing)
                args.AddRange([ValidArgs[i], ValidArgs[i + 1]]);
        }

        Assert.False(TickExportArguments.TryParse(args.ToArray(), out var options, out var error));
        Assert.Null(options);
        Assert.Contains(missing, error);
    }

    [Theory]
    [InlineData("--from", "2026-01-05T00:00:00")]          // no offset: ambiguous local time
    [InlineData("--from", "not-a-date")]
    [InlineData("--to", "2026-01-05T00:00:00Z")]           // to == from
    [InlineData("--to", "2026-01-04T00:00:00Z")]           // to before from
    public void RejectsAmbiguousOrInvalidRange(string option, string value)
    {
        var args = (string[])ValidArgs.Clone();
        args[Array.IndexOf(args, option) + 1] = value;

        Assert.False(TickExportArguments.TryParse(args, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("--password", "secret")]
    [InlineData("--login", "123")]
    [InlineData("--chunk-minutes", "0")]
    [InlineData("--chunk-minutes", "abc")]
    [InlineData("--symbol", "")]
    [InlineData("--symbol", "XAUUSDm")]                     // duplicate option
    public void RejectsUnknownDuplicateOrInvalidOptions(string option, string value)
    {
        string[] args = [.. ValidArgs, option, value];

        Assert.False(TickExportArguments.TryParse(args, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("--from", "10:00:00Z")]                    // time only: date would be "today"
    [InlineData("--from", "2026-01-05Z")]                  // date only
    [InlineData("--from", "2026-01-05T00:00:00Z\n")]       // trailing newline
    [InlineData("--from", "Jan 5 2026 1am +01:00")]        // not ISO-8601
    [InlineData("--chunk-minutes", "1441")]                // transport allows 1..1440
    [InlineData("--symbol", " XAUUSDm")]                   // surrounding whitespace
    [InlineData("--out", "bad\0name.csv")]                 // invalid path
    public void RejectsNonIsoTimesOutOfRangeChunksAndUnsafeValues(string option, string value)
    {
        var args = new List<string>(ValidArgs);
        var index = args.IndexOf(option);
        if (index >= 0)
            args[index + 1] = value;
        else
            args.AddRange([option, value]);

        Assert.False(TickExportArguments.TryParse(args.ToArray(), out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Theory]
    [InlineData("--out", "--overwrite")]
    [InlineData("--symbol", "--from")]
    public void RejectsAnOptionNameUsedAsAValue(string option, string value)
    {
        var args = new List<string>(ValidArgs);
        args[args.IndexOf(option) + 1] = value;

        Assert.False(TickExportArguments.TryParse(args.ToArray(), out _, out var error));
        Assert.Contains(option, error);
    }

    [Fact]
    public void AcceptsFractionalSecondsAndMinutePrecision()
    {
        var args = (string[])ValidArgs.Clone();
        args[Array.IndexOf(args, "--from") + 1] = "2026-01-05T00:00:00.250Z";
        args[Array.IndexOf(args, "--to") + 1] = "2026-01-05T12:30-03:00";

        Assert.True(TickExportArguments.TryParse(args, out var options, out var error), error);
        Assert.Equal(new DateTimeOffset(2026, 1, 5, 0, 0, 0, 250, TimeSpan.Zero), options!.FromUtc);
        Assert.Equal(new DateTimeOffset(2026, 1, 5, 15, 30, 0, TimeSpan.Zero), options.ToUtc);
    }

    [Fact]
    public void RejectsOptionWithoutValue()
    {
        string[] args = [.. ValidArgs, "--python"];

        Assert.False(TickExportArguments.TryParse(args, out _, out var error));
        Assert.Contains("--python", error);
    }

    [Fact]
    public async Task ExportWritesCsvAndReportsCountFirstAndLast()
    {
        var ticks = new[]
        {
            new QuoteTick("XAUUSDm", 2650.10m, 2650.30m, T0.AddMilliseconds(5)),
            new QuoteTick("XAUUSDm", 2650.11m, 2650.31m, T0.AddMilliseconds(5)),
            new QuoteTick("XAUUSDm", 2650.20m, 2650.40m, T0.AddMinutes(3))
        };
        var path = Path.Combine(_directory, "ticks.csv");

        var summary = await TickExporter.ExportToFileAsync(
            new FakeAdapter(ticks), Request(), path, overwrite: false, CancellationToken.None);

        Assert.Equal(3, summary.Count);
        Assert.Equal(T0.AddMilliseconds(5), summary.FirstTickTime);
        Assert.Equal(T0.AddMinutes(3), summary.LastTickTime);
        await using var file = File.OpenRead(path);
        var read = new List<QuoteTick>();
        await foreach (var tick in HistoricalTickCsv.ReadAsync(file, "XAUUSDm"))
            read.Add(tick);
        Assert.Equal(ticks, read);
        Assert.False(File.Exists(path + ".partial"));
        Assert.Equal(
            "XAUUSDm ticks=3 first=2026-01-05T10:00:00.005Z last=2026-01-05T10:03:00.000Z",
            summary.Describe("XAUUSDm"));
    }

    [Fact]
    public async Task ExportRequestsExactlyTheParsedRangeFromTheReadOnlyAdapter()
    {
        var adapter = new FakeAdapter([new QuoteTick("XAUUSDm", 1m, 1.01m, T0)]);

        await TickExporter.ExportToFileAsync(
            adapter, Request(), Path.Combine(_directory, "t.csv"), false, CancellationToken.None);

        Assert.Equal(("XAUUSDm", T0.AddHours(-10), T0.AddHours(14)), adapter.RequestedRange);
    }

    [Fact]
    public async Task EmptyRangeLeavesNoFileAndReportsZero()
    {
        var path = Path.Combine(_directory, "empty.csv");

        var summary = await TickExporter.ExportToFileAsync(
            new FakeAdapter([]), Request(), path, overwrite: false, CancellationToken.None);

        Assert.Equal(0, summary.Count);
        Assert.Null(summary.FirstTickTime);
        Assert.Null(summary.LastTickTime);
        Assert.False(File.Exists(path));
        Assert.False(File.Exists(path + ".partial"));
        Assert.Equal("XAUUSDm ticks=0", summary.Describe("XAUUSDm"));
    }

    [Fact]
    public async Task FailureMidStreamLeavesNoFileBehind()
    {
        var path = Path.Combine(_directory, "broken.csv");
        var adapter = new FakeAdapter(
            [new QuoteTick("XAUUSDm", 1m, 1.01m, T0)],
            failAfter: new InvalidDataException("bridge failed"));

        await Assert.ThrowsAsync<InvalidDataException>(() => TickExporter.ExportToFileAsync(
            adapter, Request(), path, overwrite: false, CancellationToken.None));

        Assert.False(File.Exists(path));
        Assert.False(File.Exists(path + ".partial"));
    }

    [Fact]
    public async Task ExistingFileIsKeptUnlessOverwriteIsRequested()
    {
        var path = Path.Combine(_directory, "existing.csv");
        await File.WriteAllTextAsync(path, "keep me");
        var ticks = new[] { new QuoteTick("XAUUSDm", 1m, 1.01m, T0) };

        await Assert.ThrowsAsync<IOException>(() => TickExporter.ExportToFileAsync(
            new FakeAdapter(ticks), Request(), path, overwrite: false, CancellationToken.None));
        Assert.Equal("keep me", await File.ReadAllTextAsync(path));

        var summary = await TickExporter.ExportToFileAsync(
            new FakeAdapter(ticks), Request(), path, overwrite: true, CancellationToken.None);
        Assert.Equal(1, summary.Count);
        Assert.StartsWith(HistoricalTickCsv.Header, await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task ExportRequiresAConnectedAdapter()
    {
        var adapter = new FakeAdapter([]) { Connected = false };

        await Assert.ThrowsAsync<InvalidOperationException>(() => TickExporter.ExportToFileAsync(
            adapter, Request(), Path.Combine(_directory, "x.csv"), false, CancellationToken.None));
    }

    [Fact]
    public async Task AnotherRunsPartialFileIsNeverTouched()
    {
        var path = Path.Combine(_directory, "shared.csv");
        var foreignPartial = path + ".partial";
        await File.WriteAllTextAsync(foreignPartial, "other run");

        await TickExporter.ExportToFileAsync(
            new FakeAdapter([new QuoteTick("XAUUSDm", 1m, 1.01m, T0)]), Request(), path, false, CancellationToken.None);

        Assert.Equal("other run", await File.ReadAllTextAsync(foreignPartial));
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task CancellationMidStreamLeavesNoFileBehind()
    {
        var path = Path.Combine(_directory, "cancelled.csv");
        using var cancellation = new CancellationTokenSource();
        var adapter = new FakeAdapter(
            [new QuoteTick("XAUUSDm", 1m, 1.01m, T0), new QuoteTick("XAUUSDm", 1m, 1.01m, T0.AddSeconds(1))])
        {
            OnTick = cancellation.Cancel
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => TickExporter.ExportToFileAsync(
            adapter, Request(), path, false, cancellation.Token));

        Assert.False(File.Exists(path));
        AssertNoPartialFiles();
    }

    [Fact]
    public async Task CommandReturnsZeroAndPrintsSummaryOnSuccess()
    {
        var output = new StringWriter();
        var path = Path.Combine(_directory, "ok.csv");

        var code = await TickExportCommand.RunAsync(
            Args(path), _ => new FakeAdapter([new QuoteTick("XAUUSDm", 1m, 1.01m, T0)]),
            output, new StringWriter(), CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Contains("XAUUSDm ticks=1 first=2026-01-05T10:00:00.000Z", output.ToString());
        Assert.True(File.Exists(path));
    }

    [Fact]
    public async Task CommandReturnsTwoForInvalidArgumentsWithoutCreatingAnAdapter()
    {
        var error = new StringWriter();
        var created = false;

        var code = await TickExportCommand.RunAsync(
            ["--symbol"], _ => { created = true; return new FakeAdapter([]); },
            new StringWriter(), error, CancellationToken.None);

        Assert.Equal(2, code);
        Assert.False(created);
        Assert.Contains("Usage:", error.ToString());
    }

    [Fact]
    public async Task CommandReturnsThreeWhenTheTerminalHasNoTicks()
    {
        var code = await TickExportCommand.RunAsync(
            Args(Path.Combine(_directory, "none.csv")), _ => new FakeAdapter([]),
            new StringWriter(), new StringWriter(), CancellationToken.None);

        Assert.Equal(3, code);
    }

    [Theory]
    [InlineData("invalid-data")]
    [InlineData("not-supported")]
    [InlineData("factory")]
    public async Task CommandReturnsOneWithAMessageForAnyFailure(string failure)
    {
        var error = new StringWriter();
        Exception exception = failure == "invalid-data"
            ? new InvalidDataException("bad tick")
            : new NotSupportedException("odd path");

        var code = await TickExportCommand.RunAsync(
            Args(Path.Combine(_directory, "fail.csv")),
            _ => failure == "factory"
                ? throw new FileNotFoundException("Worker script not found.")
                : new FakeAdapter([new QuoteTick("XAUUSDm", 1m, 1.01m, T0)], exception),
            new StringWriter(), error, CancellationToken.None);

        Assert.Equal(1, code);
        Assert.Contains("Tick export failed:", error.ToString());
    }

    [Fact]
    public void SpecOutIsOptionalAndParsed()
    {
        Assert.True(TickExportArguments.TryParse(ValidArgs, out var none, out _));
        Assert.Null(none!.SpecOutputPath);

        Assert.True(TickExportArguments.TryParse([.. ValidArgs, "--spec-out", "spec.json"], out var options, out var error), error);
        Assert.Equal("spec.json", options!.SpecOutputPath);
    }

    [Fact]
    public async Task CommandSavesTheTerminalSpecificationWhenAsked()
    {
        var path = Path.Combine(_directory, "ok.csv");
        var specPath = Path.Combine(_directory, "spec.json");
        var spec = new InstrumentSpecification("XAUUSDm", 100m, 0.01m, 1m, 0.01m, 0.01m, AccountCurrency: "USD", TickValueLoss: 0.99m);

        var code = await TickExportCommand.RunAsync(
            [.. Args(path), "--spec-out", specPath],
            _ => new FakeAdapter([new QuoteTick("XAUUSDm", 1m, 1.01m, T0)]) { Spec = spec },
            new StringWriter(), new StringWriter(), CancellationToken.None);

        Assert.Equal(0, code);
        Assert.Equal(spec, await InstrumentSpecificationJson.ReadFileAsync(specPath));
    }

    [Fact]
    public async Task NoSpecFileIsWrittenWhenThereAreNoTicksOrItAlreadyExists()
    {
        var spec = new InstrumentSpecification("XAUUSDm", 100m, 0.01m, 1m, 0.01m, 0.01m, AccountCurrency: "USD");
        var emptySpec = Path.Combine(_directory, "empty.json");

        var noTicks = await TickExportCommand.RunAsync(
            [.. Args(Path.Combine(_directory, "none.csv")), "--spec-out", emptySpec],
            _ => new FakeAdapter([]) { Spec = spec },
            new StringWriter(), new StringWriter(), CancellationToken.None);

        var existing = Path.Combine(_directory, "existing.json");
        await File.WriteAllTextAsync(existing, "keep");
        var blocked = await TickExportCommand.RunAsync(
            [.. Args(Path.Combine(_directory, "blocked.csv")), "--spec-out", existing],
            _ => new FakeAdapter([new QuoteTick("XAUUSDm", 1m, 1.01m, T0)]) { Spec = spec },
            new StringWriter(), new StringWriter(), CancellationToken.None);

        Assert.Equal(3, noTicks);
        Assert.False(File.Exists(emptySpec));
        Assert.Equal(1, blocked);
        Assert.Equal("keep", await File.ReadAllTextAsync(existing));
        Assert.False(File.Exists(Path.Combine(_directory, "blocked.csv")));
    }

    private static string[] Args(string path) =>
        ["--symbol", "XAUUSDm", "--from", "2026-01-05T00:00:00Z", "--to", "2026-01-06T00:00:00Z", "--out", path];

    private void AssertNoPartialFiles() =>
        Assert.Empty(Directory.GetFiles(_directory, "*.partial"));

    private static TickExportRequest Request() =>
        new("XAUUSDm", T0.AddHours(-10), T0.AddHours(14));

    private sealed class FakeAdapter(QuoteTick[] ticks, Exception? failAfter = null) : IReadOnlyMt5Adapter
    {
        public bool Connected { get; set; } = true;
        public Action? OnTick { get; init; }
        public (string, DateTimeOffset, DateTimeOffset)? RequestedRange { get; private set; }
        public bool IsConnected => Connected;

        public Task ConnectAsync(CancellationToken cancellationToken)
        {
            Connected = true;
            return Task.CompletedTask;
        }

        public InstrumentSpecification? Spec { get; init; }

        public Task<InstrumentSpecification> GetInstrumentSpecificationAsync(
            string symbol, CancellationToken cancellationToken) =>
            Spec is null ? throw new NotSupportedException() : Task.FromResult(Spec);

        public IAsyncEnumerable<Candle> SubscribeCandlesAsync(
            string symbol, string timeframe, CancellationToken cancellationToken) => throw new NotSupportedException();

        public async IAsyncEnumerable<QuoteTick> GetHistoricalTicksAsync(
            string symbol, DateTimeOffset fromUtc, DateTimeOffset toUtc,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            RequestedRange = (symbol, fromUtc, toUtc);
            foreach (var tick in ticks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return tick;
                OnTick?.Invoke();
                await Task.Yield();
            }

            if (failAfter is not null)
                throw failAfter;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
