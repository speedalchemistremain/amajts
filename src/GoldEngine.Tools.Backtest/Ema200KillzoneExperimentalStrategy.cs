// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.PositionManager;

namespace GoldEngine.Tools.Backtest;

/// <summary>
/// Backtest-only reconstruction of the real rule found by auditing the
/// BAKOME Gold Scalper source (2026-12-16): inside the 08-09h and 15-16h
/// server-time windows, buy above the H4 EMA200 and sell below it, with a
/// 2x ATR stop and 3x ATR target. The audited README advertised ICT concepts
/// (FVG, order blocks, liquidity) that the code calculated but never used in
/// any decision; none of that is reproduced here, and no author code was
/// copied. Not wired to order execution; no profitability is claimed.
/// </summary>
public sealed record Ema200KillzoneExperimentalOptions(
    int EmaPeriod = 200,
    int HigherTimeframeHours = 4,
    int FirstWindowStartHour = 8,
    int SecondWindowStartHour = 15,
    int WindowHours = 1,
    int AtrPeriod = 14,
    decimal StopAtrMultiple = 2m,
    decimal TargetAtrMultiple = 3m,
    int MaxTradesPerDay = 10,
    decimal? MaximumSpread = null)
{
    public bool IsValid =>
        EmaPeriod > 0 && HigherTimeframeHours > 0 &&
        FirstWindowStartHour is >= 0 and <= 23 &&
        SecondWindowStartHour is >= 0 and <= 23 &&
        WindowHours > 0 && WindowHours <= 24 &&
        AtrPeriod > 0 && StopAtrMultiple > 0m && TargetAtrMultiple > 0m &&
        MaxTradesPerDay > 0 &&
        (MaximumSpread is null or >= 0m);
}

public sealed class Ema200KillzoneExperimentalStrategy(
    Ema200KillzoneExperimentalOptions? options = null)
{
    public const string RuleName = "EMA200_KILLZONE_EXPERIMENTAL_V1";

    private readonly Ema200KillzoneExperimentalOptions _options =
        options ?? new Ema200KillzoneExperimentalOptions();
    private readonly Queue<Candle> _history = new();
    private decimal? _ema;
    private int _emaCloses;
    private DateTimeOffset? _bucketStart;
    private decimal _bucketClose;
    private DateOnly _tradesDay;
    private int _tradesToday;

    public HistoricalBacktestEvent Decide(
        Candle candle,
        InstrumentSpecification specification,
        PositionState? openPosition,
        HistoricalQuote quote)
    {
        ArgumentNullException.ThrowIfNull(candle);
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(quote);
        if (!_options.IsValid)
            throw new ArgumentException("Invalid EMA200 killzone experimental options.");
        if (!candle.IsValid)
            return NoTrade(specification, candle, "EMA200_INVALID_CANDLE");

        UpdateHigherTimeframe(candle);
        Remember(candle);

        if (openPosition is not null)
            return NoTrade(specification, candle, "EMA200_POSITION_OPEN");
        if (_ema is null || _emaCloses < _options.EmaPeriod ||
            _history.Count < _options.AtrPeriod + 1)
            return NoTrade(specification, candle, "EMA200_WARMUP");
        if (!InWindow(candle.Time))
            return NoTrade(specification, candle, "EMA200_OUTSIDE_WINDOW");

        var day = DateOnly.FromDateTime(candle.Time.UtcDateTime);
        if (day != _tradesDay)
        {
            _tradesDay = day;
            _tradesToday = 0;
        }
        if (_tradesToday >= _options.MaxTradesPerDay)
            return NoTrade(specification, candle, "EMA200_DAILY_LIMIT");
        if (_options.MaximumSpread is { } maxSpread && quote.Ask - quote.Bid > maxSpread)
            return NoTrade(specification, candle, "EMA200_SPREAD_TOO_WIDE");

        var atr = AverageTrueRange(_history.ToArray());
        if (atr is null or <= 0m)
            return NoTrade(specification, candle, "EMA200_NO_ATR");

        if (candle.Close > _ema.Value)
        {
            var entry = quote.Ask;
            return Enter(specification, candle, TradeSide.Buy, entry,
                entry - _options.StopAtrMultiple * atr.Value,
                entry + _options.TargetAtrMultiple * atr.Value);
        }
        if (candle.Close < _ema.Value)
        {
            var entry = quote.Bid;
            return Enter(specification, candle, TradeSide.Sell, entry,
                entry + _options.StopAtrMultiple * atr.Value,
                entry - _options.TargetAtrMultiple * atr.Value);
        }

        return NoTrade(specification, candle, "EMA200_ON_EMA");
    }

    private bool InWindow(DateTimeOffset time)
    {
        var hour = time.UtcDateTime.Hour;
        return InWindow(hour, _options.FirstWindowStartHour) ||
               InWindow(hour, _options.SecondWindowStartHour);
    }

    private bool InWindow(int hour, int startHour) =>
        (hour - startHour + 24) % 24 < _options.WindowHours;

    private void UpdateHigherTimeframe(Candle candle)
    {
        var utc = candle.Time.UtcDateTime;
        var bucketHour = utc.Hour / _options.HigherTimeframeHours * _options.HigherTimeframeHours;
        var bucket = new DateTimeOffset(
            utc.Year, utc.Month, utc.Day, bucketHour, 0, 0, TimeSpan.Zero);
        if (_bucketStart is { } current && bucket > current)
        {
            // Previous higher-timeframe candle is closed: only now may its
            // close enter the EMA, so the signal never repaints.
            _emaCloses++;
            var k = 2m / (_options.EmaPeriod + 1);
            _ema = _ema is null ? _bucketClose : _bucketClose * k + _ema.Value * (1m - k);
        }
        if (_bucketStart is null || bucket > _bucketStart.Value)
            _bucketStart = bucket;
        _bucketClose = candle.Close;
    }

    private HistoricalBacktestEvent Enter(
        InstrumentSpecification specification, Candle candle, TradeSide side,
        decimal entry, decimal stop, decimal target)
    {
        _tradesToday++;
        stop = AlignToTick(stop, specification.TickSize, roundUp: side == TradeSide.Sell);
        target = AlignToTick(target, specification.TickSize, roundUp: side == TradeSide.Sell);
        var intent = new TradeIntent(
            specification.Symbol, side, entry, stop, target, specification.MinimumVolume,
            candle.Time, RuleName,
            $"Experimental EMA200 killzone rule: stop {stop}, target {target}. Backtest only.");
        return new HistoricalBacktestEvent(
            specification.Symbol, candle.Time, DecisionStatus.Approved, "EMA200_KILLZONE_ENTRY", intent);
    }

    private void Remember(Candle candle)
    {
        _history.Enqueue(candle);
        while (_history.Count > _options.AtrPeriod + 1)
            _history.Dequeue();
    }

    private decimal? AverageTrueRange(Candle[] history)
    {
        if (history.Length < _options.AtrPeriod + 1)
            return null;
        var sum = 0m;
        for (var i = history.Length - _options.AtrPeriod; i < history.Length; i++)
        {
            var candle = history[i];
            var previousClose = history[i - 1].Close;
            sum += Math.Max(candle.High - candle.Low,
                Math.Max(Math.Abs(candle.High - previousClose),
                    Math.Abs(candle.Low - previousClose)));
        }
        return sum / _options.AtrPeriod;
    }

    private static decimal AlignToTick(decimal price, decimal tickSize, bool roundUp)
    {
        if (tickSize <= 0m)
            return price;
        var units = price / tickSize;
        var aligned = roundUp ? Math.Ceiling(units) : Math.Floor(units);
        return aligned * tickSize;
    }

    private static HistoricalBacktestEvent NoTrade(
        InstrumentSpecification specification, Candle candle, string reason) =>
        new(specification.Symbol, candle.Time, DecisionStatus.NoTrade, reason);
}
