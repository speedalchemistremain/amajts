# PCM M5 source comparison and evidence boundaries

**Research date:** 2026-12-08  
**Status:** source comparison; not an executable specification  
**Purpose:** distinguish creator material, independent XAUUSD applications, legacy CR/ZN lessons and third-party MT5 implementations.

## Executive conclusion

The research now identifies four different evidence classes:

1. **Creator's PCM M5 lesson:** Marcelo Ferreira published a video titled *FIMATHE PCM M5 | FOREX | FIMATHE* on 2026-01-08. Its description says the channel discusses XAU/USD among several Forex instruments. This is primary-source evidence that PCM M5 is a named creator topic and that XAU/USD is part of the creator's broader Forex coverage. The description does not expose the PCM rules or prove that the lesson's example is XAUUSD.
2. **Independent XAUUSD application:** Hugo Garcez published *Aplicando PCM Fimathe do zero no M5 no XAUUSD* on 2026-07-01. The description links Marcelo's channel and identifies Hantec as the broker used by the presenter. This is directly relevant as a practical third-party application to gold, but it is not the creator's own rulebook and no complete transcript/chart extraction has been verified here.
3. **Creator's legacy reference-channel lesson:** a transcript of *Nunca Mais Erre o Tamanho do Canal de Referência* discusses contextual channel selection, trend, support/resistance, and body-versus-wick placement. This is useful background for the broader Fimathe reference-channel concept, but it is not proof of PCM M5's four-candle construction or its minimum-channel rule.
4. **Third-party MT5 utilities/EAs:** MQL5 listings describe their own four-candle, Neutral Zone, C1/C2, breakout, stop and target algorithms. These are implementation claims made by their authors, not canonical Fimathe specifications. They must not be copied into GOLD ENGINE as official rules.

**Engineering decision:** no PCM M5 logic is promoted to executable strategy. FimatheAnalyzer remains fail-closed (NoTrade) until primary creator rules and chart examples are fully extracted and independently testable.

## Source register

| ID | Source | Evidence class | Verified facts | Not established |
|---|---|---|---|---|
| S1 | [FIMATHE PCM M5 | FOREX | FIMATHE](https://www.youtube.com/watch?v=l-nScfFSmQo) — Marcelo Ferreira, 2026-01-08 | Primary creator source | Creator identity, video title/date, PCM M5 is explicitly the subject; channel description lists XAU/USD among Forex markets discussed | Full rule sequence, whether this specific lesson trades XAUUSD, candle selection, channel construction, entry/SL/TP |
| S2 | [Aplicando PCM Fimathe do zero no M5 no XAUUSD | Forex](https://www.youtube.com/watch?v=HCbGR9kORrg) — Hugo Garcez, 2026-07-01 | Independent practitioner application | Title explicitly identifies PCM, M5 and XAUUSD; description links Marcelo's channel and mentions Hantec | Whether each rule is creator-approved, exact candle/time/channel/entry/exit mechanics, performance or generality |
| S3 | [QUAL O TAMANHO MÍNIMO DO CANAL NO M5?](https://www.youtube.com/watch?v=67dvEFrRrqQ) — Marcelo Ferreira | Primary creator source; short video | Creator catalogue lists the video and title | The threshold, whether fixed/contextual, units, exceptions, and relationship to PCM M5 |
| S4 | [QUAL É O MELHOR HORÁRIO PARA MARCAR AS 4 VELAS NO M5?](https://www.youtube.com/watch?v=pQJrWgBtfTM) — Marcelo Ferreira | Primary creator source; short video | Creator catalogue lists the video and title; the title explicitly raises a four-candle marking-time question | Exact timezone/session, selected candle open/close convention, DST handling, whether it applies to all PCM variants |
| S5 | [NUNCA MAIS ERRE O TAMANHO DO CANAL DE REFERÊNCIA](https://pickscribe.com/v/oy96SQ_L_wY) — transcript attributed to Marcelo Ferreira | Creator lesson transcript mirrored by a third-party transcript service | Transcript discusses trend context, finding a support/resistance pair, channel width relative to price, and body/wick choice | It does not define PCM M5 or prove the four-candle cycle algorithm |
| S6 | [Marcador de ciclos fimathe pcm](https://www.mql5.com/en/market/product/208316) — MQL5 Market, published 2026-11-15 | Third-party MT5 utility | Author describes a manually positioned cycle boundary, preceding four-candle range, a Neutral Zone derived from prior closes, C1/C2 projections, and close-breakout display | Creator authorship/approval, equivalence to PCM M5, correctness of the formulas, applicability to XAUUSD or Hantec |
| S7 | [Fimathe PCM Pro EA](https://www.mql5.com/es/market/product/198352) — MQL5 Market listing (now unavailable) | Third-party commercial EA listing | Search-indexed listing described XAUUSD, M1/M3/M5/M15, wick/body channel options, candle-close execution and configurable buffers | Source authorization, creator endorsement, actual source code, correctness, current availability or equivalence to official PCM |
| S8 | [Creator channel catalogue](https://open.subsub.io/channels/marceloferreirafimathe/view/content) | Secondary catalogue of creator uploads | Lists the creator's M5 channel-size, four-candle timing, Surfada, Stop and zero-to-zero videos | Full content of those videos; a catalogue title is not a rule |

## What the creator's channel-size transcript actually contributes

The transcript for S5 supports only a **legacy reference-channel background note**:

- The speaker rejects one fixed point count as a universal channel size.
- Channel selection is contextual to the price structure and the relevant trend.
- The example describes finding a meaningful support/resistance pair.
- The transcript discusses using candle bodies or wicks depending on the resulting channel width.
- The speaker warns against channels that are too narrow or too wide.

This is not a PCM M5 rule. Do not copy these concepts into the PCM M5 engine as exact calculations, thresholds, or automated selection logic without the PCM-specific primary lesson confirming that they apply.

## Why third-party MQL5 descriptions are not canonical

The S6 utility's author describes one specific implementation: four candles immediately preceding a user-positioned boundary, range high/low, a directional Neutral Zone derived from prior candle closes, C1/C2 projection boxes and a close-breakout display. These details are useful to create a comparison checklist, but they describe that utility's code/design.

The S7 listing describes a different commercial implementation and is now unavailable. The indexed description mentions configurable candle-source options and execution at the next candle, but that is still the seller's claim. Similar product names do not prove that S6 and S7 implement the same algorithm, nor that either matches Marcelo's official PCM.

Therefore:
- Never cite an MQL5 product description as the source of a Fimathe rule.
- Never assume a four-candle algorithm from a third-party indicator is the creator's intended PCM construction.
- Never copy C1/C2 formulas, neutral-zone geometry, buffer percentages, or execution timing from these products into strategy code without primary creator confirmation.
- Keep screenshots and source versions as evidence only, not as implementation instructions.

## Evidence confidence and permissible conclusions

| Question | Current conclusion | Confidence |
|---|---|---|
| Does the creator have a PCM M5 lesson? | Yes; official channel video title/date are identified | High |
| Is XAUUSD within the creator's broader Forex coverage? | Yes, the creator video description lists XAU/USD | High |
| Is there a third-party PCM M5 lesson specifically on XAUUSD and Hantec? | Yes, Hugo Garcez's video metadata/description says so | High for title/description only |
| Are four M5 candles relevant to a creator discussion? | Yes; creator has a dedicated video title about marking four candles | High for topic, not mechanics |
| Is the exact four-candle selection known? | No | Unresolved |
| Is there a universal numeric minimum channel size for PCM M5? | Not established | Unresolved |
| Are third-party MQL5 formulas official? | No evidence of creator authorship/approval | Not established; exclude |
| Can PCM M5 be coded now? | No; primary rule sequence and chart examples are incomplete | No |

## Required next source-review work

### Primary creator videos
For S1, S3 and S4, obtain the full spoken content and chart sequence. Record timestamps and distinguish what is explicitly stated from what is inferred visually. The short videos S3/S4 may answer only one narrow question each; do not infer the full setup from them.

### Independent XAUUSD application
Review S2 frame-by-frame as a comparative example:
- Capture every visible M5 candle used in the setup.
- Record chart timezone and broker feed only if visibly stated.
- Identify any four-candle window and how it is anchored.
- Record channel high/low, wick/body selection, neutral zone, breakout confirmation, entry, stop, target and management.
- Mark every statement as presenter interpretation unless directly attributable to the creator.
- Do not turn one example into a universal rule.

### Cross-check
Compare S2's observed steps with S1/S3/S4. Any disagreement remains unresolved. Prefer the creator's explicit statement over a third-party interpretation, but do not fill gaps where the creator material is silent.

### Test fixtures
Once source rules are verified, create synthetic candle fixtures for:
- valid bullish and bearish setup;
- incomplete four-candle window;
- invalid/missing candles;
- channel too small and too large;
- wick/body ambiguity;
- breakout by wick only versus candle close;
- late breakout outside the valid window;
- spread/slippage/gap effects in simulation;
- no-trade session.

The exact expected outcomes must come from validated rules, not from assumptions in this list.

## Implementation guardrails

- PCM M5, Classic CR/ZN, Cycle Theory, CA/C1/C2 and Costurada remain separate strategy families unless a primary source explicitly joins them.
- No indicator or third-party EA may generate entries.
- No automatic reversal after a stop. A Costurada decision must be independently approved and pass its own rules and risk gate.
- No hardcoded XAUUSD point/pip, contract, tick-value or session assumptions.
- Keep the MT5 adapter read-only and the executor simulation-only.
- Until the source-review acceptance criteria are met, PCM M5 returns NoTrade.

## Bibliography

- S1 — https://www.youtube.com/watch?v=l-nScfFSmQo
- S2 — https://www.youtube.com/watch?v=HCbGR9kORrg
- S3 — https://www.youtube.com/watch?v=67dvEFrRrqQ
- S4 — https://www.youtube.com/watch?v=pQJrWgBtfTM
- S5 — https://pickscribe.com/v/oy96SQ_L_wY
- S6 — https://www.mql5.com/en/market/product/208316
- S7 — https://www.mql5.com/es/market/product/198352
- S8 — https://open.subsub.io/channels/marceloferreirafimathe/view/content
