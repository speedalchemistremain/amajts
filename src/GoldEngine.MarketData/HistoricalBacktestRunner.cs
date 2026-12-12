// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;

namespace GoldEngine.MarketData;

/// <summary>
/// Deterministic historical event runner. Strategy decisions and market quotes
/// are injected by the caller; this component does not infer fills, costs, or
/// quote data from OHLC candles and does not submit broker orders.
/// </summary>
public sealed class HistoricalBacktestRunner
{
    /// <summary>
    /// Runs strategy evaluation once per chronological candle. The quote provider
    /// must return an explicit quote for each candle; missing quotes fail closed.
    /// The callback owns any simulation/fill/accounting decisions and is awaited
    /// before the next candle is consumed.
    /// </summary>
    public async Task<int> RunAsync(
        IAsyncEnumerable<Candle> candles,
        InstrumentSpecification specification,
        Func<Candle, InstrumentSpecification, CancellationToken, ValueTask<HistoricalBacktestEvent>> onCandle,
        Func<Candle, CancellationToken, ValueTask<HistoricalQuote?>> quoteProvider,
        Func<HistoricalBacktestEvent, HistoricalQuote, InstrumentSpecification, CancellationToken, ValueTask> onEvent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candles);
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(onCandle);
        ArgumentNullException.ThrowIfNull(quoteProvider);
        ArgumentNullException.ThrowIfNull(onEvent);

        if (!specification.IsValid)
            throw new ArgumentException("A valid broker instrument specification is required.", nameof(specification));

        DateTimeOffset? previousTime = null;
        var count = 0;

        await foreach (var candle in candles.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!CandleValidation.IsUsable(candle))
                throw new InvalidDataException("Backtest encountered an invalid candle.");

            if (previousTime is { } previous && candle.Time <= previous)
                throw new InvalidDataException("Backtest candles must have strictly increasing timestamps.");

            var quote = await quoteProvider(candle, cancellationToken).ConfigureAwait(false);
            if (quote is null)
                throw new InvalidDataException($"No explicit Bid/Ask quote supplied for candle {candle.Time:O}.");

            quote.Validate(specification, candle.Time);

            var backtestEvent = await onCandle(candle, specification, cancellationToken).ConfigureAwait(false);
            ArgumentNullException.ThrowIfNull(backtestEvent);
            if (backtestEvent.Time != candle.Time)
                throw new InvalidDataException("Strategy event timestamp must match the current candle timestamp.");
            backtestEvent.Validate(specification, candle);

            await onEvent(backtestEvent, quote, specification, cancellationToken).ConfigureAwait(false);
            previousTime = candle.Time;
            count++;
        }

        return count;
    }
}

public sealed record HistoricalQuote(
    string Symbol,
    decimal Bid,
    decimal Ask,
    DateTimeOffset Time)
{
    public decimal Spread => Ask - Bid;

    public void Validate(InstrumentSpecification specification, DateTimeOffset candleTime)
    {
        ArgumentNullException.ThrowIfNull(specification);
        if (!specification.IsValid)
            throw new ArgumentException("Instrument specification is invalid.", nameof(specification));
        if (!string.Equals(Symbol, specification.Symbol, StringComparison.Ordinal))
            throw new InvalidDataException("Quote symbol does not match the instrument specification.");
        if (Bid <= 0m || Ask <= 0m || Ask < Bid)
            throw new InvalidDataException("Quote requires positive Bid and Ask with Ask >= Bid.");
        if (Time != candleTime)
            throw new InvalidDataException("Quote timestamp must exactly match the candle timestamp.");
    }
}

/// <summary>
/// An explicit strategy output for a single candle. No decision is inferred
/// from OHLC data; the strategy callback must provide this event.
/// </summary>
public sealed record HistoricalBacktestEvent(
    string Symbol,
    DateTimeOffset Time,
    DecisionStatus Status,
    string ReasonCode,
    TradeIntent? Intent = null)
{
    public void Validate(InstrumentSpecification specification, Candle candle)
    {
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(candle);
        if (!string.Equals(Symbol, specification.Symbol, StringComparison.Ordinal))
            throw new InvalidDataException("Event symbol does not match the instrument specification.");
        if (Time != candle.Time)
            throw new InvalidDataException("Event timestamp does not match the candle timestamp.");
        if (string.IsNullOrWhiteSpace(ReasonCode))
            throw new InvalidDataException("Event reason code is required.");
        if (!Enum.IsDefined(Status))
            throw new InvalidDataException("Event status is invalid.");
        if (Intent is not null)
        {
            if (Status != DecisionStatus.Approved)
                throw new InvalidDataException("Only an approved strategy event may contain an intent.");
            if (!string.Equals(Intent.Symbol, specification.Symbol, StringComparison.Ordinal))
                throw new InvalidDataException("Trade intent symbol does not match the instrument specification.");
            if (Intent.CreatedAt != Time)
                throw new InvalidDataException("Trade intent timestamp must match the current candle.");
            if (Intent.Volume <= 0m || Intent.EntryPrice <= 0m || Intent.StopPrice <= 0m)
                throw new InvalidDataException("Trade intent must have positive entry, stop, and volume.");
        }
    }
}
