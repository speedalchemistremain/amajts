// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using System.Text;
using GoldEngine.Core;
using GoldEngine.MarketData;

namespace GoldEngine.Tests;

public sealed class TickCandleAggregatorTests
{
    private const string Symbol = "TEST.SYM";
    private static readonly DateTimeOffset T0 = new(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task BuildsBidOhlcWithTickCountVolumePerUtcBucket()
    {
        var candles = await Collect(TickCandleAggregator.AggregateAsync(Stream(
            Tick(T0.AddSeconds(5), 2650.10m),
            Tick(T0.AddSeconds(20), 2650.50m),
            Tick(T0.AddSeconds(40), 2649.90m),
            Tick(T0.AddSeconds(59.999), 2650.20m),
            Tick(T0.AddMinutes(1), 2650.30m)), Symbol, TimeSpan.FromMinutes(1)));

        Assert.Equal(
            [new Candle(T0, 2650.10m, 2650.50m, 2649.90m, 2650.20m, 4m),
             new Candle(T0.AddMinutes(1), 2650.30m, 2650.30m, 2650.30m, 2650.30m, 1m)],
            candles);
    }

    [Fact]
    public async Task SkipsBucketsWithoutTicksAndAlignsToTheTimeframe()
    {
        var candles = await Collect(TickCandleAggregator.AggregateAsync(Stream(
            Tick(T0.AddMinutes(3), 2650m),
            Tick(T0.AddMinutes(17).AddSeconds(30), 2651m)), Symbol, TimeSpan.FromMinutes(5)));

        Assert.Equal([T0, T0.AddMinutes(15)], candles.Select(c => c.Time));
        Assert.All(candles, c => Assert.Equal(TimeSpan.Zero, c.Time.Offset));
    }

    [Fact]
    public async Task NonUtcTickTimesAreBucketedInUtc()
    {
        var local = new DateTimeOffset(2026, 1, 5, 12, 7, 0, TimeSpan.FromHours(2));

        var candles = await Collect(TickCandleAggregator.AggregateAsync(
            Stream(Tick(local, 2650m)), Symbol, TimeSpan.FromMinutes(5)));

        Assert.Equal(new DateTimeOffset(2026, 1, 5, 10, 5, 0, TimeSpan.Zero), Assert.Single(candles).Time);
    }

    [Fact]
    public async Task FailsClosedOnBadTicks()
    {
        await Assert.ThrowsAsync<InvalidDataException>(() => Collect(TickCandleAggregator.AggregateAsync(
            Stream(new QuoteTick("OTHER", 2650m, 2650.2m, T0)), Symbol, TimeSpan.FromMinutes(1))));
        await Assert.ThrowsAsync<InvalidDataException>(() => Collect(TickCandleAggregator.AggregateAsync(
            Stream(Tick(T0.AddSeconds(2), 2650m), Tick(T0, 2650m)), Symbol, TimeSpan.FromMinutes(1))));
        await Assert.ThrowsAsync<InvalidDataException>(() => Collect(TickCandleAggregator.AggregateAsync(
            Stream(new QuoteTick(Symbol, 2650.3m, 2650.2m, T0)), Symbol, TimeSpan.FromMinutes(1))));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(240)]
    public async Task UnsupportedTimeframesAreRejected(int minutes)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => Collect(TickCandleAggregator.AggregateAsync(
            Stream(), Symbol, TimeSpan.FromMinutes(minutes))));
    }

    [Theory]
    [InlineData("M1", 1)]
    [InlineData("M5", 5)]
    [InlineData("M15", 15)]
    [InlineData("M30", 30)]
    [InlineData("H1", 60)]
    public void ParsesSupportedTimeframeNames(string name, int minutes)
    {
        Assert.True(TickCandleAggregator.TryParseTimeframe(name, out var duration));
        Assert.Equal(TimeSpan.FromMinutes(minutes), duration);
    }

    [Theory]
    [InlineData("m5")]
    [InlineData("H4")]
    [InlineData("D1")]
    [InlineData("")]
    public void RejectsOtherTimeframeNames(string name) =>
        Assert.False(TickCandleAggregator.TryParseTimeframe(name, out _));

    private static QuoteTick Tick(DateTimeOffset time, decimal bid) => new(Symbol, bid, bid + 0.20m, time);

    internal static async Task<List<T>> Collect<T>(IAsyncEnumerable<T> items)
    {
        var list = new List<T>();
        await foreach (var item in items)
            list.Add(item);
        return list;
    }

    private static async IAsyncEnumerable<QuoteTick> Stream(params QuoteTick[] ticks)
    {
        foreach (var tick in ticks)
        {
            await Task.Yield();
            yield return tick;
        }
    }
}

public sealed class InstrumentSpecificationJsonTests
{
    private static readonly InstrumentSpecification Full = new(
        "TEST.SYM", ContractSize: 100m, TickSize: 0.01m, TickValue: 1m,
        MinimumVolume: 0.01m, VolumeStep: 0.01m, StopsLevelPoints: 10m,
        AccountCurrency: "USD", TickValueLoss: 0.99m, MaximumVolume: 50m, Point: 0.01m);

    [Fact]
    public async Task RoundTripsEveryFieldExactly()
    {
        using var stream = new MemoryStream();
        await InstrumentSpecificationJson.WriteAsync(stream, Full);
        stream.Position = 0;

        var read = await InstrumentSpecificationJson.ReadAsync(stream);

        Assert.Equal(Full, read);
    }

    [Fact]
    public async Task WritesCamelCaseNumbers()
    {
        using var stream = new MemoryStream();
        await InstrumentSpecificationJson.WriteAsync(stream, Full);
        var json = Encoding.UTF8.GetString(stream.ToArray());

        Assert.Contains("\"tickValueLoss\": 0.99", json);
        Assert.Contains("\"accountCurrency\": \"USD\"", json);
    }

    [Fact]
    public async Task OptionalFieldsMayBeOmitted()
    {
        var read = await Read("""
            {"symbol":"TEST.SYM","contractSize":100,"tickSize":0.01,"tickValue":1,
             "minimumVolume":0.01,"volumeStep":0.01,"accountCurrency":"USD"}
            """);

        Assert.Equal(Full with { StopsLevelPoints = null, TickValueLoss = null, MaximumVolume = null, Point = null }, read);
    }

    [Theory]
    [InlineData("""{"symbol":"TEST.SYM","tickSize":0.01,"tickValue":1,"minimumVolume":0.01,"volumeStep":0.01,"accountCurrency":"USD"}""")]
    [InlineData("""{"symbol":"TEST.SYM","contractSize":100,"tickSize":0,"tickValue":1,"minimumVolume":0.01,"volumeStep":0.01,"accountCurrency":"USD"}""")]
    [InlineData("""{"symbol":"TEST.SYM","contractSize":100,"tickSize":0.01,"tickValue":1,"minimumVolume":0.01,"volumeStep":0.01}""")]
    [InlineData("""{"symbol":"TEST.SYM","contractSize":"100","tickSize":0.01,"tickValue":1,"minimumVolume":0.01,"volumeStep":0.01,"accountCurrency":"USD"}""")]
    [InlineData("""{"symbol":"TEST.SYM","contractSize":100,"tickSize":0.01,"tickValue":1,"minimumVolume":0.01,"volumeStep":0.01,"accountCurrency":"USD","password":"x"}""")]
    [InlineData("not json")]
    public async Task MissingInvalidOrUnknownFieldsFailClosed(string json) =>
        await Assert.ThrowsAsync<InvalidDataException>(() => Read(json));

    private static async Task<InstrumentSpecification> Read(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return await InstrumentSpecificationJson.ReadAsync(stream);
    }
}
