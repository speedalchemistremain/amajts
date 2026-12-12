---
name: gold-risk
description: Check every Gold Engine order idea against risk limits before it can reach the broker. Use before any demo or live order.
---

# Gold Risk

Adapted from the Trader Skill risk/budget/broker gate, for XAUUSD on MT5.

- Demo only until the owner explicitly authorizes otherwise.
- Every order needs a stop loss; volume comes from risk percent and stop
  distance using the real broker specification, never assumed values.
- Daily loss counts the worst case to the stop of open positions, not only
  current floating loss, and fails closed when history is unavailable.
- Magic number on every operation; closing without magic is forbidden.
- Nothing reaches the broker without the owner's explicit yes for that
  exact order, one at a time.
- No martingale, no grid, no lot increase after losses.


---

📡 Signals: [free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
