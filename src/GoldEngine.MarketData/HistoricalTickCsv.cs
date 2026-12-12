// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace GoldEngine.MarketData;

/// <summary>
/// Strict CSV format for recorded Bid/Ask ticks, so a tick history downloaded
/// once from MT5 can be replayed deterministically anywhere (including CI).
/// Header: <c>time,bid,ask</c>. Rows are never sorted, repaired, or synthesized.
/// </summary>
public static class HistoricalTickCsv
{
    public const string Header = "time,bid,ask";

    /// <summary>
    /// Reads UTF-8 rows in source order for the given symbol. The stream remains open.
    /// Timestamps must carry Z or an explicit ±HH:mm offset and are returned in UTC.
    /// Ordering is not checked here; consumers such as <see cref="TickQuoteProvider"/> enforce it.
    /// </summary>
    public static async IAsyncEnumerable<QuoteTick> ReadAsync(
        Stream stream,
        string symbol,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        if (!stream.CanRead)
            throw new ArgumentException("The CSV stream must be readable.", nameof(stream));

        using var reader = new StreamReader(
            stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true,
            bufferSize: 4096, leaveOpen: true);

        var lineNumber = 1;
        var header = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (!string.Equals(header, Header, StringComparison.Ordinal))
            throw new InvalidDataException($"Invalid tick CSV header at line 1. Expected: {Header}");

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
                yield break;

            lineNumber++;
            var fields = line.Split(',');
            if (fields.Length != 3)
                throw InvalidRow(lineNumber, "Expected exactly three comma-separated fields.");

            var timestamp = fields[0].Trim();
            if (!HasExplicitOffset(timestamp) ||
                !DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var time))
                throw InvalidRow(lineNumber, "Timestamp must be ISO-8601 with Z or an explicit ±HH:mm offset.");

            var tick = new QuoteTick(
                symbol,
                ParseDecimal(fields[1], lineNumber, "bid"),
                ParseDecimal(fields[2], lineNumber, "ask"),
                time.ToUniversalTime());

            if (!tick.IsUsable)
                throw InvalidRow(lineNumber, "Tick requires positive Bid and Ask with Ask >= Bid.");

            yield return tick;
        }
    }

    /// <summary>
    /// Writes ticks for one symbol in the order received. Rejects unusable ticks,
    /// mixed symbols, and timestamps that go backwards. Returns the row count.
    /// </summary>
    public static async Task<long> WriteAsync(
        Stream stream,
        string symbol,
        IAsyncEnumerable<QuoteTick> ticks,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(ticks);
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        if (!stream.CanWrite)
            throw new ArgumentException("The CSV stream must be writable.", nameof(stream));

        await using var writer = new StreamWriter(
            stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            bufferSize: 65536, leaveOpen: true) { NewLine = "\n" };

        await writer.WriteLineAsync(Header.AsMemory(), cancellationToken).ConfigureAwait(false);
        long count = 0;
        DateTimeOffset? previous = null;

        await foreach (var tick in ticks.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (!tick.IsUsable)
                throw new InvalidDataException("Cannot write an unusable tick.");
            if (!string.Equals(tick.Symbol, symbol, StringComparison.Ordinal))
                throw new InvalidDataException("Tick symbol does not match the CSV symbol.");
            if (previous is { } p && tick.Time < p)
                throw new InvalidDataException("Ticks must be written in non-decreasing time order.");

            previous = tick.Time;
            var row = string.Create(CultureInfo.InvariantCulture,
                $"{tick.Time.UtcDateTime:yyyy-MM-ddTHH:mm:ss.fff}Z,{tick.Bid},{tick.Ask}");
            await writer.WriteLineAsync(row.AsMemory(), cancellationToken).ConfigureAwait(false);
            count++;
        }

        await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
        return count;
    }

    private static decimal ParseDecimal(string value, int lineNumber, string field)
    {
        const NumberStyles styles = NumberStyles.AllowLeadingWhite |
            NumberStyles.AllowTrailingWhite | NumberStyles.AllowDecimalPoint;

        if (!decimal.TryParse(value, styles, CultureInfo.InvariantCulture, out var result))
            throw InvalidRow(lineNumber, $"Field '{field}' is not a valid invariant decimal.");

        return result;
    }

    private static bool HasExplicitOffset(string value) =>
        value.EndsWith("Z", StringComparison.Ordinal) ||
        (value.Length >= 6 &&
         (value[^6] == '+' || value[^6] == '-') &&
         value[^3] == ':' &&
         char.IsDigit(value[^5]) && char.IsDigit(value[^4]) &&
         char.IsDigit(value[^2]) && char.IsDigit(value[^1]));

    private static InvalidDataException InvalidRow(int lineNumber, string reason) =>
        new($"Invalid tick CSV at line {lineNumber}: {reason}");
}
