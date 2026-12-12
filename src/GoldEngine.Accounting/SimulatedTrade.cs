// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using System.Text.Json.Serialization;

namespace GoldEngine.Accounting;

/// <summary>A completed simulated trade with caller-supplied monetary results and costs.</summary>
public sealed record SimulatedTrade(
    string TradeId,
    string Symbol,
    string AccountCurrency,
    TradeSide Side,
    decimal Volume,
    DateTimeOffset EntryTime,
    DateTimeOffset ExitTime,
    decimal EntryPrice,
    decimal ExitPrice,
    decimal GrossPnl,
    decimal SpreadCost,
    decimal CommissionCost,
    decimal SlippageCost,
    string Session,
    string ExitReason,
    decimal SwapCost = 0m,
    decimal OtherFees = 0m)
{
    /// <summary>Net result after all recorded costs, in the caller's account currency.</summary>
    [JsonIgnore]
    public decimal NetPnl => GrossPnl - SpreadCost - CommissionCost - SlippageCost - SwapCost - OtherFees;

    [JsonIgnore]
    public TimeSpan Duration => ExitTime - EntryTime;

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(TradeId))
            throw new ArgumentException("Trade ID is required.", nameof(TradeId));
        if (string.IsNullOrWhiteSpace(Symbol))
            throw new ArgumentException("Symbol is required.", nameof(Symbol));
        if (string.IsNullOrWhiteSpace(AccountCurrency))
            throw new ArgumentException("Account currency is required.", nameof(AccountCurrency));
        if (!Enum.IsDefined(Side))
            throw new ArgumentOutOfRangeException(nameof(Side));
        if (Volume <= 0m)
            throw new ArgumentOutOfRangeException(nameof(Volume), "Trade volume must be positive.");
        if (EntryTime == default || ExitTime == default)
            throw new ArgumentException("Entry and exit times are required.");
        if (ExitTime < EntryTime)
            throw new ArgumentException("Exit time must not precede entry time.");
        if (EntryPrice <= 0m || ExitPrice <= 0m)
            throw new ArgumentOutOfRangeException(nameof(EntryPrice), "Prices must be positive.");
        if (SpreadCost < 0m || CommissionCost < 0m || SlippageCost < 0m || SwapCost < 0m || OtherFees < 0m)
            throw new ArgumentOutOfRangeException(nameof(SpreadCost), "Costs must be non-negative.");
        if (string.IsNullOrWhiteSpace(Session))
            throw new ArgumentException("Session label must be supplied explicitly.", nameof(Session));
        if (string.IsNullOrWhiteSpace(ExitReason))
            throw new ArgumentException("Exit reason is required.", nameof(ExitReason));
    }
}
