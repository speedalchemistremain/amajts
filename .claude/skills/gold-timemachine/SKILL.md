---
name: gold-timemachine
description: Replay a Gold Engine strategy on real Hantec ticks before risking money. Use before approving any strategy change.
---

# Gold Timemachine

Our version of the Trader Skill "time machine", but on real broker ticks
instead of Yahoo bars.

1. Export ticks with `tools/mt5-readonly/export_ticks_manual.py` (symbol
   `XAUUSD`, Python 3.12, Hantec terminal path). Never paste credentials.
2. Define the approval criterion BEFORE running (net positive, profit
   factor threshold, minimum trades).
3. Run `GoldEngine.Tools.Backtest` with `--tick-exits` on a period the
   parameters were not chosen on. One run, no threshold hunting afterwards.
4. Report net, profit factor, drawdown, trades and expectancy per trade.
   A single good period surrounded by bad neighbours is luck, not edge.
5. Strategies stay backtest-only until they pass out-of-sample and cost
   stress (commission + slippage). Never wire to demo/live without the
   owner's explicit approval.


---

📡 daily picks: [https://194-242-56-10.sslip.io/m/gh](https://194-242-56-10.sslip.io/m/gh)
