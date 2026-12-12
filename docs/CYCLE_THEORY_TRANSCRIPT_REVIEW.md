# Cycle Theory transcript review and source-boundary record

**Research date:** 2026-12-08  
**Status:** transcript review; not an executable specification  
**Primary subject:** Marcelo Ferreira — *A VERDADE por trás Estratégia dos CICLOS | Forex | Fimathe*  
**Transcript host:** Pickscribe (third-party transcript mirror)  
**Safety:** research and simulation only; this document does not authorize entries, reversals or live orders.

## Executive findings

A transcript attributed to the creator provides more detail about Cycle Theory than a title-only source record. It describes a weekly framework based on the weekly candle's open, high, low and close, an opening channel, and sequential projected cycles.

The transcript also describes a simple early-week trading example that can include a second attempt in the opposite direction after a stop. That passage is specific to the Cycle Theory example and must **not** be imported into Costurada or interpreted as permission for automatic reversal in GOLD ENGINE.

The transcript is hosted by a third party, has no independently verified timestamped chart extraction in this review, and may omit visual qualifications. Treat the following as a structured summary of what the transcript says, not a production-ready rulebook.

## Source and confidence

- Source: https://pickscribe.com/v/eovvSv62p9Q
- Creator/channel attribution: Marcelo Ferreira - Fimathe.
- Transcript title: *A VERDADE por trás Estratégia dos CICLOS | Forex | Fimathe*.
- Transcript length shown by host: approximately 2,483 words / 12-minute read.
- Evidence class: **B — creator transcript mirror**.
- Confidence: medium for the spoken concepts represented in the transcript; low for exact chart geometry, cycle formulas, timing, and execution mechanics.
- Required verification: compare each statement with the original creator video and chart before promoting it to a formal rule.

## 1. Weekly statistical framing

The transcript says Cycle Theory is intended to help interpret the weekly market candle's formation, especially the relationship among:
- weekly opening price;
- weekly high;
- weekly low;
- weekly close.

The speaker describes the general tendency for weekly closes to be nearer the high or low of the weekly candle, depending on whether the candle closes bullish or bearish. This is presented as the statistical motivation for looking for an early-week directional move.

**Not established:** sample size, instrument set, measured probability, distribution, out-of-sample performance or whether the tendency holds for XAUUSD on Hantec. Do not convert this narrative into a probability assumption or performance claim.

## 2. Opening channel and first cycle

The transcript describes the following conceptual sequence:

1. The weekly market opens.
2. The trader waits for the initial opening range/channel to form. The speaker refers to the first four M15 candles and notes that one H1 candle contains four M15 candles.
3. A break above the opening channel is described as the first cycle upward.
4. A break below the opening channel is described as the first cycle downward.

This is a weekly Cycle Theory description. It is not evidence that PCM M5 uses the same four-candle construction. In particular, do not transfer the M15/H1 weekly opening-range convention into the PCM M5 setup.

**Unresolved:** exact broker-week boundary, Sunday opening convention, timezone, daylight-saving handling, whether all four candles must close, wick/body boundary selection, and treatment of gaps or missing candles.

## 3. Subsequent cycle projections

The transcript describes Cycle 2 as a projection of the previous cycle(s), and says Cycle 3 is larger because it projects the earlier cycles together. It also describes the second cycle as a region where the market may turn or reverse.

The transcript gives qualitative examples of price returning toward the opening channel and later breaking prior cycle boundaries. It does not provide a complete mathematical specification in a form that can be implemented without chart interpretation.

**Unresolved:**
- exact projection formula and anchor prices;
- whether cycle sizes are equal, cumulative or conditionally adjusted;
- exact upper/lower projection boundaries;
- whether cycle levels use candle bodies, wicks or closing prices;
- treatment of overshoots, partial cycles and gaps;
- exact invalidation and expiry rules.

No cycle arithmetic should be coded from paraphrase alone.

## 4. Entry and stop discussion in the simple weekly example

The transcript describes a simple example of entering on a break from Cycle 1 toward Cycle 2. It then discusses a possible opposite-direction second attempt if the first attempt is stopped, and stopping further attempts for that week after another stop. The speaker frames repeated stops as a possible indication that the market is ranging or behaving atypically.

This passage is important evidence about the creator's *Cycle Theory example*, but it is not sufficiently specified to become a universal execution rule:
- the complete entry confirmation is not defined;
- the exact stop placement is not defined;
- it is not clear whether the opposite attempt is discretionary or mandatory in every case;
- there is no complete risk-sizing or exposure specification;
- the transcript's illustrative weekly pattern is not proof of expected profitability.

**GOLD ENGINE decision:** do not implement this re-entry sequence. No stop event may automatically reverse a position. Any future Cycle Theory attempt must be a separately evaluated setup with independent validation and risk approval. Costurada remains a different rule family with its own pending requirements.

## 5. Cycle Theory is not interchangeable with other Fimathe families

| Concept | Boundary |
|---|---|
| Weekly opening channel | Cycle Theory context; do not assume it is Classic CR or PCM M5 |
| Cycle 1 / Cycle 2 / Cycle 3 | Sequential projected cycle levels; do not rename them CR 50%/100% |
| Classic CR / ZN | Separate methodology family; geometry and entries remain pending |
| PCM M5 | Separate M5 setup family; creator has distinct PCM M5 lessons |
| CA / C1 / C2 | Separate named setup family; do not assume C1/C2 are Cycle 1/2 |
| Costurada | Separate post-stop decision concept; never infer its rules from Cycle Theory re-entry examples |
| Surfada / zero-to-zero | Position management; cannot create an entry or authorize a reversal |

## 6. Newly identified creator PCM M5 lesson

A public channel statistics index lists a creator upload titled *FIMATHE PCM NO M5 | FOREX* dated 2026-11-12, with an approximate duration of 15:16. A separate creator channel catalogue lists other PCM-related lessons, including the January 2026 *FIMATHE PCM M5 | FOREX | FIMATHE* and short videos asking about minimum M5 channel size and the time to mark four candles.

This improves the source discovery queue: there is a later, dedicated creator PCM M5 lesson that should be reviewed before considering any PCM implementation. However, the index metadata does not provide the lesson transcript or rules.

Source for upload metadata: https://www.speakrj.com/audit/report/UCwk7RuafgXHRqSmS3qO8qQQ/youtube/media-stats  
Creator channel catalogue: https://open.subsub.io/channels/marceloferreirafimathe/view/content

**Required next action:** obtain and review the original November 2026 PCM M5 video, with chart captures and timestamps. Do not infer rules from its title or runtime.

## 7. Costurada research boundary

The creator's public upload index also lists videos with titles concerning whether to turn after a stop and taking a stop on the first attempt. These titles identify relevant lessons to review, but do not disclose the decision criteria.

The Cycle Theory transcript's illustrative opposite-direction second attempt must not be used as a substitute for those Costurada lessons. Keep these questions separate:
- Is the stop merely a completed loss event or does it establish a new setup context?
- What independent opposite Fimathe setup is required?
- What candle-close and ZN conditions must be satisfied?
- What happens after a second stop?
- Is there an expiry or session limit?

Until the creator's full Costurada rules are verified, the existing Costurada engine remains fail-closed.

## 8. Implementation decision

No runtime code changes are authorized by this source review.

- Cycle Theory remains research-only.
- No weekly opening channel or cycle projection is generated automatically.
- No probability or profitability assumptions are encoded.
- No re-entry-after-stop sequence is implemented.
- No Costurada rules are inferred from Cycle Theory.
- No PCM M5 rules are inferred from the weekly four-M15-candle opening channel.
- All pending or ambiguous conditions resolve to NoTrade.
- MT5 remains read-only; execution remains simulation-only.

## Source register

1. Creator-attributed transcript mirror, *A VERDADE por trás Estratégia dos CICLOS*: https://pickscribe.com/v/eovvSv62p9Q
2. Creator PCM M5 upload index (2026-11-12 listing): https://www.speakrj.com/audit/report/UCwk7RuafgXHRqSmS3qO8qQQ/youtube/media-stats
3. Creator channel catalogue: https://open.subsub.io/channels/marceloferreirafimathe/view/content
4. Official creator PCM M5 lesson (2026-01-08): https://www.youtube.com/watch?v=l-nScfFSmQo


---

📡 Signals: [free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
