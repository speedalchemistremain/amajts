# Financial accounting in candle replay

`GoldEngine.Backtesting.FinancialBacktestRunner` connects the existing validated historical candle replay to `GoldEngine.Accounting`.

- The replay validates candle shape and strictly increasing source timestamps; it does not sort, repair, or synthesize input.
- A caller-supplied callback receives each candle sequentially and returns zero or more already closed `SimulatedTrade` records.
- The callback remains responsible for all strategy, entry, fill, exit, session labeling, gross PnL, and monetary-cost assumptions. The runner does not infer a candle timestamp's open/close meaning or enforce a candle-to-trade timestamp relationship.
- The runner validates every trade and rejects duplicate trade IDs rather than overwriting them. A replay failure or callback exception propagates, and no partial result is returned.
- On successful completion, the result contains the processed candle count and the deterministic accounting report. An empty replay returns an empty report with the established empty-data semantics.
- `CompareAsync` evaluates multiple named callbacks sequentially against the same candle stream and keeps independent ledgers. This supports side-by-side reports for caller-defined variants such as fixed lot, dynamic sizing, and martingale without implementing those sizing rules here.
- Scenario names are unique, ordinal, and preserve the caller's order. At least one scenario is required. Any invalid candle, callback failure, invalid trade, duplicate trade ID within a scenario, or cancellation aborts the comparison without returning partial results.
- The caller defines each variant and its outcomes; the comparison layer makes no claim that variants share identical risk, sizing, fill, or strategy assumptions beyond receiving the same candle objects.

The runner is independent of Fimathe, Costurada, MT5, and `StopReversalSimulator`. It adds no order path or external dependencies.


---

[📡 free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
