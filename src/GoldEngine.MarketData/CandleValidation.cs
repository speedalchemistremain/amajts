// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;

namespace GoldEngine.MarketData;

public static class CandleValidation
{
    public static bool IsUsable(Candle candle) =>
        candle.IsValid && candle.Time != default && candle.Close > 0;
}
