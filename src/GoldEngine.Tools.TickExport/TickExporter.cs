// free signals: https://194-242-56-10.sslip.io/m/gh
using System.Globalization;
using System.Runtime.CompilerServices;
using GoldEngine.MarketData;
using GoldEngine.MT5;

namespace GoldEngine.Tools.TickExport;

public sealed record TickExportRequest(string Symbol, DateTimeOffset FromUtc, DateTimeOffset ToUtc);

public sealed record TickExportSummary(long Count, DateTimeOffset? FirstTickTime, DateTimeOffset? LastTickTime)
{
    public string Describe(string symbol) =>
        Count == 0 || FirstTickTime is null || LastTickTime is null
            ? $"{symbol} ticks=0"
            : $"{symbol} ticks={Count} first={Format(FirstTickTime.Value)} last={Format(LastTickTime.Value)}";

    private static string Format(DateTimeOffset time) =>
        time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
}

/// <summary>
/// Downloads recorded ticks through the read-only MT5 adapter and saves them with
/// <see cref="HistoricalTickCsv"/>. Data is written as received: never filtered,
/// sorted or repaired. The file appears only after a complete, non-empty download.
/// </summary>
public static class TickExporter
{
    private const string PartialSuffix = ".partial";

    public static async Task<TickExportSummary> ExportToFileAsync(
        IReadOnlyMt5Adapter adapter,
        TickExportRequest request,
        string outputPath,
        bool overwrite,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(adapter);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        if (!adapter.IsConnected)
            throw new InvalidOperationException("Connect the read-only MT5 adapter before exporting ticks.");

        var target = Path.GetFullPath(outputPath);
        if (File.Exists(target) && !overwrite)
            throw new IOException($"Output file already exists: {target}. Use --overwrite to replace it.");

        // A name unique to this run: a concurrent or crashed run's partial file is never reused or deleted.
        var partial = $"{target}.{Guid.NewGuid():N}{PartialSuffix}";
        var bounds = new TickBounds();
        long count;
        var stream = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            await using (stream.ConfigureAwait(false))
            {
                var ticks = adapter.GetHistoricalTicksAsync(
                    request.Symbol, request.FromUtc, request.ToUtc, cancellationToken);
                count = await HistoricalTickCsv
                    .WriteAsync(stream, request.Symbol, Track(ticks, bounds, cancellationToken), cancellationToken)
                    .ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            if (count == 0)
            {
                TryDelete(partial);
                return new TickExportSummary(0, null, null);
            }

            File.Move(partial, target, overwrite);
        }
        catch
        {
            TryDelete(partial);
            throw;
        }

        return new TickExportSummary(count, bounds.First, bounds.Last);
    }

    // Cleanup must never replace the original failure with a secondary file-system error.
    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best effort: the uniquely named .partial file is left for the user to remove.
        }
    }

    private static async IAsyncEnumerable<QuoteTick> Track(
        IAsyncEnumerable<QuoteTick> ticks,
        TickBounds bounds,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var tick in ticks.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            bounds.First ??= tick.Time;
            bounds.Last = tick.Time;
            yield return tick;
        }
    }

    private sealed class TickBounds
    {
        public DateTimeOffset? First { get; set; }
        public DateTimeOffset? Last { get; set; }
    }
}
