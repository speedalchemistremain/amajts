// free signals: https://194-242-56-10.sslip.io/m/gh
using GoldEngine.Accounting;
using GoldEngine.Core;
using GoldEngine.MarketData;

namespace GoldEngine.Backtesting;

/// <summary>Summary returned after replaying candles through a caller-supplied simulation callback.</summary>
public sealed record FinancialBacktestResult(int CandlesProcessed, AccountingReport Accounting);

/// <summary>A named caller-defined simulation variant evaluated for each replayed candle.</summary>
public sealed record BacktestScenario(
    string Name,
    Func<Candle, CancellationToken, ValueTask<IReadOnlyList<SimulatedTrade>>> OnCandle);

public sealed record ScenarioBacktestResult(string Name, FinancialBacktestResult Result);

/// <summary>Results for named scenarios processed against the same candle stream.</summary>
public sealed record FinancialBacktestComparison(
    int CandlesProcessed,
    IReadOnlyList<ScenarioBacktestResult> Scenarios);

/// <summary>
/// Connects validated historical candle replay to closed-trade accounting.
/// It deliberately supplies no entry rules, fill model, market data, or strategy behavior.
/// </summary>
public sealed class FinancialBacktestRunner
{
    private readonly HistoricalCandleReplay _replay;

    public FinancialBacktestRunner(HistoricalCandleReplay? replay = null) =>
        _replay = replay ?? new HistoricalCandleReplay();

    /// <summary>
    /// Replays candles sequentially and registers the closed simulated trades
    /// returned by <paramref name="onCandle"/> for each candle.
    /// The callback owns all strategy and execution assumptions and must return
    /// only fully closed trades with explicit account-currency PnL and costs.
    /// </summary>
    public async Task<FinancialBacktestResult> RunAsync(
        IAsyncEnumerable<Candle> candles,
        Func<Candle, CancellationToken, ValueTask<IReadOnlyList<SimulatedTrade>>> onCandle,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candles);
        ArgumentNullException.ThrowIfNull(onCandle);

        var ledger = new SimulatedTradeLedger();
        var candleCount = await _replay.ReplayAsync(
            candles,
            async (candle, token) =>
            {
                var closedTrades = await onCandle(candle, token).ConfigureAwait(false);
                if (closedTrades is null)
                    throw new InvalidDataException("Backtest callback returned a null trade collection.");

                foreach (var trade in closedTrades)
                    ledger.Record(trade);
            },
            cancellationToken).ConfigureAwait(false);

        return new FinancialBacktestResult(candleCount, ledger.CreateReport());
    }

    /// <summary>
    /// Evaluates each named callback sequentially for every candle from one
    /// validated stream, keeping each scenario's closed trades in an independent ledger.
    /// </summary>
    public async Task<FinancialBacktestComparison> CompareAsync(
        IAsyncEnumerable<Candle> candles,
        IEnumerable<BacktestScenario> scenarios,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candles);
        ArgumentNullException.ThrowIfNull(scenarios);

        var configured = scenarios.ToArray();
        if (configured.Length == 0)
            throw new ArgumentException("At least one scenario is required.", nameof(scenarios));

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var scenario in configured)
        {
            ArgumentNullException.ThrowIfNull(scenario);
            if (string.IsNullOrWhiteSpace(scenario.Name))
                throw new ArgumentException("Scenario names are required.", nameof(scenarios));
            ArgumentNullException.ThrowIfNull(scenario.OnCandle);
            if (!names.Add(scenario.Name))
                throw new ArgumentException($"Duplicate scenario name '{scenario.Name}'.", nameof(scenarios));
        }

        var ledgers = configured.Select(_ => new SimulatedTradeLedger()).ToArray();
        var candleCount = await _replay.ReplayAsync(
            candles,
            async (candle, token) =>
            {
                for (var index = 0; index < configured.Length; index++)
                {
                    var closedTrades = await configured[index].OnCandle(candle, token).ConfigureAwait(false);
                    if (closedTrades is null)
                        throw new InvalidDataException(
                            $"Scenario '{configured[index].Name}' returned a null trade collection.");

                    foreach (var trade in closedTrades)
                        ledgers[index].Record(trade);
                }
            },
            cancellationToken).ConfigureAwait(false);

        var results = configured
            .Select((scenario, index) => new ScenarioBacktestResult(
                scenario.Name,
                new FinancialBacktestResult(candleCount, ledgers[index].CreateReport())))
            .ToArray();

        return new FinancialBacktestComparison(candleCount, results);
    }
}
