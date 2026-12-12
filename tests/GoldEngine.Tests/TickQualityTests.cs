// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.MarketData;

namespace GoldEngine.Tests;

public sealed class TickQualityTests
{
    private const string Symbol = "TEST.SYM";
    private static readonly DateTimeOffset T0 = new(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);
    private static readonly TickQualityOptions Options = new(TimeSpan.FromSeconds(30), SpreadThreshold: 0.50m);

    [Fact]
    public async Task EmptyInputGivesAnEmptyReport()
    {
        var report = await TickQualityAnalyzer.AnalyzeAsync(Stream(), Symbol, Options);

        Assert.Equal(Symbol, report.Symbol);
        Assert.Equal(0, report.TickCount);
        Assert.Null(report.FirstTickTime);
        Assert.Null(report.LastTickTime);
        Assert.Null(report.MinimumSpread);
        Assert.Null(report.MaximumSpread);
        Assert.Null(report.AverageSpread);
        Assert.Null(report.LargestGap);
        Assert.Equal(0, report.GapCount);
        Assert.Equal(0, report.WideSpreadCount);
        Assert.Equal(0, report.SameMillisecondTickCount);
    }

    [Fact]
    public async Task SummarizesCountTimesAndSpreads()
    {
        var report = await TickQualityAnalyzer.AnalyzeAsync(Stream(
            Tick(0, 2650.00m, 2650.20m),
            Tick(1_000, 2650.10m, 2650.40m),
            Tick(2_000, 2650.10m, 2650.20m)), Symbol, Options);

        Assert.Equal(3, report.TickCount);
        Assert.Equal(T0, report.FirstTickTime);
        Assert.Equal(T0.AddSeconds(2), report.LastTickTime);
        Assert.Equal(0.10m, report.MinimumSpread);
        Assert.Equal(0.30m, report.MaximumSpread);
        Assert.Equal(0.20m, report.AverageSpread);
    }

    [Fact]
    public async Task ListsOnlyGapsLongerThanTheThreshold()
    {
        var report = await TickQualityAnalyzer.AnalyzeAsync(Stream(
            Tick(0),
            Tick(30_000),          // exactly the threshold: not a gap
            Tick(90_000),          // 60 s gap
            Tick(90_500),
            Tick(190_500)), Symbol, Options);  // 100 s gap

        Assert.Equal(2, report.GapCount);
        Assert.Equal(TimeSpan.FromSeconds(100), report.LargestGap);
        Assert.Equal(
            [new TickGap(T0.AddSeconds(30), T0.AddSeconds(90)), new TickGap(T0.AddMilliseconds(90_500), T0.AddMilliseconds(190_500))],
            report.Gaps);
        Assert.Equal(TimeSpan.FromSeconds(60), report.Gaps[0].Duration);
    }

    [Fact]
    public async Task ListsSpreadsWiderThanTheThreshold()
    {
        var wide = Tick(2_000, 2650.00m, 2650.75m);
        var report = await TickQualityAnalyzer.AnalyzeAsync(Stream(
            Tick(0, 2650.00m, 2650.50m),   // exactly the threshold: not wide
            Tick(1_000, 2650.00m, 2650.20m),
            wide), Symbol, Options);

        Assert.Equal(1, report.WideSpreadCount);
        Assert.Equal([wide], report.WideSpreads);
    }

    [Fact]
    public async Task CountsTicksSharingAMillisecondAndKeepsThem()
    {
        var report = await TickQualityAnalyzer.AnalyzeAsync(Stream(
            Tick(0),
            Tick(0, 2650.01m, 2650.21m),
            Tick(0, 2650.02m, 2650.22m),
            Tick(5),
            Tick(5)), Symbol, Options);

        Assert.Equal(5, report.TickCount);
        Assert.Equal(3, report.SameMillisecondTickCount);
        Assert.Equal([T0, T0.AddMilliseconds(5)], report.SameMillisecondTimes);
    }

    [Fact]
    public async Task ListsAreCappedButCountsAreComplete()
    {
        var ticks = Enumerable.Range(0, 10).Select(i => Tick(i * 60_000L, 2650.00m, 2651.00m)).ToArray();

        var report = await TickQualityAnalyzer.AnalyzeAsync(
            Stream(ticks), Symbol, Options with { MaxListedItems = 3 });

        Assert.Equal(9, report.GapCount);
        Assert.Equal(3, report.Gaps.Count);
        Assert.Equal(10, report.WideSpreadCount);
        Assert.Equal(3, report.WideSpreads.Count);
        Assert.Equal(T0, report.Gaps[0].From);
    }

    [Fact]
    public async Task FailsClosedOnBadInput()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => TickQualityAnalyzer.AnalyzeAsync(
            Stream(new QuoteTick("OTHER", 2650m, 2650.2m, T0)), Symbol, Options));
        await Assert.ThrowsAsync<InvalidDataException>(() => TickQualityAnalyzer.AnalyzeAsync(
            Stream(Tick(1_000), Tick(0)), Symbol, Options));
        await Assert.ThrowsAsync<InvalidDataException>(() => TickQualityAnalyzer.AnalyzeAsync(
            Stream(Tick(0, 2650.30m, 2650.20m)), Symbol, Options));
    }

    [Theory]
    [InlineData(0, "0.5", 20)]
    [InlineData(30, "0", 20)]
    [InlineData(30, "0.5", -1)]
    public async Task InvalidOptionsAreRejected(int gapSeconds, string spread, int maxListed)
    {
        var options = new TickQualityOptions(TimeSpan.FromSeconds(gapSeconds), decimal.Parse(spread, System.Globalization.CultureInfo.InvariantCulture), maxListed);

        await Assert.ThrowsAsync<ArgumentException>(() => TickQualityAnalyzer.AnalyzeAsync(Stream(), Symbol, options));
    }

    [Fact]
    public void DescribeIsAReadableSummary()
    {
        var report = new TickQualityReport(
            Symbol, 2, T0, T0.AddMinutes(2), 0.10m, 0.30m, 0.20m,
            GapCount: 1, LargestGap: TimeSpan.FromSeconds(100), Gaps: [new TickGap(T0, T0.AddSeconds(100))],
            WideSpreadCount: 0, WideSpreads: [],
            SameMillisecondTickCount: 0, SameMillisecondTimes: []);

        var text = report.Describe();

        Assert.Contains("TEST.SYM ticks=2", text);
        Assert.Contains("gaps=1 (largest 100 s)", text);
        Assert.Contains("2026-01-05T10:00:00.000Z -> 2026-01-05T10:01:40.000Z (100 s)", text);
    }

    private static QuoteTick Tick(long milliseconds, decimal bid = 2650.00m, decimal ask = 2650.20m) =>
        new(Symbol, bid, ask, T0.AddMilliseconds(milliseconds));

    private static async IAsyncEnumerable<QuoteTick> Stream(params QuoteTick[] ticks)
    {
        foreach (var tick in ticks)
        {
            await Task.Yield();
            yield return tick;
        }
    }
}
