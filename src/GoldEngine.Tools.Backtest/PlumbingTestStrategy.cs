using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.PositionManager;

namespace GoldEngine.Tools.Backtest;

/// <summary>
/// A pipeline check, not a trading strategy: whenever flat it enters at the candle's
/// executable quote, alternating buy and sell, with the minimum broker volume and a
/// stop and target a fixed number of ticks beyond the quote. It encodes no market
/// rule and says nothing about profitability. It exists so a run on real tick data
/// exercises fills, exits, costs and accounting end to end.
/// </summary>
public sealed class PlumbingTestStrategy(int stopTicks, int targetTicks)
{
    public const string RuleName = "PLUMBING_TEST";

    private TradeSide _nextSide = TradeSide.Buy;

    public HistoricalBacktestEvent Decide(
        Candle candle,
        InstrumentSpecification specification,
        PositionState? openPosition,
        HistoricalQuote quote)
    {
        ArgumentNullException.ThrowIfNull(candle);
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(quote);

        if (openPosition is not null)
            return NoTrade(specification, candle, "PLUMBING_TEST_POSITION_OPEN");

        var stopDistance = stopTicks * specification.TickSize;
        var targetDistance = targetTicks * specification.TickSize;
        var side = _nextSide;
        _nextSide = side == TradeSide.Buy ? TradeSide.Sell : TradeSide.Buy;

        // Buy fills at Ask and exits at Bid; sell fills at Bid and exits at Ask.
        var intent = side == TradeSide.Buy
            ? Intent(specification, candle, side, quote.Ask, quote.Bid - stopDistance, quote.Ask + targetDistance)
            : Intent(specification, candle, side, quote.Bid, quote.Ask + stopDistance, quote.Bid - targetDistance);

        return new HistoricalBacktestEvent(
            specification.Symbol, candle.Time, DecisionStatus.Approved, "PLUMBING_TEST_ENTRY", intent);
    }

    private static TradeIntent Intent(
        InstrumentSpecification specification,
        Candle candle,
        TradeSide side,
        decimal entry,
        decimal stop,
        decimal target) =>
        new(specification.Symbol, side, entry, stop, target, specification.MinimumVolume, candle.Time,
            RuleName, "Pipeline check entry; not a trading signal.");

    public static HistoricalBacktestEvent NoTrade(InstrumentSpecification specification, Candle candle, string reason) =>
        new(specification.Symbol, candle.Time, DecisionStatus.NoTrade, reason);
}
