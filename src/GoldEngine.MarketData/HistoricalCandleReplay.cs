// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;

namespace GoldEngine.MarketData;

/// <summary>
/// Replays historical candles in source order without sorting, repairing, or
/// synthesizing market data. Invalid or non-monotonic input fails closed.
/// </summary>
public sealed class HistoricalCandleReplay
{
    /// <summary>
    /// Delivers each valid candle exactly once, sequentially, to the consumer.
    /// The source must already be strictly chronological. Consumer failures and
    /// cancellation propagate to the caller; no partial replay is reported as
    /// successful.
    /// </summary>
    /// <returns>The number of candles successfully delivered to the consumer.</returns>
    public async Task<int> ReplayAsync(
        IAsyncEnumerable<Candle> candles,
        Func<Candle, CancellationToken, ValueTask> onCandle,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candles);
        ArgumentNullException.ThrowIfNull(onCandle);
        cancellationToken.ThrowIfCancellationRequested();

        DateTimeOffset? previousTime = null;
        var delivered = 0;

        await foreach (var candle in candles
            .WithCancellation(cancellationToken)
            .ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!CandleValidation.IsUsable(candle))
                throw new InvalidDataException("Historical replay encountered an invalid candle.");

            if (previousTime is { } previous && candle.Time <= previous)
                throw new InvalidDataException(
                    "Historical replay requires strictly increasing candle timestamps.");

            await onCandle(candle, cancellationToken).ConfigureAwait(false);
            previousTime = candle.Time;
            delivered++;
        }

        return delivered;
    }
}
