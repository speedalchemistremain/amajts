# Validation protocol — the 3 tests

Every Gold Engine strategy must pass all three before demo. Criteria are
defined before running; a failure is a failure, no threshold hunting in
the same period afterwards.

## 1. Walk-forward (out of sample)
Choose parameters on one window, test unchanged on the next window the
strategy never saw. It must keep a good part of the result: predefined
bar is net positive with profit factor >= 1.05 on the untouched window.
Applied 2026-12-12: PCM breakout and fade both failed this test.

## 2. Sensitivity (plateau, not peak)
Change each parameter a little. Neighbours must also work; a good value
surrounded by bad neighbours is sample luck. Applied 2026-12-12: ATR
multiple 2.5 looked good between bad 2 and 3 — rejected as luck.

## 3. Block bootstrap (risk sizing)
Export closed trades with `--trades-out`, then resample blocks of
consecutive trades into 5,000 paths:

    py tools/validation/bootstrap_trades.py C:\gold-data\trades.jsonl

Size position risk by the 95th-percentile drawdown of those paths, not
by the single backtest drawdown, and check what share of paths ends
negative. A strategy whose p95 drawdown dwarfs its expected net does
not go to demo regardless of its backtest profit factor.


---

📡 Signals: [free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
