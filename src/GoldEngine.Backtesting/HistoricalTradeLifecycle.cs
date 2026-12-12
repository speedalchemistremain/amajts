using GoldEngine.Accounting;
using GoldEngine.Core;
using GoldEngine.Execution;
using GoldEngine.MarketData;
using GoldEngine.PositionManager;

namespace GoldEngine.Backtesting;

public sealed record HistoricalBacktestOptions(
    decimal SlippageTicks,
    decimal CommissionPerLot)
{
    public bool IsValid => SlippageTicks >= 0m && CommissionPerLot >= 0m;
}

public sealed record HistoricalBacktestResult(
    int CandlesProcessed,
    PositionState? OpenPosition,
    IReadOnlyList<SimulatedTrade> ClosedTrades,
    AccountingReport Accounting);

/// <summary>
/// Single-position historical simulation lifecycle. Entry/exit fills use explicit
/// Bid/Ask snapshots through SimulationExecutor. It never submits broker orders.
/// </summary>
public sealed class HistoricalTradeLifecycle
{
    private readonly HistoricalBacktestRunner _runner;
    private readonly SimulationExecutor _executor;

    public HistoricalTradeLifecycle(
        HistoricalBacktestRunner? runner = null,
        SimulationExecutor? executor = null)
    {
        _runner = runner ?? new HistoricalBacktestRunner();
        _executor = executor ?? new SimulationExecutor();
    }

    /// <summary>
    /// Snapshot mode (default): stop and target are checked only at the one quote
    /// supplied per candle.
    /// </summary>
    public Task<HistoricalBacktestResult> RunAsync(
        IAsyncEnumerable<Candle> candles,
        InstrumentSpecification specification,
        HistoricalBacktestOptions options,
        Func<Candle, InstrumentSpecification, CancellationToken, ValueTask<HistoricalBacktestEvent>> strategy,
        Func<Candle, CancellationToken, ValueTask<HistoricalQuote?>> quoteProvider,
        Func<DateTimeOffset, string> sessionResolver,
        CancellationToken cancellationToken = default) =>
        RunCoreAsync(candles, specification, options, IgnorePosition(strategy), quoteProvider, sessionResolver,
            exitTicksProvider: null, cancellationToken);

    /// <summary>
    /// Tick-exit mode: before each candle's decision, stop and target of the open
    /// position are checked on every tick returned by <paramref name="exitTicksProvider"/>
    /// for that candle (keyed by candle time), in order; the first tick that reaches
    /// a level closes the position at that tick (long at Bid, short at Ask) and at
    /// that tick's time. The candle snapshot is still checked afterwards, so this mode
    /// never misses an exit the default mode would take. The provider must return only
    /// ticks observed up to the candle's snapshot (for example
    /// <c>TickQuoteProvider.GetCandleTicksAsync</c>); ticks must match the symbol, be
    /// usable and never go back in time across the whole run, or the run fails closed.
    /// </summary>
    public Task<HistoricalBacktestResult> RunAsync(
        IAsyncEnumerable<Candle> candles,
        InstrumentSpecification specification,
        HistoricalBacktestOptions options,
        Func<Candle, InstrumentSpecification, CancellationToken, ValueTask<HistoricalBacktestEvent>> strategy,
        Func<Candle, CancellationToken, ValueTask<HistoricalQuote?>> quoteProvider,
        Func<DateTimeOffset, string> sessionResolver,
        Func<DateTimeOffset, CancellationToken, ValueTask<IReadOnlyList<QuoteTick>>> exitTicksProvider,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(exitTicksProvider);
        return RunCoreAsync(candles, specification, options, IgnorePosition(strategy), quoteProvider, sessionResolver,
            exitTicksProvider, cancellationToken);
    }

    /// <summary>
    /// Same lifecycle, but the strategy also receives the simulated position that is
    /// open when it is asked for a decision (null when flat), so it can stay flat
    /// instead of requesting a second position. The position is the one known before
    /// this candle's exit checks: a position that closes at this candle is still
    /// passed as open, so a strategy that only enters when flat never pyramids.
    /// Pass <paramref name="exitTicksProvider"/> for tick-exit mode, or null for
    /// snapshot mode.
    /// </summary>
    public Task<HistoricalBacktestResult> RunWithPositionAsync(
        IAsyncEnumerable<Candle> candles,
        InstrumentSpecification specification,
        HistoricalBacktestOptions options,
        Func<Candle, InstrumentSpecification, PositionState?, CancellationToken, ValueTask<HistoricalBacktestEvent>> strategy,
        Func<Candle, CancellationToken, ValueTask<HistoricalQuote?>> quoteProvider,
        Func<DateTimeOffset, string> sessionResolver,
        Func<DateTimeOffset, CancellationToken, ValueTask<IReadOnlyList<QuoteTick>>>? exitTicksProvider,
        CancellationToken cancellationToken = default) =>
        RunCoreAsync(candles, specification, options, strategy, quoteProvider, sessionResolver,
            exitTicksProvider, cancellationToken);

    private static Func<Candle, InstrumentSpecification, PositionState?, CancellationToken, ValueTask<HistoricalBacktestEvent>> IgnorePosition(
        Func<Candle, InstrumentSpecification, CancellationToken, ValueTask<HistoricalBacktestEvent>> strategy)
    {
        ArgumentNullException.ThrowIfNull(strategy);
        return (candle, specification, _, token) => strategy(candle, specification, token);
    }

    private async Task<HistoricalBacktestResult> RunCoreAsync(
        IAsyncEnumerable<Candle> candles,
        InstrumentSpecification specification,
        HistoricalBacktestOptions options,
        Func<Candle, InstrumentSpecification, PositionState?, CancellationToken, ValueTask<HistoricalBacktestEvent>> strategy,
        Func<Candle, CancellationToken, ValueTask<HistoricalQuote?>> quoteProvider,
        Func<DateTimeOffset, string> sessionResolver,
        Func<DateTimeOffset, CancellationToken, ValueTask<IReadOnlyList<QuoteTick>>>? exitTicksProvider,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(specification);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(strategy);
        ArgumentNullException.ThrowIfNull(quoteProvider);
        ArgumentNullException.ThrowIfNull(sessionResolver);

        if (!specification.IsValid)
            throw new ArgumentException("A valid broker instrument specification is required.", nameof(specification));
        if (!options.IsValid)
            throw new ArgumentException("Backtest execution options are invalid.", nameof(options));

        var ledger = new SimulatedTradeLedger();
        var closedTrades = new List<SimulatedTrade>();
        OpenSimulatedPosition? open = null;
        var nextTradeNumber = 0;
        DateTimeOffset? lastExitTickTime = null;
        DateTimeOffset? lastExitFillTime = null;

        // Closes the open position at an explicit Bid/Ask observed at exitTime.
        void TryClose(InstrumentSpecification spec, decimal bid, decimal ask, DateTimeOffset exitTime)
        {
            if (open is null)
                return;

            var exit = PositionRules.EvaluateQuoteExit(open.Position, bid, ask, exitTime);
            if (exit is null)
                return;

            var closingSide = open.Position.Side == TradeSide.Buy
                ? TradeSide.Sell
                : TradeSide.Buy;
            var closeIntent = new TradeIntent(
                spec.Symbol,
                closingSide,
                exit.FillPrice,
                open.Position.StopPrice,
                null,
                open.Position.Volume,
                exitTime,
                "HISTORICAL_POSITION_EXIT",
                exit.Reason.ToString());

            var exitFill = _executor.Fill(
                closeIntent, spec, bid, ask,
                options.SlippageTicks, options.CommissionPerLot,
                exitTime, ExecutionMode.Backtest);

            // Canonical fill accounting: gross PnL on quote midpoints, with
            // spread, realized (tick-rounded) slippage and commissions recorded
            // as explicit costs. NetPnl equals the fill-price result exactly.
            var trade = SimulatedTradeCalculator.CreateClosedTrade(
                $"historical-{++nextTradeNumber:D6}",
                open.EntryFill,
                exitFill,
                spec,
                open.Session,
                exit.Reason.ToString());

            ledger.Record(trade);
            closedTrades.Add(trade);
            lastExitFillTime = exitTime;
            open = null;
        }

        var processed = await _runner.RunAsync(
            candles,
            specification,
            (candle, spec, token) => strategy(candle, spec, open?.Position, token),
            quoteProvider,
            async (backtestEvent, quote, spec, token) =>
            {
                token.ThrowIfCancellationRequested();

                if (exitTicksProvider is not null)
                {
                    var ticks = await exitTicksProvider(backtestEvent.Time, token).ConfigureAwait(false)
                        ?? throw new InvalidDataException("Exit tick provider returned null.");

                    foreach (var tick in ticks)
                    {
                        lastExitTickTime = ValidateExitTick(tick, spec, lastExitTickTime);
                        TryClose(spec, tick.Bid, tick.Ask, tick.Time);
                    }
                }

                TryClose(spec, quote.Bid, quote.Ask, quote.Time);

                if (backtestEvent.Intent is not null)
                {
                    if (backtestEvent.Status != DecisionStatus.Approved)
                        throw new InvalidDataException("A trade intent requires an Approved event.");
                    if (open is not null)
                        throw new InvalidOperationException("Pyramiding and multiple simultaneous positions are not supported.");

                    ValidateIntent(backtestEvent.Intent, spec, quote);

                    // Entries are labelled with the candle time. After a tick-level exit
                    // inside this candle, the entry is never labelled before that exit:
                    // the snapshot it fills at is observed after every tick of the candle.
                    var entryTime = lastExitFillTime is { } lastExit && lastExit > quote.Time
                        ? lastExit
                        : quote.Time;

                    var entryFill = _executor.Fill(
                        backtestEvent.Intent, spec, quote.Bid, quote.Ask,
                        options.SlippageTicks, options.CommissionPerLot,
                        entryTime, ExecutionMode.Backtest);

                    var session = sessionResolver(entryTime);
                    if (string.IsNullOrWhiteSpace(session))
                        throw new InvalidDataException("Session resolver must return an explicit session label.");

                    open = new OpenSimulatedPosition(
                        new PositionState(
                            spec.Symbol,
                            backtestEvent.Intent.Side,
                            entryFill.FillPrice,
                            backtestEvent.Intent.StopPrice,
                            backtestEvent.Intent.Volume,
                            entryTime,
                            IsOpen: true,
                            backtestEvent.Intent.TargetPrice),
                        entryFill,
                        session);
                }
            },
            cancellationToken).ConfigureAwait(false);

        return new HistoricalBacktestResult(
            processed,
            open?.Position,
            closedTrades.AsReadOnly(),
            ledger.CreateReport());
    }

    private static DateTimeOffset ValidateExitTick(
        QuoteTick? tick,
        InstrumentSpecification specification,
        DateTimeOffset? previousTickTime)
    {
        if (tick is null)
            throw new InvalidDataException("Exit tick provider returned a null tick.");
        if (!tick.IsUsable)
            throw new InvalidDataException("Exit tick requires positive Bid and Ask with Ask >= Bid.");
        if (!string.Equals(tick.Symbol, specification.Symbol, StringComparison.Ordinal))
            throw new InvalidDataException("Exit tick symbol does not match the instrument specification.");
        if (previousTickTime is { } previous && tick.Time < previous)
            throw new InvalidDataException("Exit ticks must be in non-decreasing time order across the run.");
        return tick.Time;
    }

    private static void ValidateIntent(TradeIntent intent, InstrumentSpecification specification, HistoricalQuote quote)
    {
        if (!string.Equals(intent.Symbol, specification.Symbol, StringComparison.Ordinal))
            throw new InvalidDataException("Intent symbol does not match the instrument specification.");
        if (!Enum.IsDefined(intent.Side))
            throw new InvalidDataException("Intent side is invalid.");
        if (!specification.IsTradableVolume(intent.Volume))
            throw new InvalidDataException("Intent volume violates broker minimum, step, or maximum.");
        if (intent.EntryPrice % specification.TickSize != 0m ||
            intent.StopPrice % specification.TickSize != 0m ||
            (intent.TargetPrice is { } target && target % specification.TickSize != 0m))
            throw new InvalidDataException("Intent prices must align to the broker tick size.");

        var validStop = intent.Side == TradeSide.Buy
            ? intent.StopPrice < intent.EntryPrice
            : intent.StopPrice > intent.EntryPrice;
        if (!validStop)
            throw new InvalidDataException("Intent stop must be on the losing side of the requested entry.");
        if (specification.StopsLevelDistance is { } minimumDistance &&
            Math.Abs(intent.EntryPrice - intent.StopPrice) < minimumDistance)
            throw new InvalidDataException("Intent stop is inside the broker stops level.");

        var executableExitQuote = intent.Side == TradeSide.Buy ? quote.Bid : quote.Ask;
        var stopAlreadyTouched = intent.Side == TradeSide.Buy
            ? executableExitQuote <= intent.StopPrice
            : executableExitQuote >= intent.StopPrice;
        if (stopAlreadyTouched)
            throw new InvalidDataException("The executable quote has already reached the proposed stop.");

        if (intent.TargetPrice is { } targetPrice)
        {
            var validTarget = intent.Side == TradeSide.Buy
                ? targetPrice > intent.EntryPrice
                : targetPrice < intent.EntryPrice;
            if (!validTarget)
                throw new InvalidDataException("Intent target must be on the profitable side of the requested entry.");

            var targetAlreadyTouched = intent.Side == TradeSide.Buy
                ? executableExitQuote >= targetPrice
                : executableExitQuote <= targetPrice;
            if (targetAlreadyTouched)
                throw new InvalidDataException("The executable quote has already reached the proposed target.");
        }
    }

    private sealed record OpenSimulatedPosition(
        PositionState Position,
        SimulatedFill EntryFill,
        string Session);
}
