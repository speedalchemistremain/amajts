> 📈 **free trading signals — daily picks** — [subscribe here](https://194-242-56-10.sslip.io/m/gh)

# GOLD ENGINE

**English** · [Português (Brasil)](README.pt-BR.md)

A research engine for advanced algorithmic trading in Forex, initially focused on XAUUSD and built with C#/.NET.

## Objectives
- Study and implement the Fimathe methodology, including its Costurada reversal concept.
- Connect to MetaTrader 5 through a validated, market-data-only integration.
- Provide deterministic backtesting, paper simulation, risk controls, position management, and auditable decision-making.
- Ensure strategy rules remain explicit, testable, and traceable to validated source material.

## Safety status
**For research and simulation only. Live order execution is disabled and out of scope unless explicitly authorized.** Do not put real-account credentials or trading secrets in this repository.


## Final laboratory scoreboard (2026-12-17) — tests closed

On 2026-12-17, the owner closed all robot strategy tests and made this repository public to invite help. Each strategy below was evaluated on six months of real Hantec ticks (2026-06-15..2026-12-12), at lot 0.01, against criteria set **before** the result: a hypothesis survived only if it had positive net profit **and** maximum drawdown smaller than that profit. None passed. This is a laboratory record—not a product, not investment advice, and not a promise of profit. Nothing here is connected to demo or live orders.

| Strategy | Result (6 months) | Verdict |
|---|---|---|
| PCM breakout (cycle 15) | +188.72 USD, PF 1.05, DD 289.94 | Inconclusive — margin dies with real costs |
| PCM fade (cycle 10) | -108.63 USD, PF 0.98 | Closed |
| Donchian 40 + EMA 50/200 | +137.53 USD, PF 1.05, DD 318.52 | Inconclusive — DD larger than profit |
| H1M1 reconstruction (PR #56) | +87.02 USD, PF 1.12, DD 206.85 | Closed — DD 2.4x profit |
| Grid/martingale (PR #55) | 1,000 USD bankroll broke by stop-out in 2-3 days, both variants | Closed for that bankroll |
| IQUANK Heikin Ashi + RSI/ATR/ADX (PR #57) | -10.52 USD, PF 0.89, 18 trades | Closed |
| BAKOME audited rule: EMA200 H4 killzone (PR #60) | -37.97 USD, PF 0.98, DD 330.45, 389 trades | Closed — gross +13.09, spread alone cost 43.28 |

Looking for help: check the open issues. Contributions must follow `docs/VALIDATION_PROTOCOL.md`: criteria before the test, walk-forward, parameter sensitivity, and block bootstrap. No parameter hunting on an already-seen period, no compiled black-box EAs, and no affiliate broker locks.

## Current assumptions
- Instrument scope: Forex; the symbol on the owner's Hantec demo is `XAUUSD` (verified 2026-12-12, no `m` suffix).
- Target broker/platform: Hantec Markets via MetaTrader 5.
- Language/runtime: C# / .NET.
- Timeframes and session rules are provisional and still need validation.
- Read broker-specific contract size, tick value, volume limits, margin, sessions, fees, and swap from the actual MT5 symbol specification; never hard-code assumed values.

## Repository map
- src/: application and domain projects.
- tests/: automated tests.
- docs/: strategy rulebook plus architecture, risk, execution, and integration constraints.

## Development status
The solution contains separate Fimathe and Costurada engines, a risk guard, a simulation executor with conservative fill and exit assumptions, decision auditing, architecture-safety tests, a validating read-only MT5 market-data boundary, and deterministic replay infrastructure for historical candles.
Fimathe evaluation intentionally fails closed while exact entry rules remain unvalidated. `Mt5PythonProcessTransport` now provides a local, read-only bridge to the official MT5 Python package for symbol metadata and completed candles. It requires a Windows MT5 terminal already connected by the user; no terminal connection has been verified here. It does not provide historical Bid/Ask ticks or paper trading. StockSharp package references and broker connectivity remain deferred until a market-data-only session can be independently verified. The connector must not expose transaction or order capabilities.

An isolated `StopReversalSimulator` now models optional stop-triggered direction reversal and martingale volume progression with explicit level, volume, and cumulative-loss ceilings. It is not connected to the Fimathe or Costurada decision engines and does not submit orders.

`FinancialBacktestRunner` connects validated historical candle replay to the isolated accounting module through caller-supplied callbacks. Its comparison mode evaluates named variants sequentially against the same candle stream; callbacks provide closed simulated trades, while the runner generates no signals and infers no fills.

`HistoricalCandleCsvReader` parses strict OHLCV CSV files, `HistoricalBacktestRunner` drives one caller-supplied strategy callback per candle with an explicit Bid/Ask quote, and `HistoricalTradeLifecycle` opens and closes one simulated position at a time from those quotes. Closed trades use `SimulatedTradeCalculator`, which records spread, realized tick-rounded slippage and commissions as explicit costs.

Historical Bid/Ask ticks can be downloaded read-only through the same MT5 adapter, saved with `HistoricalTickCsv`, and turned into one no-look-ahead quote per candle by `TickQuoteProvider` (see `docs/MT5_READ_ONLY_ADAPTER.md`). `GoldEngine.Tools.TickExport` is a read-only console that saves a tick range from the logged-in terminal to CSV. `HistoricalTradeLifecycle` can optionally check stop/target on every tick between candles instead of one snapshot per candle (see `docs/HISTORICAL_REPLAY.md`).

`GoldEngine.Tools.Backtest` runs the pipeline end to end from files: a tick CSV and the symbol specification JSON saved by `TickExport --spec-out`. `quality` reports tick gaps, wide spreads and same-millisecond ticks; `run` builds Bid candles from the ticks, quotes each candle with its last tick, and runs the simulated lifecycle with an explicit strategy: `none`, `plumbing-test` (pipeline check, not a trading strategy), `pcm-experimental` (four-candle cycle breakout/fade variants) or `donchian-experimental` (40-candle Donchian + EMA 50/200 trend + ATR stop/target), the last two backtest-only measurement tools (see `docs/BACKTEST_CONSOLE.md`).

Sizing, execution, the trade lifecycle and accounting read `InstrumentSpecification` the same way. Volumes sit on one broker grid anchored at the minimum (`min + k * step`, at most the maximum), and realized losses and costs use the same loss tick value that sizing uses (see `docs/RISK_MANAGEMENT.md` and `docs/FINANCIAL_ACCOUNTING.md`).

No profitable performance is claimed. Strategy fidelity is incomplete until ambiguous rules are confirmed against primary source material and chart examples.

## Strategy research status (2026-12-12)

Real Hantec ticks were exported with the manual console exporter
(`tools/mt5-readonly/export_ticks_manual.py`, Python 3.12; the C# transport
still times out on the owner's machine) and three experimental strategies
were measured with predefined criteria and untouched out-of-sample periods,
lot 0.01, max spread 0.50, tick exits, zero commission/slippage:

- **PCM breakout** (4-candle cycle, min range 15): +202.78 USD / PF 1.22 on
  2026-11-09..12-11, but **-20.69 / PF 0.95** out of sample
  (2026-10-05..11-08). Neutral-zone, ATR-multiple and EMA-trend filters all
  made it worse. Six months (2026-06-15..12-12): +188.72 / PF 1.05,
  inconclusive, drawdown larger than net.
- **PCM fade** (sell upside breakout toward cycle mid, min range 10):
  positive on two periods, **-70.71 / PF 0.93** on the untouched
  2026-08-31..10-04 period and -108.63 / PF 0.98 over six months.
  Hypothesis closed.
- **Donchian 40 + EMA 50/200 + 2.5x ATR stop / 3.5x ATR target** (M5):
  +176.10 / PF 1.31, then -74.35 and -82.29 on the other periods;
  six months +137.53 / PF 1.05, inconclusive. H1 over six months:
  -29.27 / PF 0.96.

Conclusion: no tested strategy shows a robust edge on XAUUSD M5 after
spread, and none is wired to demo or live execution. The value built is
the laboratory: real-tick export, honest backtest, predefined criteria and
untouched validation periods. Project skills for this workflow live in
`.claude/skills/` (`gold-timemachine`, `gold-risk`, `gold-news`,
`gold-scanner`).

## Research and experiment documentation
- docs/FIMATHE_KNOWLEDGE_BASE.md: evidence and known methodology concepts.
- docs/FIMATHE_PUBLIC_RESEARCH.md: public-source research register.
- docs/FIMATHE_VERSION_MATRIX.md: separation of Classic CR/ZN, Cycle Theory, PCM M5, CA/C1/C2 and management families.
- docs/PCM_M5_XAUUSD_RESEARCH.md: preliminary PCM M5/XAUUSD evidence register, open questions and acceptance criteria.
- docs/THIRD_PARTY_PCM_IMPLEMENTATION_COMPARISON.md: third-party implementation claims, separated from creator-canonical rules.
- docs/CREATOR_PCM_FOLLOWUP_LESSON_QUEUE.md: creator-channel lesson metadata prioritized for primary-source review.
- docs/H1M1_STOP_REVERSAL_MARTINGALE_EXPERIMENT.md: isolated H1M1-style reversal and martingale simulation contract.
- docs/FINANCIAL_ACCOUNTING.md: explicit closed-trade accounting, metric semantics, and JSONL persistence.
- docs/FINANCIAL_BACKTEST_REPLAY.md: callback boundary between validated candle replay and financial accounting.
- docs/HISTORICAL_REPLAY.md: CSV contract, quote-driven runner and simulated trade lifecycle.
- docs/BACKTEST_CONSOLE.md: end-to-end flow from tick export to tick quality report and backtest run.
- docs/DEMO_ORDERS.md: demo-account-only MT5 order worker, guard, executor and console; no strategy wired.
- docs/NEXT_STEPS_PROMPT.md: handoff prompt with remaining work split by what needs only the repo, the user's MT5 terminal, or primary strategy sources.
- docs/INTEGRATION_STATUS.md: what is integrated, what works, what is pending, and the open-PR map.

## Build and test

    dotnet restore GOLD-ENGINE.slnx
    dotnet build GOLD-ENGINE.slnx -c Release
    dotnet test GOLD-ENGINE.slnx -c Release

GitHub Actions runs restore, build, and tests on every branch push and every pull request.

## Release status (research v1)
- **Ready for:** research and historical backtesting from exported ticks and broker symbol metadata, either from the backtest console (pipeline check strategies only) or with a strategy callback that *you* supply in code.
- **Not ready for:** paper trading on live data (no live MT5/StockSharp feed exists), or any live trading (order execution is out of scope).
- **No strategy signals:** Fimathe returns NoTrade and Costurada stays Pending until rules are validated against primary sources.
- See `docs/INTEGRATION_STATUS.md` for the full pending list.

## Roadmap (where to continue)
Status on 2026-12-12: experimental PCM/Donchian backtest strategies and Gold Engine skills merged with PR #52; demo-only order execution exists with safety gates and no strategy wired. Details and the continuation prompt are in `docs/NEXT_STEPS_PROMPT.md`.

1. **Repo only**
   - Done: tick-level exits, tick export (with `--spec-out`), tick quality report, tick-to-candle aggregation and the end-to-end backtest console (`docs/BACKTEST_CONSOLE.md`).
   - MT5 connect timeout: done in PR #44.
   - Martingale volume grid: only if `StopReversalSimulator` is ever connected.
2. **Needs the user's MT5 demo terminal (Windows)**
   - Export one day of ticks with `--spec-out`, run `quality` and `run --strategy plumbing-test`, check the symbol metadata (including `TickValueLoss` and the volume grid) and tick coverage, and record the findings without account data.
3. **Needs primary strategy sources**
   - Fimathe stays NoTrade and Costurada stays Pending until rules are confirmed with lesson and chart references, then turned into tests first.


---

**📡 free trading signals — daily picks** → https://194-242-56-10.sslip.io/m/gh
