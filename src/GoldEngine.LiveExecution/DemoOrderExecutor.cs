using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GoldEngine.Core;

namespace GoldEngine.LiveExecution;

/// <summary>
/// The decision for one intent. <paramref name="JournalWarning"/> is set when the order was
/// sent but could not be written to the journal.
/// </summary>
public sealed record DemoExecutionOutcome(
    bool Sent, string? RejectionReason, DemoOrderResult? Result, string? JournalWarning = null);

/// <summary>Append-only JSON Lines record of every order decision, sent or not.</summary>
public sealed class DemoOrderJournal(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly string _path = string.IsNullOrWhiteSpace(path)
        ? throw new ArgumentException("A journal path is required.", nameof(path))
        : path;

    public async Task AppendAsync(DemoJournalEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var line = JsonSerializer.Serialize(entry, Options) + "\n";
        await File.AppendAllTextAsync(_path, line, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
    }
}

public sealed record DemoJournalEntry(
    DateTimeOffset Time,
    string Action,
    string Outcome,
    string Symbol,
    TradeSide? Side = null,
    decimal? Volume = null,
    decimal? StopLoss = null,
    decimal? TakeProfit = null,
    string? Rule = null,
    long? Ticket = null,
    string? Reason = null,
    long? Deal = null,
    long? Order = null,
    decimal? Price = null,
    bool? Partial = null);

/// <summary>
/// Sends a strategy's <see cref="TradeIntent"/> to the demo account after
/// <see cref="DemoOrderGuard"/> approves it with fresh account and risk state, and
/// records every decision in the journal. The kill switch is read before every order.
/// </summary>
public sealed class DemoOrderExecutor
{
    private readonly IDemoTradeTransport _transport;
    private readonly DemoOrderLimits _limits;
    private readonly Func<bool> _killSwitchActive;
    private readonly DemoOrderJournal _journal;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DemoOrderExecutor(
        IDemoTradeTransport transport,
        DemoOrderLimits limits,
        Func<bool> killSwitchActive,
        DemoOrderJournal journal,
        TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(transport);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(killSwitchActive);
        ArgumentNullException.ThrowIfNull(journal);
        if (!limits.IsValid)
            throw new ArgumentException("Demo order limits are invalid.", nameof(limits));

        _transport = transport;
        _limits = limits;
        _killSwitchActive = killSwitchActive;
        _journal = journal;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>
    /// Checks and sends one intent. Intents are handled one at a time, so two concurrent
    /// calls can never both pass the open-position or daily-loss check.
    /// </summary>
    public async Task<DemoExecutionOutcome> ExecuteAsync(
        TradeIntent intent,
        InstrumentSpecification specification,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(intent);
        ArgumentNullException.ThrowIfNull(specification);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await ExecuteOneAsync(intent, specification, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<DemoExecutionOutcome> ExecuteOneAsync(
        TradeIntent intent,
        InstrumentSpecification specification,
        CancellationToken cancellationToken)
    {
        var account = await _transport.GetAccountAsync(cancellationToken).ConfigureAwait(false);
        var risk = await _transport.GetRiskStateAsync(specification.Symbol, _limits.MagicNumber, cancellationToken)
            .ConfigureAwait(false);
        var reason = DemoOrderGuard.Check(intent, specification, account, risk, _limits, _killSwitchActive());
        var entry = new DemoJournalEntry(_time.GetUtcNow(), "open", "rejected", intent.Symbol, intent.Side,
            intent.Volume, intent.StopPrice, intent.TargetPrice, intent.StrategyRule);

        if (reason is not null)
        {
            await _journal.AppendAsync(entry with { Reason = reason }, cancellationToken).ConfigureAwait(false);
            return new DemoExecutionOutcome(false, reason, null);
        }

        var order = new DemoMarketOrder(intent.Symbol, intent.Side, intent.Volume, intent.StopPrice,
            intent.TargetPrice, _limits.MagicNumber, _limits.DeviationPoints, intent.StrategyRule);
        DemoOrderResult result;
        try
        {
            result = await _transport.SendMarketAsync(order, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            await TryAppendAsync(entry with { Outcome = OutcomeOf(exception), Reason = exception.Message })
                .ConfigureAwait(false);
            throw;
        }

        var warning = await TryAppendAsync(entry with
        {
            Outcome = "sent", Deal = result.Deal, Order = result.Order, Price = result.Price, Volume = result.Volume,
            Partial = result.Partial ? true : null
        }).ConfigureAwait(false);
        return new DemoExecutionOutcome(true, null, result, warning);
    }

    /// <summary>
    /// Closes every open position with this engine's magic number on the symbol. It runs
    /// even with the kill switch on (closing only reduces risk), but only on a demo account.
    /// Every position is tried; failures are journaled and reported together at the end.
    /// </summary>
    public async Task<IReadOnlyList<DemoOrderResult>> CloseAllAsync(string symbol, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var account = await _transport.GetAccountAsync(cancellationToken).ConfigureAwait(false);
            if (account.Mode != AccountMode.Demo)
                throw new InvalidOperationException($"Orders are allowed only on a demo account; this is a {account.Mode} account.");

            var positions = await _transport.GetPositionsAsync(symbol, _limits.MagicNumber, cancellationToken)
                .ConfigureAwait(false);
            var results = new List<DemoOrderResult>();
            var failures = new List<string>();
            foreach (var position in positions)
            {
                var entry = new DemoJournalEntry(_time.GetUtcNow(), "close", "sent", position.Symbol, position.Side,
                    position.Volume, Ticket: position.Ticket);
                try
                {
                    var result = await _transport.ClosePositionAsync(
                        position.Ticket, _limits.MagicNumber, _limits.DeviationPoints, cancellationToken).ConfigureAwait(false);
                    results.Add(result);
                    await TryAppendAsync(entry with
                    {
                        Volume = result.Volume, Deal = result.Deal, Order = result.Order, Price = result.Price,
                        Partial = result.Partial ? true : null
                    }).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OutOfMemoryException and not OperationCanceledException)
                {
                    failures.Add($"ticket {position.Ticket}: {exception.Message}");
                    await TryAppendAsync(entry with { Outcome = OutcomeOf(exception), Reason = exception.Message })
                        .ConfigureAwait(false);
                }
            }

            if (failures.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Could not close {failures.Count} of {positions.Count} positions ({results.Count} closed): " +
                    string.Join("; ", failures));
            }

            return results;
        }
        finally
        {
            _gate.Release();
        }
    }

    // A worker error means MT5 refused the request; anything else means the outcome is not known.
    private static string OutcomeOf(Exception exception) =>
        exception is InvalidOperationException ? "failed" : "unknown";

    // After an order reached MT5, a journal problem must never hide it: report it instead.
    private async Task<string?> TryAppendAsync(DemoJournalEntry entry)
    {
        try
        {
            await _journal.AppendAsync(entry, CancellationToken.None).ConfigureAwait(false);
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return $"The journal could not be written: {exception.Message}";
        }
    }
}
