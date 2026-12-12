// 📡 Signals → https://194-242-56-10.sslip.io/m/gh
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using GoldEngine.Core;

namespace GoldEngine.LiveExecution;

public sealed record Mt5DemoTradeOptions(
    string PythonExecutable,
    string WorkerScriptPath,
    string? TerminalPath = null,
    int ConnectTimeoutSeconds = 60,
    int RequestTimeoutSeconds = 30);

/// <summary>
/// JSON-lines bridge to <c>tools/mt5-demo-trade/mt5_demo_trade_worker.py</c>, which
/// refuses non-demo accounts. One request at a time; every request has a timeout. When
/// a request times out the worker is stopped, and for an order request the outcome is
/// unknown, so the caller must check positions in the terminal.
/// </summary>
public sealed class Mt5DemoTradeProcessTransport : IDemoTradeTransport
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(5);

    private readonly Mt5DemoTradeOptions _options;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private Process? _process;
    private int _disposed;

    public Mt5DemoTradeProcessTransport(Mt5DemoTradeOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.PythonExecutable);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.WorkerScriptPath);
        if (options.ConnectTimeoutSeconds is < 1 or > 600 || options.RequestTimeoutSeconds is < 1 or > 600)
            throw new ArgumentOutOfRangeException(nameof(options), "Timeouts must be between 1 and 600 seconds.");
        _options = options;
    }

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) == 1, this);
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_process is { HasExited: false })
                return;
            await StopAsync().ConfigureAwait(false);

            var start = new ProcessStartInfo
            {
                FileName = _options.PythonExecutable,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            start.ArgumentList.Add(_options.WorkerScriptPath);
            if (!string.IsNullOrWhiteSpace(_options.TerminalPath))
            {
                start.ArgumentList.Add("--terminal-path");
                start.ArgumentList.Add(_options.TerminalPath);
            }

            var process = new Process { StartInfo = start };
            if (!process.Start())
                throw new InvalidOperationException("Could not start the MT5 demo order worker.");
            _process = process;
            _ = process.StandardError.ReadToEndAsync(CancellationToken.None)
                .ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);

            using var ready = await ExchangeAsync(new { op = "initialize" }, "ready",
                TimeSpan.FromSeconds(_options.ConnectTimeoutSeconds),
                "MT5 did not finish initializing. Open the MT5 terminal, log in to the demo account and try again.",
                cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await StopAsync().ConfigureAwait(false);
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<DemoAccountState> GetAccountAsync(CancellationToken cancellationToken)
    {
        using var response = await RequestAsync(new { op = "account" }, "account", isOrder: false, cancellationToken)
            .ConfigureAwait(false);
        var root = response.RootElement;
        var mode = String(root, "mode") switch
        {
            "demo" => AccountMode.Demo,
            "real" => AccountMode.Real,
            "contest" => AccountMode.Contest,
            _ => AccountMode.Unknown
        };
        return new DemoAccountState(mode, String(root, "currency"), Decimal(root, "balance"), Decimal(root, "equity"));
    }

    public async Task<DemoRiskState> GetRiskStateAsync(string symbol, long magic, CancellationToken cancellationToken)
    {
        using var response = await RequestAsync(new { op = "risk_state", symbol, magic }, "risk_state", isOrder: false,
            cancellationToken).ConfigureAwait(false);
        var root = response.RootElement;
        return new DemoRiskState(Decimal(root, "realizedToday"), Decimal(root, "floating"), Int(root, "openPositions"));
    }

    public async Task<IReadOnlyList<DemoPosition>> GetPositionsAsync(string symbol, long magic, CancellationToken cancellationToken)
    {
        using var response = await RequestAsync(new { op = "positions", symbol, magic }, "positions", isOrder: false,
            cancellationToken).ConfigureAwait(false);
        if (!response.RootElement.TryGetProperty("positions", out var items) || items.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("MT5 demo worker response is missing 'positions'.");

        return items.EnumerateArray().Select(item => new DemoPosition(
            Long(item, "ticket"),
            String(item, "symbol"),
            Side(String(item, "side")),
            Decimal(item, "volume"),
            Decimal(item, "priceOpen"),
            Decimal(item, "sl"),
            Decimal(item, "tp") is var tp && tp > 0m ? tp : null,
            Decimal(item, "profit"))).ToArray();
    }

    public async Task<DemoOrderResult> SendMarketAsync(DemoMarketOrder order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (order.StopLoss <= 0m)
            throw new ArgumentException("A stop loss is required.", nameof(order));
        var request = new
        {
            op = "send_market",
            symbol = order.Symbol,
            side = order.Side == TradeSide.Buy ? "buy" : "sell",
            volume = order.Volume,
            sl = order.StopLoss,
            tp = order.TakeProfit ?? 0m,
            magic = order.MagicNumber,
            deviation = order.DeviationPoints,
            comment = order.Comment
        };
        using var response = await RequestAsync(request, "order_result", isOrder: true, cancellationToken).ConfigureAwait(false);
        return Result(response.RootElement);
    }

    public async Task<DemoOrderResult> ClosePositionAsync(long ticket, long magic, int deviation, CancellationToken cancellationToken)
    {
        using var response = await RequestAsync(new { op = "close_position", ticket, magic, deviation }, "order_result",
            isOrder: true, cancellationToken).ConfigureAwait(false);
        return Result(response.RootElement);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;
        await _lock.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopAsync().ConfigureAwait(false);
        }
        finally
        {
            // Not disposed: a request still waiting on the lock must see ObjectDisposedException, not a disposed semaphore.
            _lock.Release();
        }
    }

    private async Task<JsonDocument> RequestAsync(object request, string expectedType, bool isOrder, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) == 1, this);
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_process is not { HasExited: false })
                throw new InvalidOperationException("The MT5 demo order worker is not connected.");
            var timeoutMessage = isOrder
                ? "The order outcome is unknown: check positions and history in the MT5 terminal before trying again."
                : "Reconnect and try again.";
            return await ExchangeAsync(request, expectedType, TimeSpan.FromSeconds(_options.RequestTimeoutSeconds),
                timeoutMessage, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _lock.Release();
        }
    }

    // Caller holds the lock. On timeout or cancellation the worker is stopped, which also ends the pending read.
    private async Task<JsonDocument> ExchangeAsync(
        object request,
        string expectedType,
        TimeSpan timeout,
        string timeoutAdvice,
        CancellationToken cancellationToken)
    {
        var process = _process ?? throw new InvalidOperationException("The MT5 demo order worker is not connected.");
        using var stopWaiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var exchange = WriteAndReadAsync(process, request, stopWaiting.Token);
        var timer = Task.Delay(timeout, stopWaiting.Token);
        var first = await Task.WhenAny(exchange, timer).ConfigureAwait(false);
        await stopWaiting.CancelAsync().ConfigureAwait(false);

        if (first == exchange && exchange.IsCompletedSuccessfully)
        {
            var document = exchange.Result;
            var root = document.RootElement;
            var type = root.TryGetProperty("type", out var typeValue) && typeValue.ValueKind == JsonValueKind.String
                ? typeValue.GetString()
                : null;
            if (type == expectedType)
                return document;
            var message = root.TryGetProperty("message", out var messageValue) && messageValue.ValueKind == JsonValueKind.String
                ? messageValue.GetString()
                : null;
            document.Dispose();
            if (type == "error")
            {
                // The worker answered this request: it is still in step and stays connected.
                throw new InvalidOperationException(message ?? "The MT5 demo order worker reported an error.");
            }

            await StopAsync().ConfigureAwait(false);
            throw new InvalidDataException(
                $"Expected MT5 demo worker response '{expectedType}', received '{type ?? "nothing"}'; the worker was stopped.");
        }

        // Timeout, cancellation, broken pipe or malformed output: the worker may still answer
        // later, so it is stopped and no later request can read a stale line.
        _ = exchange.ContinueWith(static t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        await StopAsync().ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (first == exchange)
            await exchange.ConfigureAwait(false);
        throw new TimeoutException(
            $"MT5 did not answer within {timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture)} s; the worker was stopped. {timeoutAdvice}");
    }

    private static async Task<JsonDocument> WriteAndReadAsync(Process process, object request, CancellationToken cancellationToken)
    {
        var line = JsonSerializer.Serialize(request, JsonOptions);
        await process.StandardInput.WriteLineAsync(line.AsMemory(), cancellationToken).ConfigureAwait(false);
        await process.StandardInput.FlushAsync(cancellationToken).ConfigureAwait(false);
        var response = await process.StandardOutput.ReadLineAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new EndOfStreamException("The MT5 demo order worker exited without a response.");
        try
        {
            return JsonDocument.Parse(response);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The MT5 demo order worker returned malformed JSON.", exception);
        }
    }

    private async Task StopAsync()
    {
        var process = _process;
        _process = null;
        if (process is null)
            return;
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
            using var bound = new CancellationTokenSource(StopTimeout);
            await process.WaitForExitAsync(bound.Token).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is OperationCanceledException or InvalidOperationException
                                              or AggregateException or System.ComponentModel.Win32Exception)
        {
            // Never block on a worker that will not die; it is no longer used either way.
        }
        finally
        {
            process.Dispose();
        }
    }

    private static DemoOrderResult Result(JsonElement root) => new(
        Int(root, "retcode"), Long(root, "deal"), Long(root, "order"),
        Decimal(root, "price"), Decimal(root, "volume"),
        root.TryGetProperty("comment", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() ?? "" : "",
        root.TryGetProperty("partial", out var partial) && partial.ValueKind == JsonValueKind.True);

    private static TradeSide Side(string value) => value switch
    {
        "buy" => TradeSide.Buy,
        "sell" => TradeSide.Sell,
        _ => throw new InvalidDataException($"MT5 demo worker returned an unknown side '{value}'.")
    };

    private static string String(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String &&
        !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!
            : throw new InvalidDataException($"MT5 demo worker response is missing '{property}'.");

    private static decimal Decimal(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.TryGetDecimal(out var result)
            ? result
            : throw new InvalidDataException($"MT5 demo worker response has invalid '{property}'.");

    private static int Int(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.TryGetInt32(out var result)
            ? result
            : throw new InvalidDataException($"MT5 demo worker response has invalid '{property}'.");

    private static long Long(JsonElement root, string property) =>
        root.TryGetProperty(property, out var value) && value.TryGetInt64(out var result)
            ? result
            : throw new InvalidDataException($"MT5 demo worker response has invalid '{property}'.");
}
