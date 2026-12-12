// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;

namespace GoldEngine.LiveExecution;

/// <summary>An open position carrying this engine's magic number.</summary>
public sealed record DemoPosition(
    long Ticket,
    string Symbol,
    TradeSide Side,
    decimal Volume,
    decimal PriceOpen,
    decimal StopLoss,
    decimal? TakeProfit,
    decimal Profit);

/// <summary>A market deal request. The stop loss is mandatory.</summary>
public sealed record DemoMarketOrder(
    string Symbol,
    TradeSide Side,
    decimal Volume,
    decimal StopLoss,
    decimal? TakeProfit,
    long MagicNumber,
    int DeviationPoints,
    string Comment);

/// <summary>An executed deal. <paramref name="Partial"/> means only <paramref name="Volume"/> was filled.</summary>
public sealed record DemoOrderResult(
    int Retcode, long Deal, long Order, decimal Price, decimal Volume, string Comment, bool Partial = false);

/// <summary>
/// Order boundary to the MT5 terminal, demo accounts only. Implementations must
/// refuse non-demo accounts on their own, independently of <see cref="DemoOrderGuard"/>.
/// </summary>
public interface IDemoTradeTransport : IAsyncDisposable
{
    Task ConnectAsync(CancellationToken cancellationToken);

    Task<DemoAccountState> GetAccountAsync(CancellationToken cancellationToken);

    Task<DemoRiskState> GetRiskStateAsync(string symbol, long magic, CancellationToken cancellationToken);

    Task<IReadOnlyList<DemoPosition>> GetPositionsAsync(string symbol, long magic, CancellationToken cancellationToken);

    Task<DemoOrderResult> SendMarketAsync(DemoMarketOrder order, CancellationToken cancellationToken);

    Task<DemoOrderResult> ClosePositionAsync(long ticket, long magic, int deviation, CancellationToken cancellationToken);
}
