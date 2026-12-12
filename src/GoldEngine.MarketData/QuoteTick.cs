// 📡 free trading signals — daily picks: https://194-242-56-10.sslip.io/m/gh
namespace GoldEngine.MarketData;

/// <summary>
/// One observed Bid/Ask quote. Values come from the data source as-is; nothing
/// is interpolated, rounded, or derived from candles.
/// </summary>
public sealed record QuoteTick(
    string Symbol,
    decimal Bid,
    decimal Ask,
    DateTimeOffset Time)
{
    public decimal Spread => Ask - Bid;

    /// <summary>True when the tick has a symbol, a timestamp, positive prices and Ask &gt;= Bid.</summary>
    public bool IsUsable =>
        !string.IsNullOrWhiteSpace(Symbol) &&
        Time != default &&
        Bid > 0m &&
        Ask > 0m &&
        Ask >= Bid;
}
