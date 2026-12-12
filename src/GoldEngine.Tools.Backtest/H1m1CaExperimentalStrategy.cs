// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.Execution;
using GoldEngine.MarketData;
using GoldEngine.PositionManager;

namespace GoldEngine.Tools.Backtest;

/// <summary>
/// Parameters translated from the H1M1_PRO 1.6 settings screenshot the owner
/// shared on 2026-12-15, with the safety ceilings this repository requires.
/// Point values are broker points converted with the symbol specification
/// (<see cref="InstrumentSpecification.Point"/>, falling back to tick size);
/// they are never assumed to be pips. The screenshot showed an unlimited
/// martingale (maximum turns 0) and daily limits off: those two settings are
/// deliberately NOT reproduced. Every ceiling here is finite, validated, and
/// there is no sentinel value that disables it.
/// </summary>
public sealed record H1m1CaExperimentalOptions(
    decimal BaseVolume = 0.01m,
    int CaHours = 4,
    decimal MinimumCaRangePoints = 600m,
    decimal SliceMaximumRangePoints = 300m,
    decimal StopOffsetPoints = 100m,
    int MaximumTakeProfitsPerDay = 3,
    int MaximumRecoveryLevels = 3,
    decimal MartingaleMultiplier = 2m,
    decimal MaximumVolume = 0.08m,
    decimal MaximumCumulativeLoss = 100m,
    decimal? MaximumSpread = null)
{
    public bool IsValid =>
        BaseVolume > 0m &&
        CaHours is > 0 and <= 24 &&
        MinimumCaRangePoints > 0m &&
        SliceMaximumRangePoints > 0m &&
        StopOffsetPoints >= 0m &&
        MaximumTakeProfitsPerDay > 0 &&
        MaximumRecoveryLevels is >= 0 and <= 10 &&
        MartingaleMultiplier >= 1m &&
        MaximumVolume >= BaseVolume &&
        MaximumCumulativeLoss > 0m &&
        (MaximumSpread is null or >= 0m);
}

/// <summary>
/// Experimental, backtest-only reconstruction of the observable H1M1_PRO 1.6
/// behaviour: a channel (CA) measured by wicks over the previous
/// <see cref="H1m1CaExperimentalOptions.CaHours"/> hours, a minimum CA range,
/// slicing ("fatiada") of the range into bands no wider than the configured
/// maximum, breakout entries on both sides, stop beyond the opposite channel
/// line plus the configured offset, direction reversal on stop with capped
/// martingale volume progression, and a daily take-profit count cap.
///
/// This is NOT the original robot and does not claim equivalence: the .ex5 is
/// a black box, no .set file was provided, and several rules (exact CA
/// anchoring, target projection, slice exit management, entry timing inside
/// the candle) are inferred, not observed. See
/// docs/H1M1_CA_EXPERIMENTAL.md for the inferred-vs-unknown register. It must
/// not be wired to demo or live order execution.
/// </summary>
public sealed class H1m1CaExperimentalStrategy(H1m1CaExperimentalOptions? options = null)
{
    public const string RuleName = "H1M1_CA_EXPERIMENTAL_V1";

    private readonly H1m1CaExperimentalOptions _options = options ?? new H1m1CaExperimentalOptions();
    private readonly StopReversalSimulator _recovery = new();
    private readonly Queue<Candle> _history = new();

    private RecoverySequenceState? _sequence;
    private TradeIntent? _openIntent;
    private (decimal High, decimal Low, decimal Slice)? _channel;
    private bool _pendingReversal;
    private RecoveryExitReason? _observedExit;
    private DateOnly _day;
    private int _takeProfitsToday;
    private bool _haltedToday;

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
            throw new ArgumentException("Invalid H1M1 CA experimental options.");
        if (!candle.IsValid)
            return NoTrade(specification, candle, "H1M1_INVALID_CANDLE");

        RollDay(candle.Time);

        if (openPosition is not null)
        {
            ObserveExit(candle);
            Remember(candle);
            return NoTrade(specification, candle, "H1M1_POSITION_OPEN");
        }

        // The lifecycle closed our position since the last decision. Infer the
        // exit from the levels we set: stop wins when both were touched
        // (conservative, same rule as PositionRules.EvaluateExit).
        if (_openIntent is not null)
            RegisterExit(candle, specification);

        if (_haltedToday)
        {
            Remember(candle);
            return NoTrade(specification, candle, "H1M1_HALTED_TODAY");
        }
        if (_takeProfitsToday >= _options.MaximumTakeProfitsPerDay)
        {
            Remember(candle);
            return NoTrade(specification, candle, "H1M1_DAILY_TP_LIMIT");
        }
        if (_options.MaximumSpread is { } maxSpread && quote.Ask - quote.Bid > maxSpread)
        {
            Remember(candle);
            return NoTrade(specification, candle, "H1M1_SPREAD_TOO_WIDE");
        }

        if (_pendingReversal && _channel is { } reversalChannel && _sequence is not null)
        {
            _pendingReversal = false;
            return Enter(specification, candle, quote, reversalChannel,
                _sequence.CurrentSide, _sequence.CurrentVolume, reversal: true);
        }

        var channel = MeasureChannel(candle, specification);
        if (channel is null)
        {
            Remember(candle);
            return NoTrade(specification, candle, "H1M1_BUILDING_CA");
        }

        var (high, low, slice) = channel.Value;
        if (candle.Close > high)
            return Enter(specification, candle, quote, channel.Value, TradeSide.Buy,
                _options.BaseVolume, reversal: false);
        if (candle.Close < low)
            return Enter(specification, candle, quote, channel.Value, TradeSide.Sell,
                _options.BaseVolume, reversal: false);

        Remember(candle);
        return NoTrade(specification, candle, "H1M1_INSIDE_CA");
    }

    private void ObserveExit(Candle candle)
    {
        if (_openIntent is null || _observedExit is not null || candle.Time <= _openIntent.CreatedAt)
            return;
        var intent = _openIntent;
        var stopTouched = intent.Side == TradeSide.Buy
            ? candle.Low <= intent.StopPrice
            : candle.High >= intent.StopPrice;
        var targetTouched = intent.TargetPrice is { } target &&
            (intent.Side == TradeSide.Buy ? candle.High >= target : candle.Low <= target);
        if (stopTouched)
            _observedExit = RecoveryExitReason.StopLoss;
        else if (targetTouched)
            _observedExit = RecoveryExitReason.TakeProfit;
    }

    private void RegisterExit(Candle candle, InstrumentSpecification specification)
    {
        var intent = _openIntent!;
        _openIntent = null;
        var stopTouched = _observedExit == RecoveryExitReason.StopLoss;
        var targetTouched = _observedExit == RecoveryExitReason.TakeProfit;
        _observedExit = null;

        if (!stopTouched && !targetTouched)
        {
            // Closed for a reason we cannot see (end of data, gap): reset the
            // sequence rather than guessing a reversal.
            _sequence = null;
            _pendingReversal = false;
            return;
        }

        _sequence ??= _recovery.Start(intent.Side, _options.BaseVolume, RecoveryOptions());
        if (!stopTouched)
        {
            _takeProfitsToday++;
            _sequence = _recovery.OnExit(_sequence, RecoveryExitReason.TakeProfit, 0m,
                RecoveryOptions()).NextState;
            _pendingReversal = false;
            return;
        }

        var estimatedLoss = EstimateLoss(intent, specification);
        var decision = _recovery.OnExit(_sequence, RecoveryExitReason.StopLoss,
            -estimatedLoss, RecoveryOptions());
        _sequence = decision.NextState;
        if (decision.ShouldOpenNextPosition)
        {
            _pendingReversal = true;
        }
        else
        {
            // A ceiling (levels, volume or cumulative loss) stopped the
            // sequence: no more entries today. This is the safety behaviour
            // the screenshot's unlimited setting does not have.
            _haltedToday = decision.IsHalted;
            _pendingReversal = false;
            if (!decision.IsHalted)
                _sequence = null;
        }
    }

    private HistoricalBacktestEvent Enter(
        InstrumentSpecification specification,
        Candle candle,
        HistoricalQuote quote,
        (decimal High, decimal Low, decimal Slice) channel,
        TradeSide side,
        decimal volume,
        bool reversal)
    {
        if (!specification.IsTradableVolume(volume))
        {
            _haltedToday = true;
            Remember(candle);
            return NoTrade(specification, candle, "H1M1_VOLUME_OFF_GRID");
        }

        var point = specification.Point is { } p && p > 0m ? p : specification.TickSize;
        var offset = _options.StopOffsetPoints * point;
        decimal entry, stop, target;
        if (side == TradeSide.Buy)
        {
            entry = quote.Ask;
            stop = channel.Low - offset;
            target = channel.High + channel.Slice;
        }
        else
        {
            entry = quote.Bid;
            stop = channel.High + offset;
            target = channel.Low - channel.Slice;
        }

        stop = AlignToTick(stop, specification.TickSize, roundUp: side == TradeSide.Sell);
        target = AlignToTick(target, specification.TickSize, roundUp: false);
        if ((side == TradeSide.Buy && (stop >= entry || target <= entry)) ||
            (side == TradeSide.Sell && (stop <= entry || target >= entry)))
        {
            Remember(candle);
            return NoTrade(specification, candle, "H1M1_LEVELS_ALREADY_PASSED");
        }

        _channel = channel;
        if (!reversal || _sequence is null)
            _sequence = _recovery.Start(side, _options.BaseVolume, RecoveryOptions());
        var intent = new TradeIntent(
            specification.Symbol, side, entry, stop, target, volume,
            candle.Time, RuleName,
            $"Experimental H1M1 CA {(reversal ? "reversal" : "breakout")}: " +
            $"CA {channel.Low}-{channel.High}, slice {channel.Slice}, stop {stop}, target {target}, " +
            $"recovery level {_sequence.RecoveryLevel}. Backtest only; not the original robot.");
        _openIntent = intent;
        Remember(candle);
        return new HistoricalBacktestEvent(
            specification.Symbol, candle.Time, DecisionStatus.Approved,
            reversal ? "H1M1_REVERSAL_ENTRY" : "H1M1_BREAKOUT_ENTRY", intent);
    }

    private (decimal High, decimal Low, decimal Slice)? MeasureChannel(
        Candle candle, InstrumentSpecification specification)
    {
        var start = candle.Time.AddHours(-_options.CaHours);
        var window = _history.Where(c => c.Time >= start && c.Time < candle.Time).ToArray();
        // Require real coverage of the CA window, not a handful of candles:
        // the oldest candle must start within one hour of the window start.
        if (window.Length < 4 || window[0].Time > start.AddHours(1))
            return null;

        var high = window.Max(c => c.High);
        var low = window.Min(c => c.Low);
        var range = high - low;
        var point = specification.Point is { } p && p > 0m ? p : specification.TickSize;
        if (range < _options.MinimumCaRangePoints * point)
            return null;

        var sliceMaximum = _options.SliceMaximumRangePoints * point;
        var slices = Math.Max(1m, decimal.Ceiling(range / sliceMaximum));
        return (high, low, range / slices);
    }

    private decimal EstimateLoss(TradeIntent intent, InstrumentSpecification specification)
    {
        if (specification.TickSize <= 0m)
            return 0m;
        var distance = Math.Abs(intent.EntryPrice - intent.StopPrice);
        return distance / specification.TickSize * specification.LossTickValue * intent.Volume;
    }

    private RecoverySequenceOptions RecoveryOptions() => new(
        EnableStopReversal: true,
        EnableMartingale: true,
        _options.MartingaleMultiplier,
        _options.MaximumRecoveryLevels,
        _options.MaximumVolume,
        _options.MaximumCumulativeLoss);

    private void RollDay(DateTimeOffset time)
    {
        var day = DateOnly.FromDateTime(time.UtcDateTime);
        if (day == _day)
            return;
        _day = day;
        _takeProfitsToday = 0;
        _haltedToday = false;
        if (_openIntent is null)
        {
            _sequence = null;
            _pendingReversal = false;
        }
    }

    private void Remember(Candle candle)
    {
        _history.Enqueue(candle);
        var cutoff = candle.Time.AddHours(-_options.CaHours - 1);
        while (_history.Count > 0 && _history.Peek().Time < cutoff)
            _history.Dequeue();
    }

    private static decimal AlignToTick(decimal price, decimal tickSize, bool roundUp)
    {
        if (tickSize <= 0m)
            return price;
        var ticks = price / tickSize;
        return (roundUp ? decimal.Ceiling(ticks) : decimal.Floor(ticks)) * tickSize;
    }

    private static HistoricalBacktestEvent NoTrade(
        InstrumentSpecification specification, Candle candle, string reason) =>
        new(specification.Symbol, candle.Time, DecisionStatus.NoTrade, reason);
}
