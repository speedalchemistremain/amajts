# Stop reversal and martingale simulation experiment

**Status:** isolated simulation component; experimental, not a validated trading strategy  
**Reference:** user-provided H1M1 Pro demonstration and transcript  
**Instrument scope:** Forex instruments; XAUUSDm on Hantec Markets is the initial reference symbol, but all price/volume economics must come from the broker's instrument specification  
**Execution:** historical/backtest simulation only; MT5 remains read-only

## Evidence boundary

The H1M1 Pro demonstration describes a stop-triggered direction change and gives an example of doubling volume after successive stops (for example, 0.01, 0.02, 0.04, 0.08). It also describes fixed-lot and risk-based sizing as separate modes. These are claims about a third-party robot, not canonical Fimathe rules and not independently verified performance.

The transcript does not fully specify the exact channel construction, stop placement, next-entry trigger, timing, spread/commission treatment, or all reset conditions. This component therefore models only the sequence mechanics after an already-classified simulated exit. It does not generate entries or infer a signal from a stop.

## Transcript evidence inventory

The following are statements in the user-provided, machine-translated demonstration transcript. Timestamps identify where a statement appears; they are not independent validation, and units/meaning may be affected by translation or chart context.

| Timestamp | Statement in the demonstration | What remains unspecified |
| --- | --- | --- |
| 21:31–22:10 | The channel/range is described with an 800-point minimum and 1,000-point maximum. | Symbol-specific point size, exact range construction, candle selection, and what the tool does when a range is outside these bounds. |
| 22:18–22:28 | A default stop is described as about 2,000–2,200 points. | Whether this is fixed, derived from the channel, or adjusted by instrument/session. |
| 22:43–23:34 | On one November example, the prior day's candle base is used instead of the current day's base, with possible gap closure given as the reason. | The date-independent condition, gap definition, exact reference candle, and whether this rule applies in other cases. |
| 23:39–24:16 | A displayed 1,287-point range is associated with a 2,700–2,800-point stop; a buy is described after a break. | The apparent exception to the 1,000-point maximum, stop formula, breakout confirmation, price side, and intrabar ordering. |
| 25:28–26:12 | A target/projection is drawn from the entry line beyond chart tops; the example is called a 3,000-point take. | Exact anchor, measurement, target level, whether it is fixed or discretionary, and exit/fill convention. |
| 28:23–29:58 | The speaker says it works on M2 and describes cycles at 20:00, midnight, 04:00, and 08:00, with a stop followed by a sell/reversal in the example. | Timezone/date anchor, whether these are fixed entry windows or checks, cycle/channel reset, and how the session handles an unfinished trade. |
| 31:47–32:07 | A stopped 0.01-lot trade is followed by 0.02, then 0.04 and 0.08; the speaker says volume doubles after each stop. | Caps, reset conditions, whether every stop qualifies, interaction with risk sizing, and behavior after a partial fill or other exit. |
| 33:31–33:43 | The channel formation is called four hours, and the speaker says not to change it. | Whether “four hours” means the H4 bar, a rolling formation window, or another interval; its start/end clock, candle boundaries, and missing-data behavior. |
| 34:22–34:43 | “Three takes per day” and a fixed 0.01 lot are mentioned as operating settings, which conflicts with the four windows described at 28:46–29:16. | Whether this is a separate cap/configuration or a contradiction; whether “takes” means entries, cycles, or targets; and the daily reset clock. |
| 37:09–43:20 | Dynamic sizing is described as using balance, stop size, and a risk percentage (examples include 0.50% and 0.25%); lot size changes with balance and stop distance. | Exact formula, treatment of open PnL, account currency, tick economics, rounding, minimum/maximum volume, and how doubling/reversal combines with this mode. |
| 45:44–46:35 | The speaker names dynamic lot sizing and channel size as central to the approach, and argues that smaller channels support faster recovery. | This is an explanatory claim, not a fully specified formula or measured risk bound. |
| 47:32–51:45 | The speaker discusses monthly goals around 3–8% and calls settings more or less aggressive. | These are discretionary targets/claims and do not define entry, exit, risk-cap, or stop rules. |
| 51:58–52:09 | The speaker says the name could instead be “H4 M2.” | This suggests H4 channel context with M2 execution but does not define the exact bars or timing; treat as a clue, not a confirmed specification. |

The speaker claims not to have seen six consecutive stop-outs in seven months, and states a failure probability first as “0.001” (30:15) and later as “0.001%” (32:10). Those statements are not accompanied by a calculation method or independently auditable trade ledger, data provenance, or account conditions; the units are inconsistent in the transcript. GOLD ENGINE does not encode them as probabilities or performance results.

## Strategy implementation gate

This inventory makes the demonstration easier to review but does not close the specification. An executable strategy still requires a primary-source, unambiguous definition for channel formation and exceptions, entry/exit triggers, stop and target formulas, timing/session clock, daily limits and resets, sizing interaction, and fill/cost assumptions. Until those are supplied and reviewed, the strategy callback remains caller-owned and no signals are generated from these transcript notes. Do not treat the stated points as ticks, pips, or a normalized price unit without instrument metadata.

## Component contract

`StopReversalSimulator` is a pure local state-transition component:

- Start with an explicit initial side and volume.
- On a simulated Stop Loss, optionally reverse side, optionally multiply volume, and propose the next simulated position.
- On Take Profit, reset to the original side and initial volume; do not automatically open another position.
- Enforce a maximum recovery level, maximum volume, and maximum cumulative loss.
- If a configured ceiling would be reached or exceeded, halt without proposing another position.
- If both options are disabled, a stop does not cause re-entry.

All monetary inputs are caller-supplied net P/L in account currency. The component does not estimate P/L, margin, broker volume steps, spread, slippage, commissions, swaps, or conversion rates. Those belong to the accounting/backtest layer and must use actual symbol metadata.

## Important separation

- This experiment is not wired into `FimatheAnalyzer`, `StrategyDecisionService`, `CosturadaEngine`, or any broker adapter.
- A stop-triggered reversal here is an experimental H1M1-style rule, not evidence that the opposite Fimathe setup is valid.
- Costurada remains independently Pending and its eligibility rules are unchanged.
- The existing risk configuration remains unchanged; this simulator requires its own explicit caps.
- No live order submission, modification, cancellation, or broker transaction capability is added.

## Validation still required

Closed-trade accounting, JSONL persistence, deterministic replay integration, and generic same-candle scenario comparison are implemented. Before interpreting performance, supply validated strategy callbacks and test on out-of-sample historical Forex data with actual bid/ask and symbol/account specifications for spread, commission, slippage, swap, gaps, margin, and volume constraints. Compare fixed lot, risk-based lot, reversal-only, martingale-only, and combined variants only when their rules and inputs are explicitly defined. Report drawdown and tail-loss behaviour, not just win rate or gross return. No profitability claim is made.

## Public web research

A review of publicly accessible material found the H1M1 PRO product page, which describes automatic execution in MetaTrader 5, says the product is for CENT accounts, and shows selected Copytrader Sniper history snapshots. The page also says results in a user's account can vary with lot size, settings, and broker execution. The public page does not disclose the exact channel, entry, stop, target, time-window, reset, or volume-escalation formulas, and selected screenshots are not a complete independently auditable trade ledger. See [the H1M1 PRO page](https://h1m1pro.com.br/).

The [MetaTrader 5 Strategy Tester documentation](https://www.metatrader5.com/en/terminal/help/algotrading/testing) describes real-tick testing, forward periods, and execution-delay simulation. It also cautions that pip-only profit calculation omits swap and commission and does not perform margin control; that mode is therefore only a rough preliminary estimate. These are testing capabilities, not evidence that the H1M1's own backtest used them.

The general risk of doubling after losses is not specific to this product. A peer-reviewed analysis of martingale systems explains how a high probability of small gains can coexist with large tail losses under finite stopping limits; its casino model is not a performance estimate for H1M1 or Forex. See [The martingale index: A measure of self-deception in betting and finance](https://www.cambridge.org/core/journals/judgment-and-decision-making/article/martingale-index-a-measure-of-self-deception-in-betting-and-finance/E7681FC6795B454F83EA76EEA4F53D73).


---

📡 daily picks: [https://194-242-56-10.sslip.io/m/gh](https://194-242-56-10.sslip.io/m/gh)
