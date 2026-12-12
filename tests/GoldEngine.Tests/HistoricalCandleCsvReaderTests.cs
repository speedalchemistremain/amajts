// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using System.Text;
using GoldEngine.MarketData;

namespace GoldEngine.Tests;

public sealed class HistoricalCandleCsvReaderTests
{
    private const string Header = "time,open,high,low,close,volume";

    [Fact]
    public async Task ReadsInvariantDecimalsAndExplicitOffsetsInSourceOrder()
    {
        const string csv = Header + "\n" +
            "2026-01-05T10:00:00Z,100.10,101.25,99.50,100.75,12.5\n" +
            "2026-01-05T11:00:00+01:00,100.75,102,100,101.5,0";

        await using var stream = Csv(csv);
        var candles = await ReadAll(stream);

        Assert.Equal(2, candles.Count);
        Assert.Equal(100.10m, candles[0].Open);
        Assert.Equal(12.5m, candles[0].Volume);
        Assert.Equal(TimeSpan.Zero, candles[0].Time - candles[1].Time);
        Assert.Equal(new DateTimeOffset(2026, 1, 5, 10, 0, 0, TimeSpan.Zero), candles[1].Time);
    }

    [Fact]
    public async Task RejectsUnexpectedHeader()
    {
        await using var stream = Csv("timestamp,open,high,low,close,volume\n");
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAll(stream));
        Assert.Contains("header", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("2026-01-05T10:00:00,100,101,99,100,1")]
    [InlineData("2026-01-05T10:00:00Z,100,101,99,100")]
    [InlineData("2026-01-05T10:00:00Z,100,99,98,99,1")]
    [InlineData("2026-01-05T10:00:00Z,one,101,99,100,1")]
    public async Task RejectsMalformedOrInvalidRows(string row)
    {
        await using var stream = Csv(Header + "\n" + row);
        var error = await Assert.ThrowsAsync<InvalidDataException>(() => ReadAll(stream));
        Assert.Contains("line 2", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LeavesInputStreamOpenAfterEnumeration()
    {
        await using var stream = Csv(Header + "\n");
        _ = await ReadAll(stream);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public async Task HonorsCancellation()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await using var stream = Csv(Header + "\n2026-01-05T10:00:00Z,100,101,99,100,1");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => ReadAll(stream, cancellation.Token));
    }

    private static MemoryStream Csv(string content) =>
        new(Encoding.UTF8.GetBytes(content));

    private static async Task<List<GoldEngine.Core.Candle>> ReadAll(
        Stream stream, CancellationToken cancellationToken = default)
    {
        var result = new List<GoldEngine.Core.Candle>();
        await foreach (var candle in HistoricalCandleCsvReader.ReadAsync(stream, cancellationToken))
            result.Add(candle);
        return result;
    }
}
