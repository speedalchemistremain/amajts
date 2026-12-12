// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.MarketData;

namespace GoldEngine.MT5;

/// <summary>
/// Read-only boundary for MT5 market data. No order placement, modification,
/// cancellation, portfolio, or transaction operations are exposed.
/// </summary>
public interface IReadOnlyMt5Adapter : IAsyncDisposable
{
    bool IsConnected { get; }

    Task ConnectAsync(CancellationToken cancellationToken);

    Task<InstrumentSpecification> GetInstrumentSpecificationAsync(
        string symbol,
        CancellationToken cancellationToken);

    IAsyncEnumerable<Candle> SubscribeCandlesAsync(
        string symbol,
        string timeframe,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reads recorded Bid/Ask ticks in [fromUtc, toUtc). Read-only history; no subscription
    /// to live trading and no order capability.
    /// </summary>
    IAsyncEnumerable<QuoteTick> GetHistoricalTicksAsync(
        string symbol,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        CancellationToken cancellationToken);
}

/// <summary>
/// Narrow transport contract for an MT5 market-data session.
/// An implementation must connect only to the MT5/StockSharp market-data
/// session and must not create or expose a transaction session.
/// </summary>
public interface IReadOnlyMt5MarketDataTransport : IAsyncDisposable
{
    Task ConnectAsync(CancellationToken cancellationToken);

    Task<InstrumentSpecification> GetInstrumentSpecificationAsync(
        string symbol,
        CancellationToken cancellationToken);

    IAsyncEnumerable<Candle> SubscribeCandlesAsync(
        string symbol,
        string timeframe,
        CancellationToken cancellationToken);

    /// <summary>
    /// Reads recorded Bid/Ask ticks in [fromUtc, toUtc). Read-only history; no subscription
    /// to live trading and no order capability.
    /// </summary>
    IAsyncEnumerable<QuoteTick> GetHistoricalTicksAsync(
        string symbol,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        CancellationToken cancellationToken);
}
