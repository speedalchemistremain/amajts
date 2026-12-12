// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using System.Globalization;
using System.Text;

namespace GoldEngine.MarketData;

/// <summary>
/// Thresholds for <see cref="TickQualityAnalyzer"/>. They only decide what is
/// reported; nothing is filtered or corrected.
/// </summary>
/// <param name="GapThreshold">A time between consecutive ticks longer than this is reported as a gap.</param>
/// <param name="SpreadThreshold">A spread (Ask - Bid, in price units) wider than this is reported.</param>
/// <param name="MaxListedItems">How many gaps, wide spreads and same-millisecond times are listed; counts are always complete.</param>
public sealed record TickQualityOptions(
    TimeSpan GapThreshold,
    decimal SpreadThreshold,
    int MaxListedItems = 20)
{
    public bool IsValid => GapThreshold > TimeSpan.Zero && SpreadThreshold > 0m && MaxListedItems >= 0;
}

public sealed record TickGap(DateTimeOffset From, DateTimeOffset To)
{
    public TimeSpan Duration => To - From;
}

/// <summary>Read-only description of a tick file. The data itself is never changed.</summary>
public sealed record TickQualityReport(
    string Symbol,
    long TickCount,
    DateTimeOffset? FirstTickTime,
    DateTimeOffset? LastTickTime,
    decimal? MinimumSpread,
    decimal? MaximumSpread,
    decimal? AverageSpread,
    long GapCount,
    TimeSpan? LargestGap,
    IReadOnlyList<TickGap> Gaps,
    long WideSpreadCount,
    IReadOnlyList<QuoteTick> WideSpreads,
    /// <summary>Ticks whose timestamp equals the previous tick's (n ticks at one time count n - 1).</summary>
    long SameMillisecondTickCount,
    IReadOnlyList<DateTimeOffset> SameMillisecondTimes)
{
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    public string Describe()
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{Symbol} ticks={TickCount}");
        if (TickCount == 0)
            return text.ToString();

        text.Append(CultureInfo.InvariantCulture, $" first={Format(FirstTickTime!.Value)} last={Format(LastTickTime!.Value)}");
        text.AppendLine();
        text.Append(CultureInfo.InvariantCulture,
            $"spread min={MinimumSpread} max={MaximumSpread} avg={AverageSpread:0.#####}");
        text.AppendLine();
        text.Append(CultureInfo.InvariantCulture, $"gaps={GapCount}");
        if (LargestGap is { } largest)
            text.Append(CultureInfo.InvariantCulture, $" (largest {Seconds(largest)} s)");
        foreach (var gap in Gaps)
        {
            text.AppendLine();
            text.Append(CultureInfo.InvariantCulture, $"  {Format(gap.From)} -> {Format(gap.To)} ({Seconds(gap.Duration)} s)");
        }

        text.AppendLine();
        text.Append(CultureInfo.InvariantCulture, $"wide spreads={WideSpreadCount}");
        foreach (var tick in WideSpreads)
        {
            text.AppendLine();
            text.Append(CultureInfo.InvariantCulture, $"  {Format(tick.Time)} bid={tick.Bid} ask={tick.Ask} spread={tick.Spread}");
        }

        text.AppendLine();
        text.Append(CultureInfo.InvariantCulture, $"same-millisecond ticks={SameMillisecondTickCount}");
        foreach (var time in SameMillisecondTimes)
        {
            text.AppendLine();
            text.Append(CultureInfo.InvariantCulture, $"  {Format(time)}");
        }

        return text.ToString();
    }

    private static string Format(DateTimeOffset time) =>
        time.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture);

    private static string Seconds(TimeSpan span) =>
        span.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);
}

/// <summary>
/// Reports gaps, wide spreads and ticks sharing a millisecond in a tick stream.
/// It only describes the data: ticks are never dropped, sorted or repaired. A
/// stream that is not valid tick data (wrong symbol, unusable tick, time going
/// backwards) fails closed instead of being described.
/// </summary>
public static class TickQualityAnalyzer
{
    public static async Task<TickQualityReport> AnalyzeAsync(
        IAsyncEnumerable<QuoteTick> ticks,
        string symbol,
        TickQualityOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticks);
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        ArgumentNullException.ThrowIfNull(options);
        if (!options.IsValid)
            throw new ArgumentException("Tick quality thresholds must be positive and the list size non-negative.", nameof(options));

        var state = new State(options.MaxListedItems);
        await foreach (var tick in ticks.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            Validate(tick, symbol, state.Last?.Time);
            state.Add(tick, options);
        }

        return state.ToReport(symbol);
    }

    private static void Validate(QuoteTick? tick, string symbol, DateTimeOffset? previous)
    {
        if (tick is null || !tick.IsUsable)
            throw new InvalidDataException("Tick quality requires usable ticks (positive Bid/Ask, Ask >= Bid).");
        if (!string.Equals(tick.Symbol, symbol, StringComparison.Ordinal))
            throw new InvalidDataException("Tick symbol does not match the requested symbol.");
        if (previous is { } last && tick.Time < last)
            throw new InvalidDataException("Ticks must be in non-decreasing time order.");
    }

    private sealed class State(int maxListed)
    {
        private readonly List<TickGap> _gaps = [];
        private readonly List<QuoteTick> _wideSpreads = [];
        private readonly List<DateTimeOffset> _sameMillisecondTimes = [];
        private long _count;
        private long _gapCount;
        private long _wideCount;
        private long _sameMillisecondCount;
        private decimal _spreadSum;
        private decimal? _minimumSpread;
        private decimal? _maximumSpread;
        private TimeSpan? _largestGap;
        private DateTimeOffset? _first;

        public QuoteTick? Last { get; private set; }

        public void Add(QuoteTick tick, TickQualityOptions options)
        {
            var spread = tick.Spread;
            _count++;
            _first ??= tick.Time;
            _spreadSum += spread;
            _minimumSpread = _minimumSpread is { } min ? Math.Min(min, spread) : spread;
            _maximumSpread = _maximumSpread is { } max ? Math.Max(max, spread) : spread;

            if (spread > options.SpreadThreshold)
            {
                _wideCount++;
                AddListed(_wideSpreads, tick);
            }

            if (Last is { } previous)
                CompareWithPrevious(previous, tick, options);

            Last = tick;
        }

        private void CompareWithPrevious(QuoteTick previous, QuoteTick tick, TickQualityOptions options)
        {
            var elapsed = tick.Time - previous.Time;
            if (elapsed > options.GapThreshold)
            {
                _gapCount++;
                _largestGap = _largestGap is { } largest && largest >= elapsed ? largest : elapsed;
                AddListed(_gaps, new TickGap(previous.Time, tick.Time));
            }

            if (tick.Time == previous.Time)
            {
                _sameMillisecondCount++;
                if (_sameMillisecondTimes.Count == 0 || _sameMillisecondTimes[^1] != tick.Time)
                    AddListed(_sameMillisecondTimes, tick.Time);
            }
        }

        private void AddListed<T>(List<T> list, T item)
        {
            if (list.Count < maxListed)
                list.Add(item);
        }

        public TickQualityReport ToReport(string symbol) => new(
            symbol,
            _count,
            _first,
            Last?.Time,
            _minimumSpread,
            _maximumSpread,
            _count == 0 ? null : _spreadSum / _count,
            _gapCount,
            _largestGap,
            _gaps.AsReadOnly(),
            _wideCount,
            _wideSpreads.AsReadOnly(),
            _sameMillisecondCount,
            _sameMillisecondTimes.AsReadOnly());
    }
}
