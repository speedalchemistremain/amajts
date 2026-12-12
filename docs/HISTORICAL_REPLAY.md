# Historical candle replay

## Scope

The historical market-data pipeline has three distinct responsibilities:

- `HistoricalCandleCsvReader` parses a strict UTF-8 CSV file into decimal OHLCV candles.
- `HistoricalCandleReplay` validates and delivers candles sequentially to a caller-supplied consumer.
- `HistoricalBacktestRunner` orchestrates one caller-supplied strategy callback and one explicit quote-provider result per candle, then awaits a caller-supplied event handler.
- `FinancialBacktestRunner` connects replay to closed-trade accounting; its comparison path evaluates named caller-defined callbacks over the same candle stream with independent ledgers.

None of these components derives a strategy from indicators, repairs source data, submits broker orders, or claims strategy profitability.

## CSV contract

The first line must be exactly:

```csv
time,open,high,low,close,volume
```

Each subsequent row contains exactly six comma-separated fields:

- `time`: ISO-8601 timestamp with `Z` or an explicit numeric offset such as `+01:00`.
- `open`, `high`, `low`, `close`, `volume`: invariant-culture decimal values using a dot decimal separator.

The reader rejects malformed rows, invalid OHLCV values, missing timestamps/offsets, unexpected columns, and rows with the wrong number of fields. Errors include the source line number. It preserves source order and leaves the supplied stream open. It does not sort, fill gaps, infer a timeframe, or normalize timestamps to a market session.

Example:

```csv
time,open,high,low,close,volume
2026-01-05T10:00:00Z,100.10,101.25,99.50,100.75,12.5
2026-01-05T10:01:00Z,100.75,101.50,100.25,101.20,8
```

## Backtest runner contract

- Requires a valid `InstrumentSpecification`; every field must originate from the broker's symbol properties or an explicitly identified test fixture.
- Requires a quote-provider callback returning explicit Bid and Ask for each candle. A missing quote fails closed.
- Quote symbol and timestamp must exactly match the instrument and candle. Bid/Ask must be positive with Ask >= Bid.
- Strategy evaluation is injected by the caller and invoked once per candle; this runner does not call Fimathe or Costurada.
- A strategy event must match the candle timestamp and instrument symbol. An intent is allowed only with an Approved event.
- The event handler receives the event, explicit quote, and instrument specification, and is awaited before the next candle is requested.
- Candles must be valid and strictly increasing. The runner never sorts, repairs, or fills input.
- Cancellation and callback exceptions propagate to the caller.
- The runner returns the number of candle events fully processed.
- Callbacks are responsible for any simulation execution, risk decision, position management, and accounting. The runner itself does not calculate PnL or invent fills/costs.

## Quote, spread, and accounting boundary

OHLCV does not contain Bid/Ask. The runner therefore requires a quote source, with an exact timestamp match. `TickQuoteProvider` is the standard source: from recorded ticks it returns, for each candle, the last tick before that candle's close, labelled with the candle timestamp (real tick time kept in `LastSourceTickTime`), or null when no recent tick exists. It does not calculate quotes from candle close or divide a hypothetical spread.

`SimulationExecutor` can simulate a market fill from explicit Bid/Ask, an explicit slippage-in-ticks input, an explicit commission-per-lot input, and a valid instrument specification. Buy uses Ask; Sell uses Bid. It remains local simulation only.

For accounting, choose one spread representation for each trade:

- If gross PnL is calculated using Ask entry / Bid exit for a long (or Bid entry / Ask exit for a short), the spread is already embedded in fill prices; set `SpreadCost = 0`.
- If gross PnL is calculated on mid/reference prices, spread may instead be recorded as an explicit cost, calculated by the caller from the applicable quotes and volume.
- Never do both for the same trade. Commission, slippage, swap, and other explicit fees remain separate cost fields.
- `SimulatedTrade` accepts gross PnL and cost amounts in account currency from the caller. It does not derive contract economics, currency conversion, swap, or spread cost.

## Intrabar limitation

A candle's high/low does not reveal the order in which prices traded within the candle. When both stop and target fall inside the same candle, OHLC alone cannot establish which executed first. This runner does not choose an intrabar order or fabricate tick paths. A later exit simulator must use timestamped quotes/ticks or expose a clearly named and documented conservative assumption. The existing `PositionRules` includes a stop-first policy for its own OHLC evaluation; do not treat that policy as recovered market history.

## Replay contract

- Every candle must pass the shared candle validation rules.
- Timestamps must be strictly increasing. Duplicate and out-of-order candles are rejected.
- Input is never sorted or silently modified.
- Each valid candle is delivered sequentially, exactly once.
- The consumer is awaited before the next candle is delivered.
- Cancellation and consumer exceptions propagate to the caller.
- The returned count includes only candles successfully delivered to the consumer.
- No wall-clock reads or nondeterministic scheduling decisions are introduced by the replay component.

## Financial backtest boundary

`FinancialBacktestRunner` accepts caller-supplied callbacks that receive each candle and return already closed trades. Trade PnL, costs, session labels, and any strategy behavior are explicit callback inputs. Scenario comparison runs all callbacks sequentially on the same candles and keeps independent accounting ledgers.

A full strategy backtest still requires validated primary rules, an implemented strategy callback, suitable historical Forex data, and actual symbol/account metadata for any broker-specific economics. No Fimathe signal is generated by this layer.

## Safety and strategy boundary

- Historical simulation infrastructure only.
- No MT5 transaction or broker order APIs.
- No live execution.
- No hardcoded XAUUSD contract or tick specifications.
- Fimathe remains fail-closed / NoTrade while canonical rules are incomplete.
- Costurada remains Pending / fail-closed by default.
- Stop reversal and Martingale remain experimental, isolated simulation components; they are not implicitly activated by this runner.
- Synthetic unit-test candles use TEST.SYM and synthetic specifications, not broker values.


## Simulated trade lifecycle

The `GoldEngine.Backtesting` project composes the historical runner with `SimulationExecutor`, quote-based `PositionRules`, and `SimulatedTradeLedger`.

- One position at a time; pyramiding and simultaneous positions are rejected.
- Entry requires an `Approved` event with an explicit intent, broker-aligned prices and volume, valid stop/target direction, and a session label supplied by the caller.
- Entry and exit fills use the explicit quote snapshot and configured slippage ticks / commission-per-lot through `SimulationExecutor`.
- Long exits are evaluated against Bid; short exits against Ask. A stop or target is detected only when the supplied quote snapshot reaches the level. This does not claim that no crossing occurred between snapshots.
- The entry timestamp is never used to evaluate an exit. A position still open at end-of-data is returned as open; it is not force-closed or marked to market.
- Closed trades are built by `SimulatedTradeCalculator`: gross PnL uses quote midpoints and broker tick size/value/volume; the half-spread on each fill, the **realized** (tick-rounded, adverse) slippage and entry+exit commissions are recorded as separate `SpreadCost`, `SlippageCost` and `CommissionCost`. `NetPnl` therefore equals the result implied by the actual simulated fill prices, with no double counting. Requested slippage that rounds to a worse tick is charged at the realized amount.
- Swap, other fees, currency conversion, financing, and session classification are not inferred. Swap/other fees remain zero; the caller must supply a session label.
- The lifecycle does not size positions, approve strategy signals, activate Martingale/reversal, or bypass the caller's risk gate. An Approved event is treated as an already-authorized simulation intent, not as proof of strategy quality.
- The lifecycle is simulation-only. It has no MT5 transaction interface and cannot submit live orders.

This quote-snapshot lifecycle is deliberately different from OHLC stop/target evaluation. It avoids fabricating intrabar order but only observes the timestamps for which explicit Bid/Ask quotes are supplied. For tick-accurate research, use tick-exit mode below.

## Tick-exit mode (optional)

`HistoricalTradeLifecycle.RunAsync` has an overload with an extra `exitTicksProvider` callback. With `TickQuoteProvider`, pass `provider.GetCandleTicksAsync`:

```csharp
await lifecycle.RunAsync(candles, spec, options, strategy,
    provider.GetQuoteAsync, sessionResolver, provider.GetCandleTicksAsync);
```

- For each candle, before the strategy decision is applied, the open position is checked on every recorded tick of that candle, in source order: the ticks after the previous requested candle's close (including any skipped candles) and before this candle's close. These are the same ticks the candle's quote snapshot was built from, so no later tick is ever seen.
- The first tick that reaches the stop or target closes the position at that tick: long at Bid, short at Ask, with slippage and commission as configured, and with the tick's own time as exit time. If no tick touched a level, the candle snapshot is still checked, so tick-exit mode never misses an exit that the default mode would take.
- A position opened on a candle is only checked from the next candle's ticks on; ticks before its entry snapshot never close it.
- Exit ticks must match the symbol, have positive Bid/Ask with Ask >= Bid and never go back in time across the run; otherwise the run fails closed. `GetCandleTicksAsync` only answers for the candle quoted last.
- The lifecycle cannot check that a custom `exitTicksProvider` returns only ticks up to the candle's snapshot; the no-look-ahead guarantee holds for `TickQuoteProvider.GetCandleTicksAsync`.
- Entries still happen at the candle snapshot, labelled with the candle time, as in the default mode. After a tick exit in the same candle, a re-entry is labelled with that exit time instead, so trades never overlap in time. Results of the two modes can differ: a level touched between snapshots closes only in tick-exit mode, and when both levels are touched within one candle tick-exit mode takes the first one in time.
