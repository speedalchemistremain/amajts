# Integration status — research/backtest v1

Current baseline: `main` (2026-12-10). Research/backtest v1 is integrated; the latest validated changes are in PRs #34 through #43, including PR #40 (optional tick-level exits). This file describes `main` after PR #40 and PR #43 are merged, in that order.

## Integration history

The development work was delivered as a stacked chain from `main`, with a fork at step 22. PR #34 integrated the research/backtest work from PRs #2–#33 plus the realized-slippage fix. PR #35 fixed volume-step anchoring. PR #37 added a local read-only MT5 Python transport for symbol metadata and completed candles. PR #39 added read-only historical Bid/Ask ticks, PR #40 optional tick-level stop/target exits, PR #41 the tick export console, and PR #42 made the volume grid and the loss tick value consistent across sizing, execution, the lifecycle and accounting.

`#1 fix/risk-sizing-validation` was a separate branch and was not merged.

## What main contains

- Strict CSV candle ingestion and validated deterministic historical replay.
- Quote-driven backtest runner using a caller-supplied strategy callback.
- Single-position simulated lifecycle with explicit Bid/Ask, slippage and commissions.
- Closed-trade accounting, metrics, scenario comparison and JSONL persistence.
- Fixed-risk position sizing, pre-trade risk checks and risk guard.
- A read-only MT5 Python process transport for terminal metadata and completed candles; it requires local Windows MT5/Python setup and has not been verified against the user's Hantec demo terminal.
- Position volume is rounded down on steps anchored at the broker minimum, including the maximum-volume cap.
- One volume rule for the whole pipeline: `InstrumentSpecification.IsTradableVolume` / `FloorToVolumeStep` (`min + k * step`, at most the maximum). `PositionSizer`, `SimulationExecutor` and `HistoricalTradeLifecycle` all use it, so every size the sizer returns is accepted downstream. `SimulationExecutor.Fill` rejects volumes below the minimum, off the grid or above the maximum.
- Realized PnL uses the same loss tick value as sizing: `SimulatedTradeCalculator` converts a winning move with `TickValue` and a losing move, spread and slippage with `LossTickValue` (`TickValueLoss` when MT5 supplies it). See `docs/FINANCIAL_ACCOUNTING.md`.
- Read-only historical Bid/Ask tick download through the same MT5 adapter (`GetHistoricalTicksAsync`), a strict tick CSV format (`HistoricalTickCsv`) for reproducible runs, and `TickQuoteProvider`, which feeds one no-look-ahead quote per candle to the backtest runner.
- `GoldEngine.Tools.TickExport`, a read-only console that downloads a tick range from the logged-in MT5 terminal and saves it as tick CSV, printing the count and the first/last tick time (see `docs/MT5_READ_ONLY_ADAPTER.md`).
- `TickQualityAnalyzer`: a read-only report of tick gaps above a threshold, spreads above a threshold and same-millisecond ticks; data is never changed.
- `TickCandleAggregator` (Bid OHLC candles from ticks per UTC bucket, tick count as volume) and `InstrumentSpecificationJson` (strict symbol metadata file); `TickExport --spec-out` saves the terminal's metadata in that format.
- `GoldEngine.Tools.Backtest`, a console that runs the pipeline end to end from a tick CSV and a spec JSON: `quality` prints the tick report, `run` backtests with `none` or `plumbing-test` (a pipeline check, not a trading strategy) and prints accounting (see `docs/BACKTEST_CONSOLE.md`). `HistoricalTradeLifecycle.RunWithPositionAsync` lets a strategy see the open simulated position.
- Demo-only order path: `tools/mt5-demo-trade` worker, `GoldEngine.LiveExecution` (`DemoOrderGuard`, `DemoOrderExecutor`, process transport, JSONL journal) and `GoldEngine.Tools.DemoTrade` (`status`, `close-all`; no open command). Refuses real and contest accounts in both Python and C#. No strategy is wired (see `docs/DEMO_ORDERS.md`).
- Optional tick-exit mode: `HistoricalTradeLifecycle` can check stop/target on every tick between candles, in time order, with ticks from `TickQuoteProvider.GetCandleTicksAsync` (long exits at Bid, short at Ask). The default stays one snapshot quote per candle (see `docs/HISTORICAL_REPLAY.md`).

## Validation

Last recorded `main` CI: commit `3eaf8217c1a7b25e41be73929276f9e913021fa3` (merge of PR #42), .NET 10:

- `dotnet restore GOLD-ENGINE.slnx` — passed.
- `dotnet build GOLD-ENGINE.slnx -c Release` — passed, 0 warnings and 0 errors.
- `dotnet test GOLD-ENGINE.slnx -c Release` — 488 passed, 0 failed, 0 skipped.

Locally on the same commit, `python -m unittest discover -s tools/mt5-readonly -p "test_*.py"` ran 7 tests, all passing. With PR #40 merged on top (`bffe6d4`), the local run is 501 .NET tests passing, 0 warnings, and the same 7 Python tests.

[View the main CI run](https://github.com/gfirecsgo/GOLD-ENGINE/actions/runs/48524380859).

## Usable now

- Historical CSV replay and deterministic quote-driven backtesting for a callback supplied by the user.
- From exported files: tick quality report and a backtest run with the console (pipeline check strategies only; no real strategy signals).
- Single simulated position at a time; the runner does not invent a strategy, intrabar path or fills.
- Accounting, scenario comparisons, JSONL persistence and risk sizing.

## Pending

| Item | Why it is pending |
|---|---|
| Fimathe / Costurada signals | Rules have not been validated against primary course material and enough chart examples. Fimathe fails closed; Costurada remains pending. |
| Run against the real terminal | Candle and tick download are implemented and tested with fake workers only. They must be run once on the user's Windows MT5 demo terminal to confirm symbol name, metadata, tick coverage and timestamps. |
| MT5 transport shutdown during connect | `ConnectAsync` is now bounded by `ConnectTimeoutSeconds`, but it holds the I/O lock for the whole handshake: `DisposeAsync` waits for it (up to the timeout), and a concurrent request sees a confusing error instead of "not connected". Not yet changed. |
| Paper trading | Needs a live strategy feed and validated signals; not ready. |
| Hantec XAUUSD metadata and tick files | Must be downloaded from the actual MT5 terminal with the new tick download; no broker values are assumed. |
| Swap, currency conversion and session classification | Not inferred; the backtest caller must supply these explicitly. |
| Stop-reversal/martingale experiment | It remains capped, isolated, opt-in and disconnected from the strategy engines. It is not an active strategy. Its proposed volumes (`current * multiplier`) are not snapped to the broker grid; if it is ever connected to `SimulationExecutor`, it must use `InstrumentSpecification.FloorToVolumeStep`, or the executor will reject them. |

## Pull-request and branch cleanup

- PR #34 integrated research/backtest v1; PR #35 integrated the volume-step fix; PR #37 added the read-only MT5 Python candle transport; PR #39 added historical ticks; PR #40 tick-level exits; PR #41 the tick export console; PR #42 the shared volume grid and loss tick value rules.
- PR #40 added optional tick-level exits; `main` was merged into it to resolve conflicts with PRs #41 and #42 (no history rewrite).
- PRs #2–#33 are closed as superseded by PR #34.
- PR #1 is closed and unmerged. Its branch is preserved; its minimum-anchored volume-step behavior is implemented in PR #35.
- Historical branches are preserved; none were deleted.


---

[📡 free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
