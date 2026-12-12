// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using System.Runtime.CompilerServices;
using GoldEngine.Core;
using GoldEngine.MarketData;

namespace GoldEngine.MT5;

/// <summary>
/// Validating adapter over a market-data-only MT5 transport.
/// The transport is deliberately injected so the StockSharp market-data
/// session can be hosted separately from any transaction-capable session.
/// </summary>
public sealed class Mt5ReadOnlyAdapter : IReadOnlyMt5Adapter
{
    private readonly IReadOnlyMt5MarketDataTransport _transport;
    private readonly SemaphoreSlim _connectionLock = new(1, 1);
    private int _connected;
    private int _disposed;

    public Mt5ReadOnlyAdapter(IReadOnlyMt5MarketDataTransport transport)
    {
        ArgumentNullException.ThrowIfNull(transport);
        _transport = transport;
    }

    public bool IsConnected => Volatile.Read(ref _connected) == 1;

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        ThrowIfDisposed();

        await _connectionLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfDisposed();
            if (IsConnected)
                return;

            await _transport.ConnectAsync(cancellationToken).ConfigureAwait(false);
            Volatile.Write(ref _connected, 1);
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    public async Task<InstrumentSpecification> GetInstrumentSpecificationAsync(
        string symbol,
        CancellationToken cancellationToken)
    {
        EnsureConnected();
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);

        var specification = await _transport
            .GetInstrumentSpecificationAsync(symbol, cancellationToken)
            .ConfigureAwait(false);

        if (!specification.IsValid)
            throw new InvalidDataException("The broker returned an invalid instrument specification.");

        if (!string.Equals(specification.Symbol, symbol, StringComparison.Ordinal))
            throw new InvalidDataException("The broker returned a specification for a different symbol.");

        return specification;
    }

    public async IAsyncEnumerable<Candle> SubscribeCandlesAsync(
        string symbol,
        string timeframe,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        EnsureConnected();
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        ArgumentException.ThrowIfNullOrWhiteSpace(timeframe);

        var previousTime = DateTimeOffset.MinValue;
        await foreach (var candle in _transport
            .SubscribeCandlesAsync(symbol, timeframe, cancellationToken)
            .WithCancellation(cancellationToken)
            .ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!CandleValidation.IsUsable(candle))
                throw new InvalidDataException("The MT5 transport emitted an invalid or unfinished candle.");

            if (candle.Time < previousTime)
                throw new InvalidDataException("The MT5 transport emitted candles out of chronological order.");

            previousTime = candle.Time;
            yield return candle;
        }
    }

    public async IAsyncEnumerable<QuoteTick> GetHistoricalTicksAsync(
        string symbol,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        EnsureConnected();
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        if (fromUtc == default || toUtc == default)
            throw new ArgumentException("Tick range bounds are required.");
        if (fromUtc >= toUtc)
            throw new ArgumentException("Tick range start must be before its end.", nameof(fromUtc));

        DateTimeOffset? previousTime = null;
        await foreach (var tick in _transport
            .GetHistoricalTicksAsync(symbol, fromUtc, toUtc, cancellationToken)
            .WithCancellation(cancellationToken)
            .ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (tick is null || !tick.IsUsable)
                throw new InvalidDataException("The MT5 transport emitted an invalid tick (Bid/Ask must be positive, Ask >= Bid).");

            if (!string.Equals(tick.Symbol, symbol, StringComparison.Ordinal))
                throw new InvalidDataException("The MT5 transport emitted a tick for a different symbol.");

            if (tick.Time < fromUtc || tick.Time >= toUtc)
                throw new InvalidDataException("The MT5 transport emitted a tick outside the requested range.");

            if (previousTime is { } previous && tick.Time < previous)
                throw new InvalidDataException("The MT5 transport emitted ticks out of chronological order.");

            previousTime = tick.Time;
            yield return tick;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        await _connectionLock.WaitAsync().ConfigureAwait(false);
        try
        {
            Volatile.Write(ref _connected, 0);
            await _transport.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            _connectionLock.Release();
            _connectionLock.Dispose();
        }
    }

    private void EnsureConnected()
    {
        ThrowIfDisposed();
        if (!IsConnected)
            throw new InvalidOperationException("The MT5 market-data adapter is not connected.");
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) == 1, this);
    }
}
