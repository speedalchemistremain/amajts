// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.PositionManager;

namespace GoldEngine.Tools.Backtest;

/// <summary>
/// Donchian breakout with EMA trend alignment and ATR stop/target, backtest
/// only. Defaults follow the published real-tick audit found in research
/// (40-candle channel, EMA 50/200 alignment, 2.5x ATR stop); the fixed
/// 3.5x ATR target stands in for the trailing exit the backtest cannot do yet.
/// Not wired to order execution; no profitability is claimed.
/// </summary>
public sealed record DonchianExperimentalOptions(
    int ChannelCandles = 40,
    int EmaFast = 50,
    int EmaSlow = 200,
    decimal StopAtrMultiple = 2.5m,
    decimal TargetAtrMultiple = 3.5m,
    decimal? MaximumSpread = null)
{
    public bool IsValid =>
        ChannelCandles > 0 && EmaFast > 0 && EmaSlow > EmaFast &&
        StopAtrMultiple > 0m && TargetAtrMultiple > 0m &&
        (MaximumSpread is null or >= 0m);
}

public sealed class DonchianExperimentalStrategy(DonchianExperimentalOptions? options = null)
{
    public const string RuleName = "DONCHIAN_EXPERIMENTAL_V1";
    private const int AtrPeriod = 14;

    private readonly DonchianExperimentalOptions _options = options ?? new DonchianExperimentalOptions();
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
            throw new ArgumentException("Invalid Donchian experimental options.");
        if (!candle.IsValid)
            return NoTrade(specification, candle, "DON_INVALID_CANDLE");

        UpdateTrend(candle);

        if (openPosition is not null)
        {
            Remember(candle);
            return NoTrade(specification, candle, "DON_POSITION_OPEN");
        }
        if (_history.Count < Math.Max(_options.ChannelCandles, AtrPeriod + 1) ||
            _emaCandles < _options.EmaSlow || _emaFast is null || _emaSlow is null)
        {
            Remember(candle);
            return NoTrade(specification, candle, "DON_WARMUP");
        }
        if (_options.MaximumSpread is { } maxSpread && quote.Ask - quote.Bid > maxSpread)
        {
            Remember(candle);
            return NoTrade(specification, candle, "DON_SPREAD_TOO_WIDE");
        }

        var history = _history.ToArray();
        var channel = history[^_options.ChannelCandles..];
        var channelHigh = channel.Max(c => c.High);
        var channelLow = channel.Min(c => c.Low);
        var atr = AverageTrueRange(history);
        if (atr is null or <= 0m)
        {
            Remember(candle);
            return NoTrade(specification, candle, "DON_NO_ATR");
        }

        if (candle.Close > channelHigh && _emaFast.Value > _emaSlow.Value)
        {
            var entry = quote.Ask;
            return Enter(specification, candle, TradeSide.Buy, entry,
                entry - _options.StopAtrMultiple * atr.Value,
                entry + _options.TargetAtrMultiple * atr.Value);
        }
        if (candle.Close < channelLow && _emaFast.Value < _emaSlow.Value)
        {
            var entry = quote.Bid;
            return Enter(specification, candle, TradeSide.Sell, entry,
                entry + _options.StopAtrMultiple * atr.Value,
                entry - _options.TargetAtrMultiple * atr.Value);
        }

        Remember(candle);
        return NoTrade(specification, candle, "DON_INSIDE_CHANNEL");
    }

    private HistoricalBacktestEvent Enter(
        InstrumentSpecification specification, Candle candle, TradeSide side,
        decimal entry, decimal stop, decimal target)
    {
        _history.Clear();
        stop = AlignToTick(stop, specification.TickSize, roundUp: side == TradeSide.Sell);
        target = AlignToTick(target, specification.TickSize, roundUp: side == TradeSide.Sell);
        var intent = new TradeIntent(
            specification.Symbol, side, entry, stop, target, specification.MinimumVolume,
            candle.Time, RuleName,
            $"Experimental Donchian breakout: stop {stop}, target {target}. Backtest only.");
        return new HistoricalBacktestEvent(
            specification.Symbol, candle.Time, DecisionStatus.Approved, "DON_BREAKOUT_ENTRY", intent);
    }

    private void Remember(Candle candle)
    {
        _history.Enqueue(candle);
        var capacity = Math.Max(_options.ChannelCandles, AtrPeriod + 1);
        while (_history.Count > capacity)
            _history.Dequeue();
    }

    private void UpdateTrend(Candle candle)
    {
        if (candle.Time == _emaLastTime)
            return;
        _emaLastTime = candle.Time;
        _emaCandles++;
        _emaFast = _emaFast is null ? candle.Close
            : candle.Close * (2m / (_options.EmaFast + 1)) + _emaFast.Value * (1m - 2m / (_options.EmaFast + 1));
        _emaSlow = _emaSlow is null ? candle.Close
            : candle.Close * (2m / (_options.EmaSlow + 1)) + _emaSlow.Value * (1m - 2m / (_options.EmaSlow + 1));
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
