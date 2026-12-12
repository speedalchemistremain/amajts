# Third-party PCM implementation comparison

**Research date:** 2026-12-08  
**Status:** secondary implementation review; not canonical Fimathe specification  
**Scope:** compare public third-party automation claims with the creator-source research queue  
**Safety:** documentation only; no runtime rules promoted.

## Executive result

A public third-party product page for **FimaBreak EA** describes three configurable channel-breakout robot modes: Standard, PCM and 2TF. Its PCM description says that after each take, stop, or cancelled pullback, it starts counting the channel again, enabling multiple operations in a day, one at a time.

Source: https://www.fimabreak.com/

This is evidence of how that product vendor describes its own implementation. It is **not** evidence that Marcelo Ferreira teaches the same state transitions, and it must not be used as a canonical Fimathe rule.

## Third-party claims captured

The public product page states, in summary:

- Standard mode: a new channel each day at a configured time, with channel-size, pullback and daily-result filters.
- PCM mode: after each take, stop or cancelled pullback, channel counting restarts immediately; multiple trades may occur during the day, one at a time.
- 2TF mode: a new channel for each candle of a primary timeframe, marked on a separate execution timeframe.
- The page describes breakout confirmation using C1 and includes take, stop, reversal and breakeven management among its features.

These statements are attributed to the third-party product page only. No creator endorsement, source code, independent validation, or equivalence with the creator's current PCM M5 rules was established.

## Comparison against GOLD ENGINE's evidence register

| Question | Third-party product claim | Creator-source status | GOLD ENGINE decision |
|---|---|---|---|
| Channel reset after take | PCM restarts channel counting | Not yet verified in primary lesson | Unresolved |
| Channel reset after stop | PCM restarts channel counting | Post-stop creator lessons identified, content not reviewed | Unresolved; stop alone never authorizes reversal |
| Channel reset after cancelled pullback | PCM restarts channel counting | No primary rule verified | Unresolved |
| Multiple operations per day | PCM allows multiple, one at a time | Creator material not yet verified for exact PCM M5 conditions | Unresolved |
| 2TF channel construction | Channel per primary timeframe candle | Distinct third-party mode; creator equivalence not established | Do not merge with PCM M5 |
| Take/stop/reversal/breakeven | Product lists these management features | Rules and ordering not verified in creator primary material | Do not implement from product page |

## Questions that require primary-source resolution

1. Does creator PCM restart the four-candle count after a take, a stop, a cancelled pullback, or only under specific conditions?
2. If a stop occurs, is a new channel simply formed, or is an independent opposite Fimathe setup required before any opposite-side trade?
3. Is there a cooldown, maximum number of attempts, session boundary, or daily stop condition?
4. Is the next channel built from four new closed M5 candles, and from which exact event/time?
5. Does a cancelled pullback mean the setup expires without a trade, or does it trigger a fresh channel?
6. How do these rules interact with Costurada, and which actions are separate concepts?

Until the creator's actual lesson, timestamped charts, and user's primary course material resolve these questions, each remains unresolved.

## Source-quality classification

- Creator's own videos/transcripts with timestamped chart evidence: required for canonical rule acceptance.
- Creator's public upload/catalogue metadata: useful to locate lessons, not enough to prove rules.
- Third-party EA product descriptions: evidence only of that vendor's claims and implementation.
- Third-party EA settings, code, or user reviews: cannot override creator material.
- User-supplied annotated charts/course material: can help validate and disambiguate, preserving version differences.

## GOLD ENGINE decision

- No runtime changes.
- Do not copy the FimaBreak PCM reset behavior into GOLD ENGINE.
- Fimathe remains fail-closed / NoTrade.
- Costurada remains Pending. A stop event alone never authorizes reversal.
- No automatic second attempt, reversal, martingale, grid recovery, or loss-based volume increase.
- MT5 remains read-only; all execution remains simulated.
- No profitability, accuracy, or win-rate claim is made.

## Source

- FimaBreak EA product page: https://www.fimabreak.com/ (third-party implementation description; not a creator primary source).


---

📡 Signals: [free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
