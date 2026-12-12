// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;

namespace GoldEngine.MarketData;

/// <summary>
/// Builds candles from observed ticks: Bid open/high/low/close per UTC time bucket,
/// with the tick count as volume. Buckets without ticks produce no candle; nothing
/// is interpolated. MT5 charts are also drawn from Bid, but broker candles can
/// differ (server time zone, tick filtering), so these candles are a reproducible
/// research input, not a copy of the terminal's chart.
/// </summary>
public static class TickCandleAggregator
{
    private static readonly IReadOnlyDictionary<string, TimeSpan> Timeframes =
        new Dictionary<string, TimeSpan>(StringComparer.Ordinal)
        {
            ["M1"] = TimeSpan.FromMinutes(1),
            ["M2"] = TimeSpan.FromMinutes(2),
            ["M5"] = TimeSpan.FromMinutes(5),
            ["M15"] = TimeSpan.FromMinutes(15),
            ["M30"] = TimeSpan.FromMinutes(30),
            ["H1"] = TimeSpan.FromHours(1),
        };

    /// <summary>Parses M1, M2, M5, M15, M30 or H1 (exact case).</summary>
    public static bool TryParseTimeframe(string? name, out TimeSpan duration)
    {
        duration = default;
        return name is not null && Timeframes.TryGetValue(name, out duration);
    }

    public static IAsyncEnumerable<Candle> AggregateAsync(
        IAsyncEnumerable<QuoteTick> ticks,
        string symbol,
        TimeSpan timeframe,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticks);
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        if (!Timeframes.Values.Contains(timeframe))
            throw new ArgumentOutOfRangeException(nameof(timeframe), "Supported timeframes are M1, M2, M5, M15, M30 and H1.");

        return AggregateCoreAsync(ticks, symbol, timeframe, cancellationToken);
    }

    private static async IAsyncEnumerable<Candle> AggregateCoreAsync(
        IAsyncEnumerable<QuoteTick> ticks,
        string symbol,
        TimeSpan timeframe,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        Bucket? current = null;
        DateTimeOffset? previous = null;

        await foreach (var tick in ticks.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (tick is null || !tick.IsUsable)
                throw new InvalidDataException("Candle aggregation requires usable ticks (positive Bid/Ask, Ask >= Bid).");
            if (!string.Equals(tick.Symbol, symbol, StringComparison.Ordinal))
                throw new InvalidDataException("Tick symbol does not match the requested symbol.");
            if (previous is { } last && tick.Time < last)
                throw new InvalidDataException("Ticks must be in non-decreasing time order.");
            previous = tick.Time;

            var start = BucketStart(tick.Time, timeframe);
            if (current is not null && current.Start != start)
            {
                yield return current.ToCandle();
                current = null;
            }

            if (current is null)
                current = new Bucket(start, tick.Bid);
            else
                current.Add(tick.Bid);
        }

        if (current is not null)
            yield return current.ToCandle();
    }

    private static DateTimeOffset BucketStart(DateTimeOffset time, TimeSpan timeframe)
    {
        var utcTicks = time.UtcTicks;
        return new DateTimeOffset(utcTicks - utcTicks % timeframe.Ticks, TimeSpan.Zero);
    }

    private sealed class Bucket(DateTimeOffset start, decimal open)
    {
        private readonly decimal _open = open;
        private decimal _high = open;
        private decimal _low = open;
        private decimal _close = open;
        private long _count = 1;

        public DateTimeOffset Start { get; } = start;

        public void Add(decimal bid)
        {
            _high = Math.Max(_high, bid);
            _low = Math.Min(_low, bid);
            _close = bid;
            _count++;
        }

        public Candle ToCandle() => new(Start, _open, _high, _low, _close, _count);
    }
}
