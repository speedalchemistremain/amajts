# Risk Management

All values below are provisional simulation settings, not a recommendation to trade.

## Provisional limits
- Reference balance: EUR 1,000.
- Risk budget per trade: EUR 2.50 (0.25%).
- Daily loss ceiling: EUR 10 (1%).
- Maximum simultaneous positions: 1.
- Stop after 2 consecutive losses.
- No martingale, grid escalation, or loss-recovery sizing.
- Daily loss includes realized and unrealized P/L and trading costs.

## Sizing requirements
Sizing must use actual broker metadata: contract size, tick size, tick value, minimum volume, volume step, stop distance, account currency conversion, spread, commission, slippage, margin, stop level, and freeze level.

If minimum tradable volume exceeds the configured risk budget, the engine must reject the trade.

## Pre-trade checks
- Market data is fresh and valid.
- Symbol/session is tradable.
- Stop distance is valid.
- Worst-case loss including costs is within budget.
- Margin and exposure limits pass.
- Daily and consecutive-loss limits pass.
- No duplicate/conflicting position exists.

## Pre-trade gate (`PreTradeRisk`)
1. `RiskGuard`: kill switch, configuration, daily loss (realized + unrealized - costs), consecutive losses, open positions.
2. `PositionSizer`: stop side, tick alignment, broker stops level, volume step/min/max. Volumes are floored onto the broker grid anchored at the minimum (`min + k * step`, `InstrumentSpecification.FloorToVolumeStep`). `SimulationExecutor` and `HistoricalTradeLifecycle` validate intents with the same rule (`InstrumentSpecification.IsTradableVolume`), so every size the sizer returns is accepted downstream.
3. Daily room: worst-case loss of the new trade must fit inside `MaximumDailyLoss + daily P/L - open risk to stops`.

Any failure rejects with a reason code. Size is never reduced to squeeze into the remaining room and never increased after a loss.

## Kill switch
The simulation kill switch blocks new simulated intents. It is not represented as a live-account emergency control.


---

📡 daily picks: [https://194-242-56-10.sslip.io/m/gh](https://194-242-56-10.sslip.io/m/gh)
