# Backtest console

`src/GoldEngine.Tools.Backtest` runs the whole simulation pipeline from files: a tick CSV (`time,bid,ask`, as written by the tick export) and a symbol specification JSON (as written by `--spec-out`). It never connects to MT5, never sends orders and takes no credentials.

## End-to-end flow

1. On the Windows machine with MT5 open and logged in, export ticks and the symbol metadata:

   ```powershell
   dotnet run --project src/GoldEngine.Tools.TickExport -c Release -- `
     --symbol XAUUSDm --from 2026-01-05T00:00:00Z --to 2026-01-06T00:00:00Z `
     --out C:\gold-data\XAUUSDm_2026-01-05.ticks.csv --spec-out C:\gold-data\XAUUSDm.spec.json
   ```

2. Check the tick file before trusting it:

   ```powershell
   dotnet run --project src/GoldEngine.Tools.Backtest -c Release -- quality `
     --ticks C:\gold-data\XAUUSDm_2026-01-05.ticks.csv --symbol XAUUSDm --max-spread 0.50 --gap-seconds 60
   ```

3. Run a backtest:

   ```powershell
   dotnet run --project src/GoldEngine.Tools.Backtest -c Release -- run `
     --ticks C:\gold-data\XAUUSDm_2026-01-05.ticks.csv --spec C:\gold-data\XAUUSDm.spec.json `
     --timeframe M5 --strategy plumbing-test --stop-ticks 300 --target-ticks 300 `
     --slippage-ticks 1 --commission-per-lot 0 --tick-exits --trades-out C:\gold-data\trades.jsonl
   ```

The values above are placeholders for the command shape, not recommended settings: `--max-spread`, the stop/target distances, slippage and commission must be chosen by the user for their broker and account.

## `quality`

Reads the tick file and prints: count, first/last tick time, minimum/maximum/average spread, gaps longer than `--gap-seconds` (default 60), spreads wider than `--max-spread` (required, in price units) and ticks that share a timestamp with the previous tick (n ticks at one time count n - 1). `--list` (default 20) caps how many items are listed; the counts are always complete. Data is never changed. Ticks with the wrong order or an invalid Bid/Ask fail the command instead of being described.

## `run`

- **Candles:** Bid open/high/low/close per UTC bucket of `--timeframe` (`M1`, `M2`, `M5` default, `M15`, `M30`, `H1`), with the tick count as volume. A bucket without ticks gives no candle. These candles are a reproducible research input; they can differ from the terminal's chart (server time zone, broker tick filtering).
- **Quotes:** each candle is quoted with the last tick before its close (`TickQuoteProvider`). The decision for a candle uses that candle's complete OHLC and fills at that closing quote, so nothing after the close is used.
- **Exits:** by default stop/target are checked once per candle at the closing quote. `--tick-exits` checks every tick of the candle in order and closes at the first tick that reaches a level (long at Bid, short at Ask).
- **Costs:** `--slippage-ticks` (adverse, rounded up to whole ticks per fill) and `--commission-per-lot` (per side), both default 0. Spread is always paid through Bid/Ask fills.
- **Entry time:** an entry is labelled with the candle's open time (the candle key), but it fills at the last tick before that candle's close. Keep this in mind for hold-time or time-of-day analysis of the saved trades.
- **Edge candles:** if the tick range does not start or end on a timeframe boundary, the first and last candles are built from partial data and are still decided on.
- **Session:** every trade is labelled `UNCLASSIFIED`; session classification is not inferred until the broker schedule is confirmed.
- **Output:** symbol, settings, candles processed, closed trades, the position still open at the end (not counted), net/gross PnL in the account currency, costs, win rate, profit factor, expectancy, maximum drawdown and maximum consecutive losses. `--trades-out` saves closed trades as JSON Lines (`JsonlTradeStore`); it must not be an input file, and an existing file is kept unless `--overwrite` is given. A tick file that produces no candles fails the run.
- **Exit codes:** `0` done, `1` failed or cancelled (message, no stack trace), `2` invalid arguments.

### Strategies

| Name | What it does | What it is for |
|---|---|---|
| `none` | Never trades. | Checks that the data runs through candles, quotes and the lifecycle. |
| `plumbing-test` | Whenever flat, enters at the closing quote with the broker minimum volume, alternating buy and sell; stop and target are `--stop-ticks` / `--target-ticks` beyond the quote (buy: stop below Bid, target above Ask; sell: stop above Ask, target below Bid). | Exercises fills, exits, costs and accounting on real data. **It is not a trading strategy and its results say nothing about profitability.** |
| `pcm-experimental` | The previous four closed candles form a cycle (their high/low range). A candle closing above the cycle high buys at Ask; closing below the cycle low sells at Bid. Target projects `--pcm-target-percent` of the range from the broken level (default 90, i.e. a 100% projection with a 10% discount); stop is the cycle middle by default, or the opposite side with `--pcm-stop opposite`. Optional `--pcm-min-range`, `--pcm-max-range` and `--pcm-max-spread` filters are in price units and fail closed. `--pcm-neutral-zone` requires the breakout side to match the most recent pre-cycle close outside the cycle (published PCM direction rule, experimental translation). `--pcm-min-range-atr <multiple>` requires the cycle range to be at least that multiple of the 14-candle ATR, so the size filter adapts to volatility instead of a fixed price threshold. `--pcm-trend-ema-fast <n> --pcm-trend-ema-slow <n>` only allows breakouts aligned with the EMA trend on the backtest timeframe and fails closed during warmup. After an entry a fresh four-candle cycle must form before the next signal. Volume is the broker minimum. | Measures the owner's chosen PCM translation on historical ticks. **Experimental only: not canonical Fimathe (see `PCM_M5_XAUUSD_RESEARCH.md`), never wired to demo or live order execution, and no profitability is claimed.** |

| `h1m1-ca-experimental` | Rolling 4-hour wick channel (CA) with a 600-point minimum range, slicing into bands of at most 300 points, breakout entries both sides, stop beyond the opposite line plus 100 points, target one band beyond the broken edge, stop reversal with capped martingale (finite level/volume/cumulative-loss ceilings, `--h1m1-*`), maximum 3 take-profits per day, base volume 0.01. Run with `--timeframe M2 --tick-exits` to match the observed chart. | Measures an inferred reconstruction of the observable H1M1_PRO 1.6 settings (see `H1M1_CA_EXPERIMENTAL.md`). **Experimental only: not the original robot, equivalence is not claimed, never wired to demo or live order execution, and no profitability is claimed.** |

Example PCM run (values are placeholders, not recommended settings):

```powershell
dotnet run --project src/GoldEngine.Tools.Backtest -c Release -- run `
  --ticks C:\gold-data\XAUUSDm_2026-01-05.ticks.csv --spec C:\gold-data\XAUUSDm.spec.json `
  --timeframe M5 --strategy pcm-experimental --pcm-max-spread 0.50 `
  --slippage-ticks 1 --commission-per-lot 0 --tick-exits --trades-out C:\gold-data\pcm-trades.jsonl
```

Canonical Fimathe and Costurada are not offered: their rules have not been confirmed against primary sources (Fimathe fails closed, Costurada is pending). `pcm-experimental` is a separate, explicitly labelled measurement tool and does not change that status. A stop closer than the broker stops level, prices off the tick grid or any other invalid intent fails the run closed.
