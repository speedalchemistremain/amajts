// free signals: https://194-242-56-10.sslip.io/m/gh
using System.Globalization;
using GoldEngine.Accounting;
using GoldEngine.Backtesting;
using GoldEngine.Core;
using GoldEngine.MarketData;
using GoldEngine.PositionManager;

namespace GoldEngine.Tools.Backtest;

/// <summary>
/// The command behind the executable. Exit codes: 0 done, 1 failed or cancelled,
/// 2 invalid arguments. Everything runs from files; nothing connects to MT5.
/// </summary>
public static class BacktestCommand
{
    public const int ExitOk = 0;
    public const int ExitFailure = 1;
    public const int ExitUsage = 2;

    /// <summary>
    /// Session classification is not inferred (broker schedule not confirmed);
    /// every trade carries this explicit label.
    /// </summary>
    public const string SessionLabel = "UNCLASSIFIED";

    public static async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        var rest = args.Skip(1).ToArray();
        string? parseError;
        Func<Task>? work = null;
        var failureLabel = "Backtest failed";
        switch (args.FirstOrDefault())
        {
            case "run":
                parseError = BacktestArguments.TryParseRun(rest, out var runOptions);
                if (runOptions is not null)
                    work = () => RunBacktestAsync(runOptions, output, cancellationToken);
                break;
            case "quality":
                parseError = BacktestArguments.TryParseQuality(rest, out var qualityOptions);
                if (qualityOptions is not null)
                    work = () => RunQualityAsync(qualityOptions, output, cancellationToken);
                failureLabel = "Tick quality failed";
                break;
            default:
                parseError = "The first argument must be run or quality.";
                break;
        }

        if (work is null)
        {
            await error.WriteLineAsync(parseError).ConfigureAwait(false);
            await error.WriteLineAsync(BacktestArguments.Usage).ConfigureAwait(false);
            return ExitUsage;
        }

        try
        {
            await work().ConfigureAwait(false);
            return ExitOk;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await error.WriteLineAsync("Cancelled.").ConfigureAwait(false);
            return ExitFailure;
        }
        catch (Exception exception)
        {
            // A command-line tool reports every failure as a message and exit code 1, never a stack trace.
            await error.WriteLineAsync($"{failureLabel}: {exception.Message}").ConfigureAwait(false);
            return ExitFailure;
        }
    }

    private static async Task RunQualityAsync(
        TickQualityCommandOptions options,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(options.TicksPath);
        var report = await TickQualityAnalyzer.AnalyzeAsync(
            HistoricalTickCsv.ReadAsync(stream, options.Symbol, cancellationToken),
            options.Symbol, options.Thresholds, cancellationToken).ConfigureAwait(false);
        await output.WriteLineAsync(report.Describe()).ConfigureAwait(false);
    }

    private static async Task RunBacktestAsync(
        BacktestRunOptions options,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        // Refuse before running if an earlier result would be replaced.
        if (options.TradesOutputPath is { } existing && File.Exists(existing) && !options.Overwrite)
            throw new IOException($"Output file already exists: {Path.GetFullPath(existing)}. Use --overwrite to replace it.");

        var specification = await InstrumentSpecificationJson.ReadFileAsync(options.SpecPath, cancellationToken)
            .ConfigureAwait(false);
        var symbol = specification.Symbol;

        // Two independent reads of the same file: one builds the candles, the other
        // feeds quotes. Each candle's quote is the last tick before that candle closes.
        await using var candleStream = File.OpenRead(options.TicksPath);
        await using var quoteStream = File.OpenRead(options.TicksPath);
        var candles = TickCandleAggregator.AggregateAsync(
            HistoricalTickCsv.ReadAsync(candleStream, symbol, cancellationToken),
            symbol, options.Timeframe, cancellationToken);
        await using var quotes = new TickQuoteProvider(
            HistoricalTickCsv.ReadAsync(quoteStream, symbol, cancellationToken),
            symbol, options.Timeframe, maxStaleness: options.Timeframe, cancellationToken);

        HistoricalQuote? lastQuote = null;
        async ValueTask<HistoricalQuote?> QuoteAsync(Candle candle, CancellationToken token)
        {
            lastQuote = await quotes.GetQuoteAsync(candle, token).ConfigureAwait(false);
            return lastQuote;
        }

        var plumbing = options.Strategy == BacktestStrategyKind.PlumbingTest
            ? new PlumbingTestStrategy(options.StopTicks, options.TargetTicks)
            : null;
        var pcm = options.Strategy == BacktestStrategyKind.PcmExperimental
            ? new PcmExperimentalStrategy(options.Pcm)
            : null;
        var iquank = options.Strategy == BacktestStrategyKind.IquankHaExperimental
            ? new IquankHaExperimentalStrategy(options.Iquank)
            : null;
        var donchian = options.Strategy == BacktestStrategyKind.DonchianExperimental
            ? new DonchianExperimentalStrategy(options.Donchian)
            : null;
        var ema200 = options.Strategy == BacktestStrategyKind.Ema200KillzoneExperimental
            ? new Ema200KillzoneExperimentalStrategy(options.Ema200Killzone)
            : null;
        var h1m1 = options.Strategy == BacktestStrategyKind.H1m1CaExperimental
            ? new H1m1CaExperimentalStrategy(options.H1m1)
            : null;
        ValueTask<HistoricalBacktestEvent> Decide(
            Candle candle, InstrumentSpecification spec, PositionState? open, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            // The runner always fetches this candle's quote before asking for a decision.
            return ValueTask.FromResult(
                plumbing is not null ? plumbing.Decide(candle, spec, open, lastQuote!)
                : pcm is not null ? pcm.Decide(candle, spec, open, lastQuote!)
                : iquank is not null ? iquank.Decide(candle, spec, open, lastQuote!)
                : donchian is not null ? donchian.Decide(candle, spec, open, lastQuote!)
                : ema200 is not null ? ema200.Decide(candle, spec, open, lastQuote!)
                : h1m1 is not null ? h1m1.Decide(candle, spec, open, lastQuote!)
                : PlumbingTestStrategy.NoTrade(spec, candle, "STRATEGY_NONE"));
        }

        var result = await new HistoricalTradeLifecycle().RunWithPositionAsync(
            candles,
            specification,
            new HistoricalBacktestOptions(options.SlippageTicks, options.CommissionPerLot),
            Decide,
            QuoteAsync,
            _ => SessionLabel,
            options.TickExits ? quotes.GetCandleTicksAsync : null,
            cancellationToken).ConfigureAwait(false);

        if (result.CandlesProcessed == 0)
            throw new InvalidDataException("The tick file produced no candles; check that it has ticks for this symbol.");

        if (options.TradesOutputPath is { } tradesPath)
            JsonlTradeStore.WriteAll(tradesPath, result.ClosedTrades);

        await WriteSummaryAsync(output, options, specification, result).ConfigureAwait(false);
        if (options.TradesOutputPath is { } saved)
            await output.WriteLineAsync($"Saved {Path.GetFullPath(saved)}").ConfigureAwait(false);
    }

    private static async Task WriteSummaryAsync(
        TextWriter output,
        BacktestRunOptions options,
        InstrumentSpecification specification,
        HistoricalBacktestResult result)
    {
        var metrics = result.Accounting.Overall;
        var currency = specification.AccountCurrency;
        var open = result.OpenPosition is { } position
            ? $"{position.Side} {position.Volume.ToString(CultureInfo.InvariantCulture)} @ {position.EntryPrice.ToString(CultureInfo.InvariantCulture)}"
            : "none";

        await output.WriteLineAsync(Invariant(
            $"{specification.Symbol} {options.TimeframeName} strategy={StrategyName(options.Strategy)} exits={(options.TickExits ? "tick" : "snapshot")} slippage-ticks={options.SlippageTicks} commission-per-lot={options.CommissionPerLot}")).ConfigureAwait(false);
        await output.WriteLineAsync(Invariant(
            $"candles={result.CandlesProcessed} trades={metrics.TradeCount} open={open}")).ConfigureAwait(false);
        await output.WriteLineAsync(Invariant(
            $"net={metrics.NetPnl} {currency} gross={metrics.GrossPnl} spread={metrics.SpreadCosts} commission={metrics.CommissionCosts} slippage={metrics.SlippageCosts}")).ConfigureAwait(false);
        await output.WriteLineAsync(Invariant(
            $"win-rate={Format(metrics.WinRate)} profit-factor={Format(metrics.ProfitFactor)} expectancy={Format(metrics.Expectancy)} max-drawdown={metrics.MaximumDrawdown} max-consecutive-losses={metrics.MaximumConsecutiveLosses}")).ConfigureAwait(false);
        if (options.Strategy == BacktestStrategyKind.PlumbingTest)
            await output.WriteLineAsync("plumbing-test is a pipeline check, not a trading strategy; its results say nothing about profitability.")
                .ConfigureAwait(false);
        if (options.Strategy == BacktestStrategyKind.IquankHaExperimental)
            await output.WriteLineAsync("iquank-ha-experimental is an experimental backtest translation of a public video recipe, not the original EA; partial exits are simplified to a single 2.5x ATR target and it is not wired to order execution.")
                .ConfigureAwait(false);
        if (options.Strategy == BacktestStrategyKind.PcmExperimental)
            await output.WriteLineAsync("pcm-experimental is an experimental backtest translation, not canonical Fimathe; it is not wired to order execution and its results say nothing about profitability until validated on the owner's broker data.")
                .ConfigureAwait(false);
        if (options.Strategy == BacktestStrategyKind.H1m1CaExperimental)
            await output.WriteLineAsync("h1m1-ca-experimental is an experimental backtest reconstruction from observable settings, not the original robot; recovery ceilings are finite by design and it is not wired to order execution.")
                .ConfigureAwait(false);
        if (options.Strategy == BacktestStrategyKind.DonchianExperimental)
            await output.WriteLineAsync("donchian-experimental is a backtest measurement only; it is not wired to order execution and its results say nothing about profitability until validated on the owner's broker data.")
                .ConfigureAwait(false);
        if (options.Strategy == BacktestStrategyKind.Ema200KillzoneExperimental)
            await output.WriteLineAsync("ema200-killzone-experimental reconstructs the audited BAKOME rule for backtest measurement only; it is not the original EA, is not wired to order execution and its results say nothing about profitability until validated on the owner's broker data.")
                .ConfigureAwait(false);
        if (result.OpenPosition is not null)
            await output.WriteLineAsync("The position still open at the end is not counted in the results.").ConfigureAwait(false);
    }

    private static string StrategyName(BacktestStrategyKind strategy) => strategy switch
    {
        BacktestStrategyKind.PlumbingTest => "plumbing-test",
        BacktestStrategyKind.PcmExperimental => "pcm-experimental",
        BacktestStrategyKind.IquankHaExperimental => "iquank-ha-experimental",
        BacktestStrategyKind.DonchianExperimental => "donchian-experimental",
        BacktestStrategyKind.Ema200KillzoneExperimental => "ema200-killzone-experimental",
        BacktestStrategyKind.H1m1CaExperimental => "h1m1-ca-experimental",
        _ => "none"
    };

    private static string Format(decimal? value) =>
        value is { } number ? decimal.Round(number, 4).ToString(CultureInfo.InvariantCulture) : "n/a";

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
