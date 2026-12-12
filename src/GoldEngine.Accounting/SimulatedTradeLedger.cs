namespace GoldEngine.Accounting;

/// <summary>In-memory registry of closed simulated trades.</summary>
public sealed class SimulatedTradeLedger
{
    private readonly Dictionary<string, SimulatedTrade> _trades = new(StringComparer.Ordinal);

    public int Count => _trades.Count;

    public void Record(SimulatedTrade trade)
    {
        ArgumentNullException.ThrowIfNull(trade);
        trade.Validate();
        if (!_trades.TryAdd(trade.TradeId, trade))
            throw new ArgumentException($"Trade ID '{trade.TradeId}' is already registered.", nameof(trade));
    }

    public AccountingReport CreateReport() => AccountingReportBuilder.Build(_trades.Values);
}
