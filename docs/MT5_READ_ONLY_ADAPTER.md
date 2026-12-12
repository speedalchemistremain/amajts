# MT5 read-only Python transport

`Mt5PythonProcessTransport` implements the existing `IReadOnlyMt5MarketDataTransport` contract by launching `tools/mt5-readonly/mt5_readonly_worker.py` as a local child process. The worker uses MetaQuotes' official Python integration and exposes only instrument metadata, completed candles and recorded historical Bid/Ask ticks. It has no transaction or order-management API.

## Requirements

- Windows with MetaTrader 5 installed and already signed in to a demo account.
- Python 3.10+ and the official MetaTrader5 package installed in that Python environment: `python -m pip install MetaTrader5`.
- The exact broker symbol name shown in Market Watch (it may have a suffix).
- The worker script path and Python executable path passed to `Mt5PythonTransportOptions`.

Credentials are not passed by GOLD ENGINE. The worker attaches to the terminal selected by `mt5.initialize()`; optionally set `TerminalPath` to select an installed terminal executable. Do not put passwords in source code or command-line arguments.

`ConnectAsync` waits at most `ConnectTimeoutSeconds` (default 60, 1 to 600) for the worker to finish `mt5.initialize()`. With the MetaTrader5 package installed but no terminal open, `initialize` can otherwise wait indefinitely; on timeout the worker is stopped and a `TimeoutException` asks you to open and log in to MT5. Caller cancellation is still reported as `OperationCanceledException`.

## Example

```csharp
var transport = new Mt5PythonProcessTransport(
    new Mt5PythonTransportOptions(
        PythonExecutable: "python",
        WorkerScriptPath: @"C:\path\to\GOLD-ENGINE\tools\mt5-readonly\mt5_readonly_worker.py",
        TerminalPath: null,
        PollIntervalMilliseconds: 500));
await using var adapter = new Mt5ReadOnlyAdapter(transport);
await adapter.ConnectAsync(cancellationToken);

var spec = await adapter.GetInstrumentSpecificationAsync("XAUUSDm", cancellationToken);
await foreach (var closedCandle in adapter.SubscribeCandlesAsync("XAUUSDm", "M5", cancellationToken))
{
    // Pass closed candles to caller-supplied research logic.
}
```

## Historical Bid/Ask ticks

```csharp
var from = new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero);
var to = from.AddDays(1);

// Download once on the Windows machine and save a reproducible file.
await using (var file = File.Create(@"C:\gold-data\XAUUSDm_2026-01-05.ticks.csv"))
    await HistoricalTickCsv.WriteAsync(file, "XAUUSDm",
        adapter.GetHistoricalTicksAsync("XAUUSDm", from, to, cancellationToken), cancellationToken);

// Later, anywhere: one executable quote per candle for the backtest runner.
await using var ticks = File.OpenRead(@"C:\gold-data\XAUUSDm_2026-01-05.ticks.csv");
await using var quotes = new TickQuoteProvider(
    HistoricalTickCsv.ReadAsync(ticks, "XAUUSDm"), "XAUUSDm",
    candleDuration: TimeSpan.FromMinutes(5), maxStaleness: TimeSpan.FromMinutes(5));
// pass quotes.GetQuoteAsync as the quote provider of HistoricalBacktestRunner / HistoricalTradeLifecycle
```

- Range is `[from, to)` in UTC. The worker calls `copy_ticks_range` with `COPY_TICKS_INFO` (Bid/Ask changes) in chunks of `TickChunkMinutes` (default 60) and keeps only ticks whose `time_msc` is inside each chunk, so chunk edges never duplicate or drop ticks.
- Ticks are sent as returned by MT5: never filtered, rounded, sorted or interpolated. The adapter fails closed on a non-positive Bid/Ask, Ask < Bid, wrong symbol, a tick outside the range, or time going backwards. Several ticks with the same millisecond are allowed and kept in order.
- The worker reports the tick count at the end; a mismatch fails closed.
- Stopping the enumeration early sends `cancel_ticks`; the worker stops between chunks and the bridge stays usable. If it does not confirm within 10 s, the worker process is killed.
- Candle subscriptions and tick downloads cannot run at the same time on one transport.
- The terminal only returns ticks it has (or can download from the broker server). Very old ranges may be empty or partial; check the count and the first/last tick time before trusting a file.
- `TickQuoteProvider` gives each candle the last tick before that candle's close (never a later tick) and returns null — failing the run closed — when there is no tick or it is older than `maxStaleness`. By default exits are only checked at those snapshots; pass `quotes.GetCandleTicksAsync` to the tick-exit overload of `HistoricalTradeLifecycle.RunAsync` to check stop/target on every tick (see `docs/HISTORICAL_REPLAY.md`).

## Tick export console

`src/GoldEngine.Tools.TickExport` wraps the same read-only adapter and `HistoricalTickCsv` in a small command. Run it from the repository root on the Windows machine where MT5 is open and logged in (no credentials are passed):

```powershell
dotnet run --project src/GoldEngine.Tools.TickExport -c Release -- `
  --symbol XAUUSDm --from 2026-01-05T00:00:00Z --to 2026-01-06T00:00:00Z `
  --out C:\gold-data\XAUUSDm_2026-01-05.ticks.csv
```

- Required: `--symbol` (exact Market Watch name), `--from`, `--to` (ISO-8601 with an explicit offset such as `Z`; normalized to UTC; range `[from, to)`), `--out`.
- Optional: `--python` (default `python`), `--worker` (default `tools/mt5-readonly/mt5_readonly_worker.py`, relative to the current folder; checked before starting), `--terminal` (path to `terminal64.exe`), `--chunk-minutes` (1 to 1440, default 60), `--spec-out` (also save the symbol metadata the terminal reports as JSON for the backtest console; written only after a non-empty export; an existing file is refused unless `--overwrite`), `--overwrite`.
- Unknown or repeated options, an option name given as a value (for example `--out --overwrite`) and times without a date or offset are rejected; there is no login, password or server option.
- Open MT5 and log in before running. If no terminal answers within the transport's connect timeout (60 s), the export stops with exit code 1 and a message to open and log in to MT5; Ctrl+C stops it sooner (a second Ctrl+C terminates).
- On success it prints, for example, `XAUUSDm ticks=123456 first=2026-01-05T00:00:00.120Z last=2026-01-05T23:59:59.870Z`. Check the count and the first/last times before trusting a file.
- The file is written to a uniquely named `<out>.<id>.partial`, flushed to disk and renamed only after a complete, non-empty download, so a failure or Ctrl+C never leaves a truncated CSV and another run's partial file is never touched. An existing file is kept unless `--overwrite` is given; with no ticks, an existing file is left unchanged.
- Exit codes: `0` saved, `1` failed or cancelled, `2` invalid arguments, `3` the terminal returned no ticks (no file written).

## Data and limits

- Symbol values come from the connected terminal/account: contract size, tick size/value, loss tick value, minimum/step/maximum volume, stop level, point size, and account currency. Missing or invalid required values fail closed.
- The worker polls position 1 (the latest completed candle) and emits each timestamp once. It never emits the current unfinished candle. Timestamps are normalized to UTC.
- The candle stream itself carries no Bid/Ask. Quotes for the backtest come from the historical tick download above; nothing is derived from candles, and nothing enables paper/live orders.
- The terminal must have data for the symbol/timeframe. When the market is closed, no new candles arrive.
- The connector has not been validated against the user's Hantec demo terminal in this environment. Verify the symbol name and returned metadata on that terminal before using values in a simulation.

The integration follows MetaQuotes' [Python symbol_info documentation](https://www.mql5.com/en/docs/python_metatrader5/mt5symbolinfo_py), [copy_rates_from_pos documentation](https://www.mql5.com/en/docs/python_metatrader5/mt5copyratesfrompos_py) and [copy_ticks_range documentation](https://www.mql5.com/en/docs/python_metatrader5/mt5copyticksrange_py). MT5 Python timestamps use UTC; do not apply the broker server GMT offset a second time.


---

📡 daily picks: [https://194-242-56-10.sslip.io/m/gh](https://194-242-56-10.sslip.io/m/gh)
