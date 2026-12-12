// 📡 Trading signals: https://194-242-56-10.sslip.io/m/gh
using System.Globalization;
using GoldEngine.LiveExecution;

namespace GoldEngine.Tools.DemoTrade;

public enum DemoTradeAction
{
    Status,
    CloseAll
}

public sealed record DemoTradeOptions(
    DemoTradeAction Action,
    Mt5DemoTradeOptions Worker,
    string Symbol,
    long Magic,
    int DeviationPoints,
    string? JournalPath);

/// <summary>
/// Demo account console. It can show the account, today's risk and this engine's open
/// positions, and close them. It has no command that opens a position: entries come only
/// from a validated strategy, and none is wired yet.
/// </summary>
public static class DemoTradeCommand
{
    public const string Usage = """
        Usage:
          GoldEngine.Tools.DemoTrade status    --worker <mt5_demo_trade_worker.py> --symbol <name> --magic <n>
                 [--python <exe>] [--terminal-path <terminal64.exe>]
          GoldEngine.Tools.DemoTrade close-all --worker <mt5_demo_trade_worker.py> --symbol <name> --magic <n>
                 --journal <orders.jsonl> [--deviation <points>] [--python <exe>] [--terminal-path <terminal64.exe>]

          status     Account mode, currency, balance and equity; today's closed and open result
                     for the magic number; open positions with that magic number. Sends nothing.
          close-all  Closes every open position on the symbol with the magic number and appends
                     each close to the journal. Demo accounts only.
          The worker refuses real and contest accounts. Log in to the demo account in the MT5
          terminal first: there is no option for logins, passwords or servers.
        """;

    private const int DefaultDeviationPoints = 10;

    public static async Task<int> RunAsync(
        string[] args,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken,
        Func<Mt5DemoTradeOptions, IDemoTradeTransport>? transportFactory = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);

        if (!TryParse(args, out var options, out var problem))
        {
            await error.WriteLineAsync(problem).ConfigureAwait(false);
            await error.WriteLineAsync(Usage).ConfigureAwait(false);
            return 2;
        }

        var factory = transportFactory ?? (worker => new Mt5DemoTradeProcessTransport(worker));
        try
        {
            await using var transport = factory(options.Worker);
            await transport.ConnectAsync(cancellationToken).ConfigureAwait(false);
            if (options.Action == DemoTradeAction.Status)
                await PrintStatusAsync(transport, options, output, cancellationToken).ConfigureAwait(false);
            else
                await CloseAllAsync(transport, options, output, cancellationToken).ConfigureAwait(false);
            return 0;
        }
        catch (OperationCanceledException)
        {
            await error.WriteLineAsync("Demo trade cancelled. If an order or close was in flight, check the MT5 terminal.")
                .ConfigureAwait(false);
            return 1;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            await error.WriteLineAsync($"Demo trade failed: {exception.Message}").ConfigureAwait(false);
            return 1;
        }
    }

    private static async Task PrintStatusAsync(
        IDemoTradeTransport transport, DemoTradeOptions options, TextWriter output, CancellationToken cancellationToken)
    {
        var account = await transport.GetAccountAsync(cancellationToken).ConfigureAwait(false);
        var risk = await transport.GetRiskStateAsync(options.Symbol, options.Magic, cancellationToken).ConfigureAwait(false);
        var positions = await transport.GetPositionsAsync(options.Symbol, options.Magic, cancellationToken).ConfigureAwait(false);

        await output.WriteLineAsync(Invariant(
            $"account={account.Mode} currency={account.Currency} balance={account.Balance} equity={account.Equity}"))
            .ConfigureAwait(false);
        await output.WriteLineAsync(Invariant(
            $"{options.Symbol} magic={options.Magic} realizedToday={risk.RealizedToday} floating={risk.Floating} open={risk.OpenPositions}"))
            .ConfigureAwait(false);
        foreach (var p in positions)
        {
            await output.WriteLineAsync(Invariant(
                $"  ticket={p.Ticket} {p.Side} volume={p.Volume} open={p.PriceOpen} sl={p.StopLoss} tp={p.TakeProfit?.ToString(CultureInfo.InvariantCulture) ?? "none"} profit={p.Profit}"))
                .ConfigureAwait(false);
        }

        if (account.Mode != AccountMode.Demo)
            await output.WriteLineAsync("This is not a demo account: GOLD ENGINE will not send orders to it.").ConfigureAwait(false);
    }

    private static async Task CloseAllAsync(
        IDemoTradeTransport transport, DemoTradeOptions options, TextWriter output, CancellationToken cancellationToken)
    {
        // Closing uses only the magic number and deviation; the entry limits are placeholders.
        var limits = new DemoOrderLimits(MaxVolume: 1m, MaxOpenPositions: 1, MaxDailyLoss: 1m,
            options.DeviationPoints, options.Magic);
        var executor = new DemoOrderExecutor(transport, limits, () => false, new DemoOrderJournal(options.JournalPath!));
        var results = await executor.CloseAllAsync(options.Symbol, cancellationToken).ConfigureAwait(false);
        foreach (var result in results)
        {
            await output.WriteLineAsync(Invariant(
                $"  closed deal={result.Deal} price={result.Price} volume={result.Volume}")).ConfigureAwait(false);
        }

        await output.WriteLineAsync(Invariant($"{options.Symbol} magic={options.Magic} closed={results.Count}"))
            .ConfigureAwait(false);
    }

    private static bool TryParse(string[] args, out DemoTradeOptions options, out string problem)
    {
        options = null!;
        problem = "";
        if (args.Length == 0)
        {
            problem = "A command is required.";
            return false;
        }

        DemoTradeAction action;
        switch (args[0])
        {
            case "status":
                action = DemoTradeAction.Status;
                break;
            case "close-all":
                action = DemoTradeAction.CloseAll;
                break;
            default:
                problem = $"Unknown command '{args[0]}'.";
                return false;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        string[] known = ["--worker", "--python", "--terminal-path", "--symbol", "--magic", "--deviation", "--journal"];
        for (var i = 1; i < args.Length; i += 2)
        {
            if (!known.Contains(args[i]) || i + 1 >= args.Length || !values.TryAdd(args[i], args[i + 1]))
            {
                problem = $"Unknown, repeated or incomplete option '{args[i]}'.";
                return false;
            }
        }

        if (!values.TryGetValue("--worker", out var worker) || !values.TryGetValue("--symbol", out var symbol))
        {
            problem = "--worker and --symbol are required.";
            return false;
        }

        if (!values.TryGetValue("--magic", out var magicText) ||
            !long.TryParse(magicText, NumberStyles.None, CultureInfo.InvariantCulture, out var magic) || magic <= 0)
        {
            problem = "--magic must be a positive whole number.";
            return false;
        }

        var deviation = DefaultDeviationPoints;
        if (values.TryGetValue("--deviation", out var deviationText) &&
            (!int.TryParse(deviationText, NumberStyles.None, CultureInfo.InvariantCulture, out deviation) || deviation > 1000))
        {
            problem = "--deviation must be a whole number of points between 0 and 1000.";
            return false;
        }

        values.TryGetValue("--journal", out var journal);
        if (action == DemoTradeAction.CloseAll && string.IsNullOrWhiteSpace(journal))
        {
            problem = "close-all needs --journal so every close is recorded.";
            return false;
        }

        var workerOptions = new Mt5DemoTradeOptions(
            values.GetValueOrDefault("--python", "python"), worker, values.GetValueOrDefault("--terminal-path"));
        options = new DemoTradeOptions(action, workerOptions, symbol, magic, deviation, journal);
        return true;
    }

    private static string Invariant(FormattableString value) => value.ToString(CultureInfo.InvariantCulture);
}
