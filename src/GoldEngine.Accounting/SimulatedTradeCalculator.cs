using GoldEngine.Core;
using GoldEngine.Execution;

namespace GoldEngine.Accounting;

/// <summary>Creates financial records from explicit entry and exit simulation fills.</summary>
public static class SimulatedTradeCalculator
{
    /// <summary>
    /// Calculates gross PnL from midpoint movement using the supplied tick size.
    /// A winning move is converted with <see cref="InstrumentSpecification.TickValue"/>;
    /// a losing move, spread, and slippage use <see cref="InstrumentSpecification.LossTickValue"/>,
    /// the same value position sizing uses. Spread, slippage, and fill commissions
    /// are recorded separately, so they are not counted twice.
    /// </summary>
    public static SimulatedTrade CreateClosedTrade(
        string tradeId,
        SimulatedFill entryFill,
        SimulatedFill exitFill,
        InstrumentSpecification specification,
        string session,
        string exitReason,
        decimal swapCost = 0m,
        decimal otherFees = 0m)
    {
        ArgumentNullException.ThrowIfNull(entryFill);
        ArgumentNullException.ThrowIfNull(exitFill);
        ArgumentNullException.ThrowIfNull(specification);

        if (!specification.IsValid)
            throw new ArgumentException("Instrument specification is invalid.", nameof(specification));

        ValidateFill(entryFill, specification, nameof(entryFill));
        ValidateFill(exitFill, specification, nameof(exitFill));

        if (entryFill.Side == exitFill.Side)
            throw new ArgumentException("Exit fill must close the entry side.", nameof(exitFill));
        if (entryFill.Volume != exitFill.Volume)
            throw new ArgumentException("Entry and exit fill volumes must match.", nameof(exitFill));
        if (exitFill.Time < entryFill.Time)
            throw new ArgumentException("Exit fill time must not precede entry fill time.", nameof(exitFill));
        if (entryFill.Mode != exitFill.Mode)
            throw new ArgumentException("Entry and exit fills must use the same execution mode.", nameof(exitFill));

        var entryMid = Midpoint(entryFill);
        var exitMid = Midpoint(exitFill);
        if (entryMid <= 0m || exitMid <= 0m)
            throw new ArgumentException("Fill quotes and spread imply a non-positive midpoint.");

        var signedPriceMove = entryFill.Side == TradeSide.Buy
            ? exitMid - entryMid
            : entryMid - exitMid;
        var volume = entryFill.Volume;
        var grossTickValue = signedPriceMove < 0m ? specification.LossTickValue : specification.TickValue;
        var grossPnl = signedPriceMove / specification.TickSize * grossTickValue * volume;
        var spreadCost = (entryFill.Spread + exitFill.Spread) / 2m
            / specification.TickSize * specification.LossTickValue * volume;
        var slippageCost = (entryFill.SlippageTicks + exitFill.SlippageTicks)
            * specification.LossTickValue * volume;

        var trade = new SimulatedTrade(
            tradeId,
            entryFill.Symbol,
            specification.AccountCurrency!,
            entryFill.Side,
            volume,
            entryFill.Time,
            exitFill.Time,
            entryFill.FillPrice,
            exitFill.FillPrice,
            grossPnl,
            spreadCost,
            entryFill.Commission + exitFill.Commission,
            slippageCost,
            session,
            exitReason,
            swapCost,
            otherFees);

        trade.Validate();
        return trade;
    }

    private static void ValidateFill(
        SimulatedFill fill,
        InstrumentSpecification specification,
        string parameterName)
    {
        if (!string.Equals(fill.Symbol, specification.Symbol, StringComparison.Ordinal))
            throw new ArgumentException("Fill symbol does not match the instrument specification.", parameterName);
        if (!Enum.IsDefined(fill.Side) || !Enum.IsDefined(fill.Mode))
            throw new ArgumentOutOfRangeException(parameterName, "Fill side or execution mode is invalid.");
        if (fill.Time == default)
            throw new ArgumentException("Fill time is required.", parameterName);
        if (fill.RequestedPrice <= 0m || fill.QuotePrice <= 0m || fill.FillPrice <= 0m || fill.Volume <= 0m)
            throw new ArgumentOutOfRangeException(parameterName, "Requested/quoted/filled prices and volume must be positive.");
        if (fill.Spread < 0m || fill.SlippageTicks < 0m || fill.Commission < 0m)
            throw new ArgumentOutOfRangeException(parameterName, "Fill spread, slippage, and commission must be non-negative.");
    }

    private static decimal Midpoint(SimulatedFill fill) => fill.Side == TradeSide.Buy
        ? fill.QuotePrice - fill.Spread / 2m
        : fill.QuotePrice + fill.Spread / 2m;
}
