# H1M1 CA experimental — reconstruction register

Backtest-only reconstruction of the observable H1M1_PRO 1.6 behaviour from
the settings screenshot shared by the owner on 2026-12-15. **This is not the
original robot and equivalence is not claimed**: the .ex5 is a black box, no
.set file was provided, and no code was copied. It is never wired to demo or
live order execution, and no profitability is claimed.

## Observed in the screenshot (implemented as shown)

- Symbol `XAUUSD.m` on the owner's real account, chart M2 (the backtest
  console now accepts `--timeframe M2`; the tick/spec files decide the symbol).
- CA formed over 4 hours, measured by wicks ("Medir por Pavio"), position kept
  across candle turns.
- Default target type, hand reversal on stop loss enabled, stop 100 points
  outside the line.
- Martingale on reversal enabled, financial martingale disabled.
- Buy and sell, fixed lot (0.03 in the screenshot; the backtest default here
  is 0.01).
- CA slicing ("fatiada") enabled, maximum range to slice 300 points, minimum
  range to form the CA 600 points.
- Breakeven and trailing disabled.
- Maximum 3 net take-profits per day.

## Deliberately NOT reproduced (repository safety rules)

- Maximum martingale turns 0 = unlimited in the screenshot. Here the ceiling
  is finite and validated (`--h1m1-max-recovery-levels`, default 3, range
  0-10); there is no sentinel that disables it.
- Daily gain/loss limits off in the screenshot. Here a cumulative-loss
  ceiling (`--h1m1-max-cumulative-loss`, default 100 account currency) and a
  volume ceiling (`--h1m1-max-volume`, default 0.08) halt the sequence for
  the day when reached.

## Inferred (not observed; chosen translations, open to correction)

- CA anchoring: rolling previous 4 hours of wick high/low, evaluated on
  candle close. The original may anchor to a fixed session start.
- Entry: candle close outside the CA enters at market (Ask for buy, Bid for
  sell) at the candle's closing quote, like the other experimental
  strategies. The original may enter intra-candle on touch.
- Slicing: the range is divided into equal bands no wider than 300 points;
  the target is one band beyond the broken edge. The original may manage
  partial exits per band; this lifecycle holds one position with one target.
- Stop: beyond the opposite CA line plus 100 points.
- Reversal: after a stop, the opposite side enters on the next decision with
  doubled volume (multiplier 2) against the same channel levels.
- Exit detection inside the backtest is inferred from the levels set (stop
  wins if both touched in one candle); use `--tick-exits` for tick-level
  exits. Realized loss for the cumulative ceiling is estimated from the
  entry-stop distance, without spread/commission/slippage.
- Day boundaries are UTC; the original uses broker server time.

## Unknown (needs the .set file or primary rules)

- Exact CA start/anchoring, whether the CA redraws after entries or targets,
  target projection formula, slice count/partial-exit rules, entry filters
  (spread, session, news), the "giant candle" and abort parameters visible
  but unreadable in the screenshot, and the martingale multiplier value.

## Running it

```powershell
dotnet run --project src/GoldEngine.Tools.Backtest -c Release -- run `
  --ticks C:\gold-data\XAUUSD-6meses.ticks.csv --spec C:\gold-data\XAUUSD.spec.json `
  --timeframe M2 --strategy h1m1-ca-experimental --h1m1-max-spread 0.50 `
  --slippage-ticks 1 --commission-per-lot 0 --tick-exits `
  --trades-out C:\gold-data\h1m1-ca-trades.jsonl
```

Judge it by `docs/VALIDATION_PROTOCOL.md`: criteria before running,
walk-forward, parameter sensitivity and block bootstrap. The six-month file
contains already-seen periods, so it can only keep the hypothesis alive, not
validate it.


---

📡 Signals: [free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
