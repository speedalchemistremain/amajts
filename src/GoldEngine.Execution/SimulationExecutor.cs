using GoldEngine.Core;

namespace GoldEngine.Execution;

public sealed record SimulatedFill(
    string Symbol,
    TradeSide Side,
    decimal RequestedPrice,
    decimal QuotePrice,
    decimal FillPrice,
    decimal Volume,
    decimal Spread,
    decimal SlippageTicks,
    decimal Commission,
    DateTimeOffset Time,
    ExecutionMode Mode);

/// <summary>
/// Local simulation only. This class has no broker connector and cannot submit orders.
/// </summary>
public sealed class SimulationExecutor
{
    /// <summary>
    /// Simulates an immediate market fill from an explicit Bid/Ask quote.
    /// Buy fills use Ask; Sell fills use Bid. Slippage is adverse and expressed in ticks.
    /// Commission is supplied per lot in the account currency.
    /// </summary>
    public SimulatedFill Fill(
        TradeIntent intent,
        InstrumentSpecification specification,
        decimal bid,
        decimal ask,
        decimal slippageTicks,
        decimal commissionPerLot,
        DateTimeOffset fillTime,
        ExecutionMode mode)
    {
        ArgumentNullException.ThrowIfNull(intent);
        ArgumentNullException.ThrowIfNull(specification);

        if (!specification.IsValid)
            throw new ArgumentException("Instrument specification is invalid.", nameof(specification));

        if (!Enum.IsDefined(mode))
            throw new ArgumentOutOfRangeException(nameof(mode));

        if (!specification.IsTradableVolume(intent.Volume))
            throw new ArgumentOutOfRangeException(nameof(intent), "Volume violates broker minimum, step, or maximum.");

        if (intent.EntryPrice <= 0m)
            throw new ArgumentOutOfRangeException(nameof(intent), "Requested entry price must be positive.");

        if (!string.Equals(intent.Symbol, specification.Symbol, StringComparison.Ordinal))
            throw new ArgumentException("Intent symbol does not match the instrument specification.", nameof(specification));

        if (bid <= 0m)
            throw new ArgumentOutOfRangeException(nameof(bid));

        if (ask <= 0m || ask < bid)
            throw new ArgumentOutOfRangeException(nameof(ask), "Ask must be positive and greater than or equal to Bid.");

        if (slippageTicks < 0m)
            throw new ArgumentOutOfRangeException(nameof(slippageTicks));

        if (commissionPerLot < 0m)
            throw new ArgumentOutOfRangeException(nameof(commissionPerLot));

        var quotePrice = intent.Side == TradeSide.Buy ? ask : bid;
        var slippagePrice = slippageTicks * specification.TickSize;
        var unroundedFill = intent.Side == TradeSide.Buy
            ? quotePrice + slippagePrice
            : quotePrice - slippagePrice;

        // Round away from the trader so tick rounding never improves the simulated fill.
        var fillPrice = intent.Side == TradeSide.Buy
            ? RoundUpToTick(unroundedFill, specification.TickSize)
            : RoundDownToTick(unroundedFill, specification.TickSize);

        if (fillPrice <= 0m)
            throw new ArgumentOutOfRangeException(
                nameof(slippageTicks),
                "The simulated Sell fill would be zero or negative.");

        // Tick rounding can make the realized fill worse than the requested
        // slippage. Store the realized amount so downstream accounting charges
        // the actual simulated execution cost.
        var realizedSlippageTicks = intent.Side == TradeSide.Buy
            ? (fillPrice - quotePrice) / specification.TickSize
            : (quotePrice - fillPrice) / specification.TickSize;

        return new SimulatedFill(
            intent.Symbol,
            intent.Side,
            intent.EntryPrice,
            quotePrice,
            fillPrice,
            intent.Volume,
            ask - bid,
            realizedSlippageTicks,
            commissionPerLot * intent.Volume,
            fillTime,
            mode);
    }

    private static decimal RoundUpToTick(decimal price, decimal tickSize) =>
        decimal.Ceiling(price / tickSize) * tickSize;

    private static decimal RoundDownToTick(decimal price, decimal tickSize) =>
        decimal.Floor(price / tickSize) * tickSize;
}

