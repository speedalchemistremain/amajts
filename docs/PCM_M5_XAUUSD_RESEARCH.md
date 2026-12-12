# PCM M5 and XAUUSD rule study

**Research date:** 2026-12-08  
**Status:** preliminary source study; not an executable specification  
**Target instrument:** XAUUSD on Hantec Markets / MT5  
**Safety:** research and simulation only; no live orders or signals are enabled.

## Executive finding

There is enough public evidence to treat **PCM M5 as a distinct Fimathe setup family worth researching for XAUUSD**, but not enough verified rule detail to implement it. The creator's channel includes a dedicated video titled *Fimathe PCM no M5* and a later short-form sequence discussing the minimum M5 channel size and the time to mark four M5 candles. The creator's video description also explicitly lists XAU/USD among the markets covered by the channel.

Those facts establish relevance and research priority, not the setup's complete mechanics. In particular, they do not establish the four-candle start time, channel construction, minimum width, entry trigger, invalidation, stop, target, or exceptions.

**Decision:** keep FimatheAnalyzer fail-closed (NoTrade) and do not implement PCM M5 entry or management logic from titles, third-party summaries, or incomplete transcripts.

## Evidence register

| Evidence | Source and what it establishes | Confidence | Permitted use |
|---|---|---|---|
| Creator video: *FIMATHE PCM M5 \| FOREX \| FIMATHE* | [Official creator video](https://www.youtube.com/watch?v=l-nScfFSmQo). The page identifies Marcelo Ferreira - Fimathe as the creator, gives a publication date of 2026-01-08, and describes the channel's Forex material, including XAU/USD. | High for video identity and stated subject; low for unreviewed mechanics | Establish PCM M5 as a named subject and locate the original lesson for full review |
| Creator short: *QUAL O TAMANHO MÍNIMO DO CANAL NO M5?* | [Creator video](https://www.youtube.com/watch?v=67dvEFrRrqQ). The creator-channel catalogue lists this title in the December 2026 sequence. | High for title/topic; no verified rule extraction | Research the meaning of minimum size; do not infer a numeric threshold |
| Creator short: *QUAL É O MELHOR HORÁRIO PARA MARCAR AS 4 VELAS NO M5?* | [Creator video](https://www.youtube.com/watch?v=pQJrWgBtfTM). The title explicitly references marking four M5 candles. | High for title/topic; no verified rule extraction | Investigate candle selection and timezone; do not hardcode a session time |
| Creator video: *Fimathe Checkpoint de Novembro* | [Creator video](https://www.youtube.com/watch?v=FSe1TtzJudI). A creator-channel catalogue lists a November checkpoint lesson. | High for video identity/topic; individual chart rules not extracted | Collect examples and label each by setup family before considering it rule evidence |
| Creator video: *Surfei 2 níveis e meio nesse trade* | [Creator video](https://www.youtube.com/watch?v=IHQ1mteN3IQ). The title identifies a trade example involving two and a half levels. | High for title/topic; low for generalization | Review as a management example only; do not infer a universal stop progression |
| Creator lesson: *A Matemática do Zero a Zero* | [Creator video](https://www.youtube.com/watch?v=dAN44xrRFr4). The title frames a trade-off between protecting a position and allowing it to continue. | High for title/topic; mechanics not extracted | Research as a separate position-management policy, not an entry signal |
| Third-party document: *Estratégia do Robô Fimathe MQL5* | [Scribd repost](https://www.scribd.com/document/909685988/Robo-Fimathe) describes CA/C1/C2, triggers and automatic opposite-side orders after stops. | Low; not a verified creator specification | Excluded from rule implementation; useful only as an example of why secondary robot descriptions must not be trusted as canonical |

## What is currently supported

1. PCM M5 is a named Fimathe subject with an official creator lesson.
2. The creator separately addresses M5 channel minimum size and the time for marking four candles. This suggests these are material configuration questions for the M5 family, but the titles alone do not answer them.
3. XAU/USD is explicitly listed in the creator's general Forex-market description. This does **not** prove that every PCM M5 example or rule was designed for XAUUSD.
4. The creator also publishes separate content about CA/C1/C2, Surfada, stop placement and zero-to-zero management. These subjects must remain separate until a primary source explicitly connects them.
5. The public catalogue and titles are discovery evidence, not a substitute for reviewing the full lesson, chart, candle sequence and spoken qualifications.

## Open questions — block implementation until resolved

### A. Four-candle construction
- Which four candles are selected: fixed clock interval, session open, broker-day boundary, or a contextual selection?
- Are candles identified by open time or close time?
- Which timezone is authoritative: creator chart, broker server, UTC, or local session time?
- What happens on weekends, holidays, daylight-saving transitions, missing candles, and shortened sessions?
- Are all four candles required to be closed before the range is finalized?
- Are wicks, bodies, or a specific combination used for each boundary?

### B. Channel validity and minimum size
- Is the minimum size a fixed number of points, a volatility-relative threshold, or a contextual visual filter?
- Is there also a maximum size or a rule for oversized channels?
- Is size measured from high-to-low wick extremes, body extremes, or another pair of anchors?
- Does the rule change by instrument, broker quote precision, spread, or volatility?
- What is the explicit action when the channel is too small or too large: wait, rebuild, use another setup, or NoTrade?

### C. Setup and entry
- What exact event completes the PCM setup?
- Does the trigger require a candle close, a level touch, a breakout retest, or another event?
- Is there a permitted entry window or expiry?
- What invalidates the setup before entry?
- Are continuation and reversal variants both part of PCM M5, or do they belong to separate families?
- Which chart timeframe supplies context, and which timeframe supplies execution?

### D. Stop, target and position management
- What is the technical invalidation level for each entry type?
- Is stop distance fixed by structure or by a channel/level projection?
- How are spread, slippage and gaps handled?
- What target is used, and are partial exits permitted?
- Does Surfada belong to PCM M5 or to another setup family?
- Under exactly what conditions is zero-to-zero protection allowed?
- Does a stop ever lead to a separate Costurada evaluation? It must never cause an automatic reversal.

### E. XAUUSD transfer and broker specifics
- Which creator examples explicitly use XAUUSD with PCM M5?
- Are the same marking rules used across Forex pairs and gold?
- Which symbol specification is returned by the connected broker: tick size, tick value, contract size, volume step, minimum/maximum volume, stop level and trading sessions?
- How are broker server time and daylight-saving changes mapped to the creator's marking convention?

## Required chart-review protocol

For every source example, record:

1. Original creator video URL and timestamp range.
2. Instrument, broker/feed if visible, chart timeframe and timezone if stated.
3. Screenshot or chart reference showing the entire setup from pre-marking through exit/invalidation.
4. The four selected candles, each open/close timestamp, high, low, open and close.
5. Channel anchors and computed width, with wick/body treatment explicitly labelled.
6. Setup completion event and the first valid entry point, if any.
7. Stop, target, invalidation and management actions in chronological order.
8. Spoken exceptions, discretionary context and any uncertainty.
9. Whether the example is PCM M5, Classic CR/ZN, CA/C1/C2, Cycle Theory, Costurada, or management-only.
10. Independent reviewer confidence and unresolved questions.

Do not turn a single discretionary example into a universal rule. Seek multiple examples including valid setups, rejected setups, failed breakouts, no-trade conditions and sessions with no setup.

## Proposed acceptance criteria for a future PCM M5 specification

A future implementation proposal must not proceed until all of the following are satisfied:

- Every mandatory rule has a primary creator source and a precise timestamp or chart reference.
- The four-candle selection and timezone convention are deterministic.
- Channel anchors and minimum/maximum validity are fully defined without instrument-specific hardcoding.
- Entry, invalidation, stop and target rules are independently testable.
- Ambiguous cases have explicit fail-closed outcomes.
- The same rule sequence can be reproduced from historical candles without look-ahead.
- At least several independent chart examples are represented as deterministic fixtures, including no-trade and losing examples.
- Strategy family and version are recorded in every decision audit.
- Risk controls, conservative fills and simulation-only execution remain mandatory.

## Engineering guardrails

- Do not merge PCM M5 with Classic CR/ZN or CA/C1/C2 by naming similarity.
- Do not use the third-party MQL5 document as a canonical specification. Its described automatic reverse-after-stop behavior is not adopted.
- A stop loss alone never creates a reverse entry. Costurada remains a separate, independently approved decision with its own validated rules and risk gate.
- No indicators may create entries.
- No XAUUSD point, pip, contract-size or session constants may be hardcoded. Use validated broker symbol metadata and explicit configuration.
- Until acceptance criteria are met, PCM M5 remains research-only and returns NoTrade.

## Source discovery references

- [Official creator video — Fimathe PCM M5](https://www.youtube.com/watch?v=l-nScfFSmQo)
- [Creator channel catalogue](https://open.subsub.io/channels/marceloferreirafimathe/view/content)
- [Creator channel statistics and recent-video list](https://www.speakrj.com/audit/report/UCwk7RuafgXHRqSmS3qO8qQQ/youtube/media-stats)
- [Creator video search — PCM M5](https://www.youtube.com/results?search_query=MARCELO+FERREIRA+FIMATHE+PCM+M5)
- [Creator video search — CA/C1/C2](https://www.youtube.com/results?search_query=MARCELO+FERREIRA+NOVO+SETUP+CA+C1+C2+FULL)


---

📡 daily picks: [https://194-242-56-10.sslip.io/m/gh](https://194-242-56-10.sslip.io/m/gh)
