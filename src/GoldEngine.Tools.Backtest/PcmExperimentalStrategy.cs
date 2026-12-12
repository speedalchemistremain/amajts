// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.PositionManager;

namespace GoldEngine.Tools.Backtest;

public enum PcmStopMode
{
    /// <summary>Stop at the middle of the four-candle cycle.</summary>
    Mid,

    /// <summary>Stop at the opposite side of the four-candle cycle.</summary>
    Opposite
}

/// <summary>
/// Explicit parameters for the experimental PCM translation. Ranges and spread
/// are in price units of the traded symbol, never in assumed points or pips.
/// </summary>
public sealed record PcmExperimentalOptions(
    decimal? MinimumRange = null,
    decimal? MaximumRange = null,
    decimal? MaximumSpread = null,
    decimal TargetPercentOfRange = 90m,
    PcmStopMode StopMode = PcmStopMode.Mid,
    bool NeutralZone = false,
    decimal? MinimumRangeAtrMultiple = null,
    int TrendEmaFast = 0,
    int TrendEmaSlow = 0,
    bool Fade = false)
{
    public bool IsValid =>
        (MinimumRange is null or > 0m) &&
        (MaximumRange is null or > 0m) &&
        (MinimumRange is null || MaximumRange is null || MaximumRange >= MinimumRange) &&
        (MaximumSpread is null or >= 0m) &&
        (MinimumRangeAtrMultiple is null or > 0m) &&
        ((TrendEmaFast == 0 && TrendEmaSlow == 0) ||
         (TrendEmaFast > 0 && TrendEmaSlow > TrendEmaFast)) &&
        TargetPercentOfRange is > 0m and <= 200m;
}

/// <summary>
/// Experimental, backtest-only translation of the Fimathe PCM idea chosen by the
/// owner: a cycle is the high/low range of the previous four closed candles; a
/// later candle closing outside that range is the breakout trigger; the target
/// projects a configurable percentage of the range from the broken level
/// (default 90%, i.e. a 100% projection with a 10% discount); the stop is the
/// cycle middle or the opposite side. After an entry the history is cleared, so
/// a fresh four-candle cycle must form before the next signal (a simplified
/// "costura").
///
/// This is NOT the canonical Fimathe PCM: the repository research register
/// (docs/PCM_M5_XAUUSD_RESEARCH.md) records that the creator's exact marking
/// time, minimum channel size, entry, stop and target rules are not yet
/// validated from primary sources. This strategy exists so those choices can be
/// measured on historical ticks instead of argued about. It must not be wired
/// to demo or live order execution until the rules are validated and the
/// backtest on the owner's broker data supports it. Volume is the broker
/// minimum; risk-based sizing is a later, separate step.
/// </summary>
public sealed class PcmExperimentalStrategy(PcmExperimentalOptions? options = null)
{
    public const string RuleName = "PCM_EXPERIMENTAL_V1";
    public const int CycleCandles = 4;

    private readonly PcmExperimentalOptions _options = options ?? new PcmExperimentalOptions();
    private const int HistoryCapacity = 64;
    private const int AtrPeriod = 14;

    private readonly Queue<Candle> _history = new();
    private decimal? _emaFast;
    private decimal? _emaSlow;
    private int _emaCandles;
    private DateTimeOffset _emaLastTime;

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
            throw new ArgumentException("Invalid PCM experimental options.");
        if (!candle.IsValid)
            return NoTrade(specification, candle, "PCM_INVALID_CANDLE");

        UpdateTrend(candle);

        if (openPosition is not null)
        {
            Remember(candle);
            return NoTrade(specification, candle, "PCM_POSITION_OPEN");
        }

        if (_history.Count < CycleCandles)
        {
            Remember(candle);
            return NoTrade(specification, candle, "PCM_BUILDING_CYCLE");
        }

        var history = _history.ToArray();
        var cycle = history[^CycleCandles..];
        var cycleHigh = cycle.Max(c => c.High);
        var cycleLow = cycle.Min(c => c.Low);
        var range = cycleHigh - cycleLow;

        if (range <= 0m)
        {
            Remember(candle);
            return NoTrade(specification, candle, "PCM_EMPTY_RANGE");
        }
        if (_options.MinimumRange is { } minimum && range < minimum)
        {
            Remember(candle);
            return NoTrade(specification, candle, "PCM_RANGE_TOO_SMALL");
        }
        if (_options.MaximumRange is { } maximum && range > maximum)
        {
            Remember(candle);
            return NoTrade(specification, candle, "PCM_RANGE_TOO_LARGE");
        }
        if (_options.MaximumSpread is { } maxSpread && quote.Ask - quote.Bid > maxSpread)
        {
            Remember(candle);
            return NoTrade(specification, candle, "PCM_SPREAD_TOO_WIDE");
        }

        if (_options.MinimumRangeAtrMultiple is { } atrMultiple)
        {
            var atr = AverageTrueRange(history);
            if (atr is null || range < atrMultiple * atr.Value)
            {
                Remember(candle);
                return NoTrade(specification, candle, "PCM_RANGE_BELOW_ATR_MULTIPLE");
            }
        }

        // Neutral-zone direction (published PCM rule): the side is set by the
        // most recent close before the cycle that closed outside it. A breakout
        // against that side, or with no prior outside close, is not a signal.
        var direction = 0;
        if (_options.NeutralZone)
        {
            for (var i = history.Length - CycleCandles - 1; i >= 0; i--)
            {
                if (history[i].Close > cycleHigh) { direction = 1; break; }
                if (history[i].Close < cycleLow) { direction = -1; break; }
            }
            if (direction == 0)
            {
                Remember(candle);
                return NoTrade(specification, candle, "PCM_NO_NEUTRAL_ZONE_DIRECTION");
            }
        }

        var trend = 0;
        if (_options.TrendEmaFast > 0)
        {
            if (_emaCandles < _options.TrendEmaSlow || _emaFast is null || _emaSlow is null)
            {
                Remember(candle);
                return NoTrade(specification, candle, "PCM_TREND_WARMUP");
            }
            trend = _emaFast.Value > _emaSlow.Value ? 1 : _emaFast.Value < _emaSlow.Value ? -1 : 0;
            if (trend == 0)
            {
                Remember(candle);
                return NoTrade(specification, candle, "PCM_NO_TREND");
            }
        }

        var projection = range * _options.TargetPercentOfRange / 100m;
        var mid = (cycleHigh + cycleLow) / 2m;

        if (_options.Fade && candle.Close > cycleHigh)
        {
            // Fade variant: sell the upside breakout back toward the cycle
            // middle, stop half a range beyond the broken level.
            var fadeEntry = quote.Bid;
            var fadeStop = cycleHigh + range / 2m;
            if (mid >= fadeEntry || fadeStop <= quote.Ask)
            {
                Remember(candle);
                return NoTrade(specification, candle, "PCM_TARGET_ALREADY_PASSED");
            }
            return Enter(specification, candle, TradeSide.Sell, fadeEntry, fadeStop, mid, cycleHigh, cycleLow);
        }

        if (_options.Fade && candle.Close < cycleLow)
        {
            var fadeEntry = quote.Ask;
            var fadeStop = cycleLow - range / 2m;
            if (mid <= fadeEntry || fadeStop >= quote.Bid)
            {
                Remember(candle);
                return NoTrade(specification, candle, "PCM_TARGET_ALREADY_PASSED");
            }
            return Enter(specification, candle, TradeSide.Buy, fadeEntry, fadeStop, mid, cycleHigh, cycleLow);
        }

        if (candle.Close > cycleHigh && direction >= 0 && trend >= 0)
        {
            var entry = quote.Ask;
            var stop = _options.StopMode == PcmStopMode.Mid ? mid : cycleLow;
            var target = cycleHigh + projection;
            if (target <= entry || stop >= entry)
            {
                Remember(candle);
                return NoTrade(specification, candle, "PCM_TARGET_ALREADY_PASSED");
            }
            return Enter(specification, candle, TradeSide.Buy, entry, stop, target, cycleHigh, cycleLow);
        }

        if (candle.Close < cycleLow && direction <= 0 && trend <= 0)
        {
            var entry = quote.Bid;
            var stop = _options.StopMode == PcmStopMode.Mid ? mid : cycleHigh;
            var target = cycleLow - projection;
            if (target >= entry || stop <= entry)
            {
                Remember(candle);
                return NoTrade(specification, candle, "PCM_TARGET_ALREADY_PASSED");
            }
            return Enter(specification, candle, TradeSide.Sell, entry, stop, target, cycleHigh, cycleLow);
        }

        Remember(candle);
        return NoTrade(specification, candle, "PCM_INSIDE_CYCLE");
    }

    private HistoricalBacktestEvent Enter(
        InstrumentSpecification specification,
        Candle candle,
        TradeSide side,
        decimal entry,
        decimal stop,
        decimal target,
        decimal cycleHigh,
        decimal cycleLow)
    {
        // Simplified costura: a fresh cycle must form after every entry, so the
        // same breakout can never be re-entered.
        _history.Clear();
        // Cycle mid and projected target rarely land on the broker tick grid;
        // align them conservatively (stop further, target nearer) so the
        // intent is always placeable at the broker's tick size.
        stop = AlignToTick(stop, specification.TickSize, roundUp: side == TradeSide.Sell);
        target = AlignToTick(target, specification.TickSize, roundUp: side == TradeSide.Sell);
        var intent = new TradeIntent(
            specification.Symbol, side, entry, stop, target, specification.MinimumVolume,
            candle.Time, RuleName,
            $"Experimental PCM breakout: cycle {cycleLow}-{cycleHigh}, stop {stop}, target {target}. " +
            "Backtest only; not canonical Fimathe.");
        return new HistoricalBacktestEvent(
            specification.Symbol, candle.Time, DecisionStatus.Approved, "PCM_BREAKOUT_ENTRY", intent);
    }

    private static decimal AlignToTick(decimal price, decimal tickSize, bool roundUp)
    {
        if (tickSize <= 0m)
            return price;
        var ticks = price / tickSize;
        var aligned = roundUp ? decimal.Ceiling(ticks) : decimal.Floor(ticks);
        return aligned * tickSize;
    }

    private void Remember(Candle candle)
    {
        _history.Enqueue(candle);
        while (_history.Count > HistoryCapacity)
            _history.Dequeue();
    }

    private void UpdateTrend(Candle candle)
    {
        if (_options.TrendEmaFast == 0 || candle.Time == _emaLastTime)
            return;
        _emaLastTime = candle.Time;
        _emaCandles++;
        _emaFast = _emaFast is null ? candle.Close
            : candle.Close * (2m / (_options.TrendEmaFast + 1)) + _emaFast.Value * (1m - 2m / (_options.TrendEmaFast + 1));
        _emaSlow = _emaSlow is null ? candle.Close
            : candle.Close * (2m / (_options.TrendEmaSlow + 1)) + _emaSlow.Value * (1m - 2m / (_options.TrendEmaSlow + 1));
    }

    private static decimal? AverageTrueRange(Candle[] history)
    {
        if (history.Length < AtrPeriod + 1)
            return null;
        var sum = 0m;
        for (var i = history.Length - AtrPeriod; i < history.Length; i++)
        {
            var candle = history[i];
            var previousClose = history[i - 1].Close;
            sum += Math.Max(candle.High - candle.Low,
                Math.Max(Math.Abs(candle.High - previousClose),
                    Math.Abs(candle.Low - previousClose)));
        }
        return sum / AtrPeriod;
    }

    private static HistoricalBacktestEvent NoTrade(
        InstrumentSpecification specification, Candle candle, string reason) =>
        new(specification.Symbol, candle.Time, DecisionStatus.NoTrade, reason);
}
