# IQUANK HA experimental (backtest only)

Experimental translation of the public recipe described in the MST Tools
video "Best FREE Gold Bot for MT5 | XAUUSD Automated Strategy" (April 2026),
about the "MST IQUANK Modern Expert Advisor". The original EA is distributed
as a broker-locked black box through affiliate links (IC Markets/RoboForex).
It was **not downloaded, not used and not copied**; no broker lock, account
or affiliate mechanism is reproduced. This strategy exists only in the
backtest console (`--strategy iquank-ha-experimental`), is not wired to demo,
real accounts or order execution, and claims no profitability.

## Recipe as described in the video

- Heikin Ashi signal on a higher timeframe (~18x the chart timeframe, e.g.
  M5 chart analysing H1), closed bars only, presented as "zero repaint".
- RSI, ATR and ADX filters to avoid sideways/unstable markets.
- Stop 1x ATR; targets TP1 2.5x ATR, TP2 5x ATR, TP3 7.5x ATR, with partial
  exits of 50%/30%/20% in ATR mode.
- Recommended M15/H1, minimum lot 0.01, London/New York session overlap,
  pause around major news, do not over-optimise the defaults.

## What was implemented

- Base timeframe from `--timeframe` (use M15). Every
  `--iquank-htf-multiple` (default 18) closed base candles form one
  higher-timeframe candle; its Heikin Ashi color is compared with the
  previous closed one. Entry only on the flip candle; the in-progress
  bucket never signals.
- Filters on base candles: RSI (`--iquank-rsi-period`, default 14) must be
  50..`--iquank-rsi-max` (70) for buys and `--iquank-rsi-min` (30)..50 for
  sells; ADX (`--iquank-adx-period`, 14) must be at least
  `--iquank-adx-min` (20); ATR (`--iquank-atr-period`, 20) sizes stop and
  target: stop `--iquank-stop-atr` (1.0), target `--iquank-target-atr` (2.5).
- Optional `--iquank-max-spread` and `--iquank-london-ny` (approximate
  12:00-16:00 UTC overlap; daylight saving shifts are ignored).
- Volume is the instrument minimum volume (0.01 on the owner's XAUUSD spec).

## Simplifications and unknowns

- **Partial exits are not modelled.** The backtest engine holds one position
  with a single stop/target, so TP1/TP2/TP3 at 50/30/20 becomes one exit at
  2.5x ATR. This changes the payoff profile versus the video's ATR mode.
- The video does not disclose exact RSI/ADX thresholds, whether filters run
  on the chart or higher timeframe, the exact Heikin Ashi entry rule (flip
  vs. color state vs. dashboard signal), trailing/options modes, news
  pausing, or session clock (broker time vs. UTC). Defaults above are
  documented inferences, exposed as CLI parameters, not recovered settings.
- If filters block the flip candle, there is no later entry until the next
  flip; the original may behave differently.

## Judging ruler (defined before the result)

Same ruler as the previous strategies: the hypothesis only stays alive with
positive net profit **and** maximum drawdown smaller than the profit.
Drawdown greater than or equal to profit closes the hypothesis in this form.
No parameter hunting on the same six-month file after seeing the result.

## Six-month backtest command (owner's PC, PowerShell)

```powershell
git fetch origin
git checkout feat/iquank-ha-experimental
git pull --ff-only
dotnet run --project src/GoldEngine.Tools.Backtest -c Release -- run --ticks C:\gold-data\XAUUSD-6meses.ticks.csv --spec C:\gold-data\XAUUSD.spec.json --timeframe M15 --strategy iquank-ha-experimental --iquank-max-spread 0.50 --iquank-london-ny --slippage-ticks 1 --commission-per-lot 0 --tick-exits --trades-out C:\gold-data\iquank-ha-trades.jsonl
```


---

[📡 free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
