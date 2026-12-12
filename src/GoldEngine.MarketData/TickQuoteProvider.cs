// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;

namespace GoldEngine.MarketData;

/// <summary>
/// Turns an ordered tick stream into one executable quote per candle for
/// <see cref="HistoricalBacktestRunner"/>.
///
/// Rule: for a candle that opens at T and lasts <c>candleDuration</c>, the quote
/// is the last observed tick with time &lt; T + candleDuration (the last quote known
/// when that candle closed). Ticks at or after the close are never used, so the
/// quote cannot see the future. If no tick exists, or the last one is older than
/// <c>maxStaleness</c> at the candle close, the provider returns null and the
/// runner fails closed. The returned quote carries the observed Bid/Ask unchanged
/// and is labelled with the candle timestamp; <see cref="LastSourceTickTime"/>
/// keeps the real tick time for audit.
/// </summary>
public sealed class TickQuoteProvider : IAsyncDisposable
{
    private readonly IAsyncEnumerator<QuoteTick> _ticks;
    private readonly string _symbol;
    private readonly TimeSpan _candleDuration;
    private readonly TimeSpan _maxStaleness;
    private QuoteTick? _pending;
    private QuoteTick? _last;
    private DateTimeOffset? _previousCandle;
    private DateTimeOffset? _previousTickTime;
    private IReadOnlyList<QuoteTick>? _lastCandleTicks;
    private bool _exhausted;

    public TickQuoteProvider(
        IAsyncEnumerable<QuoteTick> ticks,
        string symbol,
        TimeSpan candleDuration,
        TimeSpan maxStaleness,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(ticks);
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        if (candleDuration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(candleDuration), "Candle duration must be positive.");
        if (maxStaleness < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(maxStaleness), "Maximum staleness must not be negative.");

        _ticks = ticks.GetAsyncEnumerator(cancellationToken);
        _symbol = symbol;
        _candleDuration = candleDuration;
        _maxStaleness = maxStaleness;
    }

    /// <summary>Time of the source tick behind the most recent returned quote.</summary>
    public DateTimeOffset? LastSourceTickTime { get; private set; }

    /// <summary>Compatible with the quote-provider callback of <see cref="HistoricalBacktestRunner"/>.</summary>
    public async ValueTask<HistoricalQuote?> GetQuoteAsync(Candle candle, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candle);
        cancellationToken.ThrowIfCancellationRequested();

        if (_previousCandle is { } previous && candle.Time <= previous)
            throw new InvalidDataException("Candles must be requested in strictly increasing time order.");
        _previousCandle = candle.Time;
        _lastCandleTicks = null;

        var close = candle.Time + _candleDuration;
        var consumed = new List<QuoteTick>();
        while (true)
        {
            if (_pending is null && !_exhausted)
                await AdvanceAsync(cancellationToken).ConfigureAwait(false);
            if (_pending is null || _pending.Time >= close)
                break;
            _last = _pending;
            consumed.Add(_pending);
            _pending = null;
        }

        _lastCandleTicks = consumed.AsReadOnly();
        LastSourceTickTime = null;
        if (_last is null || close - _last.Time > _maxStaleness)
            return null;

        LastSourceTickTime = _last.Time;
        return new HistoricalQuote(_symbol, _last.Bid, _last.Ask, candle.Time);
    }

    /// <summary>
    /// The ticks consumed while building the quote for <paramref name="candleTime"/>:
    /// every tick not yet consumed by an earlier request and before this candle's close,
    /// in source order. When candles are missing, this includes the ticks of the skipped
    /// period. Compatible with the exit-tick callback of
    /// <c>HistoricalTradeLifecycle</c>. Only the most recently quoted candle can be
    /// requested, so a caller can never read ticks from a later candle.
    /// </summary>
    public ValueTask<IReadOnlyList<QuoteTick>> GetCandleTicksAsync(
        DateTimeOffset candleTime,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_previousCandle != candleTime || _lastCandleTicks is null)
            throw new InvalidOperationException(
                "Ticks can only be requested for the candle that was quoted last.");
        return ValueTask.FromResult(_lastCandleTicks);
    }

    private async ValueTask AdvanceAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!await _ticks.MoveNextAsync().ConfigureAwait(false))
        {
            _exhausted = true;
            return;
        }

        var tick = _ticks.Current ?? throw new InvalidDataException("Tick source returned null.");
        if (!tick.IsUsable)
            throw new InvalidDataException("Tick source returned an unusable tick.");
        if (!string.Equals(tick.Symbol, _symbol, StringComparison.Ordinal))
            throw new InvalidDataException("Tick symbol does not match the provider symbol.");
        if (_previousTickTime is { } previous && tick.Time < previous)
            throw new InvalidDataException("Ticks must be in non-decreasing time order.");

        _previousTickTime = tick.Time;
        _pending = tick;
    }

    public ValueTask DisposeAsync() => _ticks.DisposeAsync();
}
