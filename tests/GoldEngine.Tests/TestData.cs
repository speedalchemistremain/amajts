// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Core;
using GoldEngine.Fimathe;
using GoldEngine.Strategy;

namespace GoldEngine.Tests;

/// <summary>
/// Shared fixtures. Values are synthetic test data, not broker specifications.
/// </summary>
internal static class TestData
{
    public static readonly DateTimeOffset T0 = new(2026, 1, 5, 10, 0, 0, TimeSpan.Zero);

    // Synthetic instrument: tick 0.01, tick value 1 per lot, min/step 0.01.
    public static InstrumentSpecification Spec(
        decimal contractSize = 100m,
        decimal tickSize = 0.01m,
        decimal tickValue = 1m,
        decimal minimumVolume = 0.01m,
        decimal volumeStep = 0.01m) =>
        new("TEST.SYM", contractSize, tickSize, tickValue, minimumVolume, volumeStep,
            AccountCurrency: "ACC");

    public static TradeIntent Intent(
        TradeSide side = TradeSide.Buy,
        decimal entry = 100m,
        decimal stop = 99m,
        decimal volume = 0.10m) =>
        new("TEST.SYM", side, entry, stop, null, volume, T0, "TEST", "Test intent.");

    public static Candle Candle(
        decimal open = 100m, decimal high = 101m, decimal low = 99m, decimal close = 100.5m,
        decimal volume = 1m, DateTimeOffset? time = null) =>
        new(time ?? T0, open, high, low, close, volume);

    public static StrategyDecisionService CreateStrategyService(
        IDecisionAuditLog? auditLog = null,
        string configurationVersion = "TEST-CONFIG",
        DateTimeOffset? utcNow = null) =>
        new(
            new FimatheAnalyzer(),
            auditLog ?? new InMemoryDecisionAuditLog(),
            new FixedTimeProvider(utcNow ?? T0),
            configurationVersion);
}

internal sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;
}
