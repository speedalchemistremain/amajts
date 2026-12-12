// 📡 free trading signals — daily picks: https://194-242-56-10.sslip.io/m/gh
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using GoldEngine.Core;

namespace GoldEngine.MarketData;

/// <summary>
/// Reads a strict CSV candle file without sorting, repairing, or synthesizing
/// rows. The timestamp must contain an explicit UTC designator or numeric offset.
/// </summary>
public static class HistoricalCandleCsvReader
{
    private const string Header = "time,open,high,low,close,volume";

    /// <summary>
    /// Reads UTF-8 CSV rows in source order. The stream remains open after enumeration.
    /// Decimal values use invariant culture and a dot decimal separator.
    /// </summary>
    public static async IAsyncEnumerable<Candle> ReadAsync(
        Stream stream,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
            throw new ArgumentException("The CSV stream must be readable.", nameof(stream));

        using var reader = new StreamReader(
            stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true,
            bufferSize: 1024, leaveOpen: true);

        var lineNumber = 1;
        var header = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
        if (!string.Equals(header, Header, StringComparison.Ordinal))
            throw new InvalidDataException($"Invalid candle CSV header at line 1. Expected: {Header}");

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var line = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
            if (line is null)
                yield break;

            lineNumber++;
            var fields = line.Split(',');
            if (fields.Length != 6)
                throw InvalidRow(lineNumber, "Expected exactly six comma-separated fields.");

            var timestamp = fields[0].Trim();
            if (!HasExplicitOffset(timestamp) ||
                !DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var time))
                throw InvalidRow(lineNumber, "Timestamp must be ISO-8601 with Z or an explicit ±HH:mm offset.");

            var open = ParseDecimal(fields[1], lineNumber, "open");
            var high = ParseDecimal(fields[2], lineNumber, "high");
            var low = ParseDecimal(fields[3], lineNumber, "low");
            var close = ParseDecimal(fields[4], lineNumber, "close");
            var volume = ParseDecimal(fields[5], lineNumber, "volume");

            var candle = new Candle(time, open, high, low, close, volume);
            if (!CandleValidation.IsUsable(candle))
                throw InvalidRow(lineNumber, "Candle values failed market-data validation.");

            yield return candle;
        }
    }

    private static decimal ParseDecimal(string value, int lineNumber, string field)
    {
        const NumberStyles styles = NumberStyles.AllowLeadingWhite |
            NumberStyles.AllowTrailingWhite | NumberStyles.AllowLeadingSign |
            NumberStyles.AllowDecimalPoint;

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
        new($"Invalid candle CSV at line {lineNumber}: {reason}");
}
