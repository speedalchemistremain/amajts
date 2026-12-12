// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.PositionManager;

namespace GoldEngine.Tools.Backtest;

/// <summary>
/// Experimental backtest-only translation of the public MST IQUANK recipe
/// described in the MST Tools video (April 2026): Heikin Ashi signal on a
/// higher timeframe built from closed base candles, RSI/ATR/ADX filters
/// against sideways markets, 1x ATR stop and 2.5x ATR target. The original
/// EA is a broker-locked black box distributed through affiliate links; it
/// was not downloaded or used, and no broker lock is reproduced. The
/// backtest engine holds one position with a single target, so the video's
/// partial exits (50/30/20 at 2.5x/5x/7.5x ATR) are simplified to one exit
/// at TP1 (2.5x ATR); see docs/IQUANK_HA_EXPERIMENTAL.md. Not wired to order
/// execution; no profitability is claimed.
/// </summary>
public sealed record IquankHaExperimentalOptions(
    int HtfMultiple = 18,
    int RsiPeriod = 14,
    int AtrPeriod = 20,
    int AdxPeriod = 14,
    decimal AdxMinimum = 20m,
    decimal RsiMinimum = 30m,
    decimal RsiMaximum = 70m,
    decimal StopAtrMultiple = 1.0m,
    decimal TargetAtrMultiple = 2.5m,
    bool LondonNewYorkOnly = false,
    decimal? MaximumSpread = null)
{
    public bool IsValid =>
        HtfMultiple > 1 && RsiPeriod > 1 && AtrPeriod > 1 && AdxPeriod > 1 &&
        AdxMinimum >= 0m && AdxMinimum <= 100m &&
        RsiMinimum >= 0m && RsiMinimum < 50m &&
        RsiMaximum > 50m && RsiMaximum <= 100m &&
        StopAtrMultiple > 0m && TargetAtrMultiple > 0m &&
        (MaximumSpread is null or >= 0m);
}

public sealed class IquankHaExperimentalStrategy(IquankHaExperimentalOptions? options = null)
{
    public const string RuleName = "IQUANK_HA_EXPERIMENTAL_V1";

    private readonly IquankHaExperimentalOptions _options = options ?? new IquankHaExperimentalOptions();
    private readonly Queue<Candle> _history = new();
    private DateTimeOffset _lastCandleTime;
    private int _bucketCount;
    private decimal _bucketOpen;
    private decimal _bucketHigh;
    private decimal _bucketLow;
    private decimal _bucketClose;
    private decimal? _previousHaOpen;
    private decimal? _previousHaClose;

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
            throw new ArgumentException("Invalid IQUANK HA experimental options.");
        if (!candle.IsValid)
            return NoTrade(specification, candle, "IQU_INVALID_CANDLE");
        if (candle.Time == _lastCandleTime)
            return NoTrade(specification, candle, "IQU_DUPLICATE_CANDLE");
        _lastCandleTime = candle.Time;

        Remember(candle);
        var flip = UpdateHigherTimeframe(candle);

        if (openPosition is not null)
            return NoTrade(specification, candle, "IQU_POSITION_OPEN");
        if (flip is null)
            return NoTrade(specification, candle, "IQU_NO_HTF_FLIP");

        var history = _history.ToArray();
        var atr = AverageTrueRange(history, _options.AtrPeriod);
        var rsi = RelativeStrengthIndex(history, _options.RsiPeriod);
        var adx = AverageDirectionalIndex(history, _options.AdxPeriod);
        if (atr is null or <= 0m || rsi is null || adx is null)
            return NoTrade(specification, candle, "IQU_WARMUP");
        if (adx.Value < _options.AdxMinimum)
            return NoTrade(specification, candle, "IQU_ADX_TOO_LOW");
        if (_options.MaximumSpread is { } maxSpread && quote.Ask - quote.Bid > maxSpread)
            return NoTrade(specification, candle, "IQU_SPREAD_TOO_WIDE");
        if (_options.LondonNewYorkOnly && !IsLondonNewYorkOverlap(candle.Time))
            return NoTrade(specification, candle, "IQU_OUTSIDE_SESSION");

        if (flip == TradeSide.Buy && rsi.Value >= 50m && rsi.Value <= _options.RsiMaximum)
        {
            var entry = quote.Ask;
            return Enter(specification, candle, TradeSide.Buy, entry,
                entry - _options.StopAtrMultiple * atr.Value,
                entry + _options.TargetAtrMultiple * atr.Value);
        }
        if (flip == TradeSide.Sell && rsi.Value <= 50m && rsi.Value >= _options.RsiMinimum)
        {
            var entry = quote.Bid;
            return Enter(specification, candle, TradeSide.Sell, entry,
                entry + _options.StopAtrMultiple * atr.Value,
                entry - _options.TargetAtrMultiple * atr.Value);
        }

        return NoTrade(specification, candle, "IQU_RSI_FILTER");
    }

    /// <summary>
    /// Aggregates base candles into one higher-timeframe candle per
    /// <see cref="IquankHaExperimentalOptions.HtfMultiple"/> closed base
    /// candles and returns the direction when the closed Heikin Ashi candle
    /// flips color versus the previous closed one. The in-progress bucket
    /// never signals, so there is no repaint.
    /// </summary>
    private TradeSide? UpdateHigherTimeframe(Candle candle)
    {
        if (_bucketCount == 0)
        {
            _bucketOpen = candle.Open;
            _bucketHigh = candle.High;
            _bucketLow = candle.Low;
        }
        else
        {
            _bucketHigh = Math.Max(_bucketHigh, candle.High);
            _bucketLow = Math.Min(_bucketLow, candle.Low);
        }
        _bucketClose = candle.Close;
        _bucketCount++;
        if (_bucketCount < _options.HtfMultiple)
            return null;
        _bucketCount = 0;

        var haClose = (_bucketOpen + _bucketHigh + _bucketLow + _bucketClose) / 4m;
        var haOpen = _previousHaOpen is { } previousOpen && _previousHaClose is { } previousClose
            ? (previousOpen + previousClose) / 2m
            : (_bucketOpen + _bucketClose) / 2m;
        TradeSide? flip = null;
        if (_previousHaOpen is { } prevOpen && _previousHaClose is { } prevClose)
        {
            var wasBullish = prevClose > prevOpen;
            var isBullish = haClose > haOpen;
            if (isBullish && !wasBullish)
                flip = TradeSide.Buy;
            else if (!isBullish && wasBullish)
                flip = TradeSide.Sell;
        }
        _previousHaOpen = haOpen;
        _previousHaClose = haClose;
        return flip;
    }

    private void Remember(Candle candle)
    {
        _history.Enqueue(candle);
        var capacity = Math.Max(_options.AtrPeriod, Math.Max(_options.RsiPeriod, _options.AdxPeriod * 2)) + 2;
        while (_history.Count > capacity)
            _history.Dequeue();
    }

    /// <summary>Approximate London/New York overlap in UTC; ignores daylight saving shifts.</summary>
    private static bool IsLondonNewYorkOverlap(DateTimeOffset time)
    {
        var hour = time.UtcDateTime.Hour;
        return hour >= 12 && hour < 16;
    }

    private HistoricalBacktestEvent Enter(
        InstrumentSpecification specification, Candle candle, TradeSide side,
        decimal entry, decimal stop, decimal target)
    {
        stop = AlignToTick(stop, specification.TickSize, roundUp: side == TradeSide.Sell);
        target = AlignToTick(target, specification.TickSize, roundUp: side == TradeSide.Sell);
        var intent = new TradeIntent(
            specification.Symbol, side, entry, stop, target, specification.MinimumVolume,
            candle.Time, RuleName,
            $"Experimental IQUANK HA flip: stop {stop}, target {target}. Backtest only.");
        return new HistoricalBacktestEvent(
            specification.Symbol, candle.Time, DecisionStatus.Approved, "IQU_HTF_FLIP_ENTRY", intent);
    }

    public static decimal? AverageTrueRange(Candle[] history, int period)
    {
        if (history.Length < period + 1)
            return null;
        decimal? atr = null;
        for (var i = 1; i < history.Length; i++)
        {
            var candle = history[i];
            var previousClose = history[i - 1].Close;
            var trueRange = Math.Max(candle.High - candle.Low,
                Math.Max(Math.Abs(candle.High - previousClose),
                    Math.Abs(candle.Low - previousClose)));
            atr = atr is null ? trueRange : (atr.Value * (period - 1) + trueRange) / period;
        }
        return atr;
    }

    public static decimal? RelativeStrengthIndex(Candle[] history, int period)
    {
        if (history.Length < period + 1)
            return null;
        decimal? averageGain = null;
        decimal? averageLoss = null;
        for (var i = 1; i < history.Length; i++)
        {
            var change = history[i].Close - history[i - 1].Close;
            var gain = Math.Max(change, 0m);
            var loss = Math.Max(-change, 0m);
            averageGain = averageGain is null ? gain : (averageGain.Value * (period - 1) + gain) / period;
            averageLoss = averageLoss is null ? loss : (averageLoss.Value * (period - 1) + loss) / period;
        }
        if (averageGain is null || averageLoss is null)
            return null;
        if (averageLoss.Value == 0m)
            return averageGain.Value == 0m ? 50m : 100m;
        var rs = averageGain.Value / averageLoss.Value;
        return 100m - 100m / (1m + rs);
    }

    public static decimal? AverageDirectionalIndex(Candle[] history, int period)
    {
        if (history.Length < period * 2 + 1)
            return null;
        decimal? smoothedTrueRange = null;
        decimal? smoothedPlusDm = null;
        decimal? smoothedMinusDm = null;
        decimal? adx = null;
        for (var i = 1; i < history.Length; i++)
        {
            var candle = history[i];
            var previous = history[i - 1];
            var trueRange = Math.Max(candle.High - candle.Low,
                Math.Max(Math.Abs(candle.High - previous.Close),
                    Math.Abs(candle.Low - previous.Close)));
            var upMove = candle.High - previous.High;
            var downMove = previous.Low - candle.Low;
            var plusDm = upMove > downMove && upMove > 0m ? upMove : 0m;
            var minusDm = downMove > upMove && downMove > 0m ? downMove : 0m;

            smoothedTrueRange = Smooth(smoothedTrueRange, trueRange, period);
            smoothedPlusDm = Smooth(smoothedPlusDm, plusDm, period);
            smoothedMinusDm = Smooth(smoothedMinusDm, minusDm, period);
            if (smoothedTrueRange is null or <= 0m)
                continue;
            var plusDi = 100m * smoothedPlusDm!.Value / smoothedTrueRange.Value;
            var minusDi = 100m * smoothedMinusDm!.Value / smoothedTrueRange.Value;
            var diSum = plusDi + minusDi;
            var dx = diSum == 0m ? 0m : 100m * Math.Abs(plusDi - minusDi) / diSum;
            adx = adx is null ? dx : (adx.Value * (period - 1) + dx) / period;
        }
        return adx;
    }

    private static decimal Smooth(decimal? previous, decimal value, int period) =>
        previous is null ? value : previous.Value - previous.Value / period + value;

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
