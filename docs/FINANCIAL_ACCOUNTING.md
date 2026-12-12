# Simulated financial accounting

`GoldEngine.Accounting` records completed simulated trades and aggregates realized results. It has no dependency on the strategy engines, MT5, or broker services.

## Input and cost semantics

- Each trade carries an explicit account-currency label. A report rejects mixed currencies rather than adding unlike amounts. No FX conversion, price-times-contract calculation, margin model, or broker fee schedule is inferred.
- Each trade records its positive decimal volume for audit and scenario comparison. Volume is not converted or checked against broker lot steps, and it does not participate in PnL calculations.
- The caller supplies gross PnL in the labeled account currency. Spread, commission, slippage, swap, and other fees are explicit non-negative monetary costs in that same currency. Net PnL is gross PnL minus all costs.
- `SimulatedTradeCalculator` can derive a closed record from entry/exit `SimulatedFill` values and an explicit, valid `InstrumentSpecification`. Gross PnL uses midpoint movement: signed midpoint price change divided by tick size, multiplied by an account-currency tick value and volume. Spread cost is half the quoted spread at entry plus half at exit; slippage is the sum of adverse fill slippage ticks; fill commissions are summed. These costs are subtracted once from midpoint gross PnL.
- Tick value rule: a winning midpoint move is converted with `TickValue` (MT5 `SYMBOL_TRADE_TICK_VALUE_PROFIT` semantics); a losing move, spread, and slippage are converted with `LossTickValue`, which is `TickValueLoss` (MT5 `SYMBOL_TRADE_TICK_VALUE_LOSS`) when the broker supplies it and `TickValue` otherwise. Costs always reduce the account, so they use the loss value. This is the same value `PositionSizer` uses, so the realized loss of a trade stopped at its planned stop matches the sized risk even when the two broker tick values differ (for example, an account currency other than the quote currency). Neither value is assumed; both come from the instrument specification.
- The calculator requires matching symbols, opposite fill sides, equal volume and execution mode, and chronological fills. It uses the supplied tick values and account currency; it does not use a contract-size assumption, perform FX conversion, or infer swap/other fees.
- Entry/exit prices are retained as decimal audit data; they do not produce PnL. Entry and exit timestamps, session label, and exit reason are supplied by the caller.
- A session label is required and is never inferred from a timezone or market calendar. Duration is exit time minus entry time; zero duration is valid.
- Invalid IDs, symbols, sides, volume, times, prices, costs, session labels, and exit reasons are rejected. Duplicate trade IDs are rejected in reports.

## Report semantics

- Reports sort by exit timestamp, then ordinal trade ID for ties. Drawdown and losing streaks use this stable order.
- Profit Factor is winning net PnL divided by the absolute sum of losing net PnL. It is null with zero trades or no losing trades; it is zero when there are losses and no wins.
- Win rate is positive-net trades divided by all closed trades; breakeven trades count in the denominator and are not wins or losses. Expectancy is average net PnL across all closed trades.
- Drawdown is computed from cumulative realized net PnL starting at zero. Absolute maximum drawdown is the largest prior peak-to-subsequent-trough decline. Percentage drawdown divides each decline by its prior positive peak; it is null if no positive peak exists.
- A losing streak counts consecutive negative-net trades; a breakeven or winning trade resets it.
- With zero trades, currency is null, totals and drawdown are zero, streak is zero, and ratio/average metrics (profit factor, win rate, expectancy, percentage drawdown) are null.
- Session summaries apply the same definitions within each explicitly supplied label, in ordinal label order.

## JSON Lines

`JsonlTradeStore` writes one UTF-8 JSON object per line using `System.Text.Json`, can replace a full file or append one validated trade, and reads records strictly. Append adds a line separator if the existing final record had no trailing newline. Blank, malformed, or invalid records cause a `FormatException` with the line number; records are not silently skipped.


---

[📡 free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
