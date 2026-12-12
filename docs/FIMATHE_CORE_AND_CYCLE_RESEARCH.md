# Fimathe core, cycle theory and Costurada — source study

**Research date:** 2026-12-08  
**Status:** documentation-only evidence review; not an executable specification  
**Scope:** classic Fimathe 4.0 / CR-ZN, macro-to-micro analysis, Cycle Theory, PCM M5, management concepts and Costurada.  
**Safety:** research and deterministic simulation only. No live order path is permitted.

## Executive decision

The public material supports the existence of several related but distinct Fimathe concepts. It does **not** yet provide a complete, unambiguous, versioned rule set for GOLD ENGINE to execute.

Keep all strategy families fail-closed. In particular:
- Classic CR/ZN remains a concept model, not an automated channel/entry algorithm.
- Cycle Theory remains separate from CR 50%/100% expansions and from PCM M5.
- PCM M5 remains separate from Classic CR/ZN and CA/C1/C2.
- Surfada, subcycles and zero-to-zero are position-management topics; they must not create entries.
- Costurada remains a separate post-stop decision. A stop hit never triggers an automatic reversal.
- Any missing or ambiguous rule produces NoTrade.

## Evidence classes

| Class | Meaning | Permitted engineering use |
|---|---|---|
| A — creator primary source | Original video/channel or official creator publication | May establish exactly what the creator explicitly states; full mechanics still require transcript/chart review |
| B — creator transcript mirror | Transcript attributed to the creator but hosted by a third party | Discovery and provisional interpretation only; verify against original video |
| C — independent practitioner | Third-party demonstration or application | Comparative examples only; never canonical rule authority |
| D — third-party tool/vendor | MQL5 utility, EA, code repository or product description | Understand implementation differences; never treat as official methodology |
| E — catalogue/index metadata | Search index or video catalogue listing title/date | Establish topic existence only; not lesson content |

Confidence in a source's title/date is not confidence in an unreviewed rule.

## 1. Classic Fimathe 4.0 / CR / ZN

### Evidence found

A reposted/transcribed lesson titled *Mapeando Pontos de Negociação* attributed to the Fimathe 4.0 course describes:
- trend context using recent tops and bottoms;
- a Canal de Referência (CR) associated with support/resistance;
- channel boundaries selected using candle bodies, wicks, or a combination, depending on context and resulting width;
- 50% and 100% reference/expansion levels;
- a Zona Neutra (ZN) as a region where the example does not initiate a trade;
- stop placement around a technical reversal point;
- subcycle and stop-protection discussion;
- two distinct management styles in the lesson text: fixed target with zero-to-zero protection, versus progressive price management.

**Source class:** B (secondary repost/transcription, not the original course file).  
**Confidence:** medium for the topics and statements represented in the transcript; insufficient for universal executable conditions.

### What must remain unresolved

- Exact CR anchor-selection algorithm and candle set.
- Deterministic body/wick choice and tie-breaking.
- ZN geometry, distance and exact relation to CR for every trend state.
- Exact meanings and conditions for 50% and 100% levels in each setup family.
- Full entry sequence and whether a pullback is mandatory in each case.
- Exact technical stop and all invalidation conditions.
- Whether the two management modes are mutually exclusive in all versions and their exact activation conditions.

Do not turn examples into global constants. In particular, do not hardcode a fixed number of points for CR width, ZN distance, stop distance or expansion size.

## 2. Macro-to-micro and timeframe context

The creator's official Telegram channel includes a public statement preferring macro-to-micro analysis and describing higher timeframes as less noisy. The post gives examples of common timeframe roles (M1/M5 for scalping; M15/M30 for day trading; H1/H4/D1 for swing; W1/MN for macro context) and describes an analysis flow often moving from weekly context toward M15.

**Source class:** A (official creator Telegram publication).  
**Confidence:** high that this is a published preference/example; not a mandatory strategy rule.

Engineering implications:
- Do not hardcode W1-to-M15 as the only valid timeframe mapping.
- Do not automatically resample one timeframe into another without explicit candle-boundary/timezone rules.
- Record timeframe, source series, timezone and candle close time in audit data.
- A higher-timeframe context may be represented as context only; it cannot bypass the pending entry rules.
- Never mix timeframes from different setup families unless the creator explicitly connects them.

## 3. Cycle Theory is a separate family

A transcript of a creator lesson about Cycle Theory describes a weekly opening channel, a first cycle after a breakout, and subsequent cycles projected using earlier cycles. It discusses the second cycle as a possible turning region and treats the opening channel and sequential cycles as a weekly framework.

**Source class:** B (third-party transcript mirror attributed to the creator).  
**Confidence:** medium for the broad concepts; low for precise projection formulas and entry conditions.

This is not enough to equate:
- Cycle 1 / Cycle 2 with CR 50% / 100%;
- weekly opening channel with PCM M5's four-candle construction;
- a projected cycle touch with an entry trigger;
- a cycle boundary with a Costurada trigger.

Keep Cycle Theory behind its own strategy-family identifier, configuration and audit trail. Its projection math and all entry/exit conditions remain pending until checked against the original video and chart examples.

## 4. PCM M5 and XAUUSD

The creator has an official video titled *FIMATHE PCM M5 | FOREX | FIMATHE* (2026-01-08). The video description lists XAU/USD among the Forex markets discussed by the channel. The title and description establish that PCM M5 is a creator topic and that XAU/USD is part of the creator's broader market coverage. They do not prove that the specific lesson demonstrates XAUUSD or disclose the full setup.

An independent practitioner has a video explicitly titled *Aplicando PCM Fimathe do zero no M5 no XAUUSD* (2026-07-01); its description mentions Hantec. This is a relevant comparison example, not canonical rule authority.

The creator's public catalogue also lists focused M5 topics about minimum channel size and the time to mark four candles. Catalogue metadata establishes the existence of those questions, not their answers.

**Sources:** A for creator video identity/description; C for independent XAUUSD example; E for catalogue-only titles.  
**Decision:** keep PCM M5 research-only. The candle selection, anchoring time, timezone, channel validity, entry, stop, target, expiry and exceptions are all unresolved until the actual lessons and charts are reviewed.

## 5. Surfada, subcycles and zero-to-zero

The creator's public channel includes separate lessons and examples about Surfada, stop placement and the mathematics/trade-off of zero-to-zero. The secondary Fimathe 4.0 lesson transcription also discusses subcycles and progressive stop protection.

This establishes that position management is a meaningful research area, but it does not establish a universal stop-movement schedule.

Rules still pending:
- when a subcycle is considered completed;
- whether a candle close is required;
- exact level or distance for moving a stop;
- when zero-to-zero becomes permitted;
- whether a stop may be moved more than once per level;
- how gaps, spread and slippage affect a simulated stop;
- which management policy belongs to which setup family.

Management policy must be selected explicitly and versioned. Do not mix a fixed-target/zero-to-zero mode with progressive price management unless the primary source explicitly specifies that combination. Stop management cannot create a fresh entry.

## 6. Costurada

The creator's official channel contains a dedicated video *Costurada: What is it and how to apply?* (2024-09-05), another lesson titled *Costurada | Forex Scalper Fimathe*, and an official Telegram announcement for a lesson about the decision process after a stop.

**Source class:** A for existence/title/date of the creator's own lessons and official announcement.  
**Confidence:** high that Costurada is a distinct subject and involves a post-stop decision; insufficient for its complete operational sequence.

Do not infer the following from a title:
- that every stop should be reversed;
- that the opposite side is automatically valid;
- the number of confirming candles;
- the exact ZN breakout geometry;
- setup expiry or second-stop handling;
- maximum consecutive Costuradas.

Current safety gates remain mandatory: a stop event is only an event; an independently approved opposite Fimathe setup is required; the closed candle and ZN breakout checks remain separate; independent pre-trade risk approval is required; pending rules force NoTrade. No martingale, recovery grid, volume escalation or automatic reversal.

## 7. Third-party sources — comparison only

A public educational GitHub repository describes itself as a simulation engine and explicitly labels parts of its PCM and cycle logic provisional. It is useful as an example of documenting assumptions and preferring WAIT when evidence is incomplete, but it is not the creator's rule authority and its code must not be copied as canonical.

MQL5 product descriptions also expose competing interpretations of four-candle ranges, ZN, C1/C2, breakout confirmation and stop/target handling. They are vendor-authored product descriptions. They may help build a list of questions for source review, but cannot resolve those questions.

## 8. Rule-to-code status

| Topic | What can be represented now | What must remain disabled |
|---|---|---|
| Classic CR/ZN | Typed concepts, audit metadata, no-trade ZN gate where explicitly supplied | Automatic CR anchors, ZN geometry, full entries |
| Macro context | Timeframe labels and explicit context snapshots | Automatic timeframe selection or signal bypass |
| Cycle Theory | Separate family identifier and research fixtures | Cycle projection triggers, entries and exits |
| PCM M5 | Separate family identifier, candle/time metadata and pending reason | Four-candle selection, channel threshold, entries, stop/target |
| CA/C1/C2 | Separate names in research matrix only | Any assumed equivalence with cycles or CR levels |
| Surfada/subcycles | Management-policy boundary | Stop progression and activation rules |
| Zero-to-zero | Explicit management mode placeholder | Automatic break-even movement |
| Costurada | Stop event audit and fail-closed eligibility boundary | Automatic reversal, expiry, second-stop policy |

## 9. Required next validation package

Before implementing any one family:
1. Obtain the original creator lesson or a user-provided original course excerpt.
2. Capture complete chart examples, including rejected/no-trade cases and losing cases.
3. Record video timestamp, instrument, broker/feed (only if stated), timeframe, timezone and candle boundaries.
4. Write a versioned rule specification with source citation for every mandatory condition.
5. Separate explicit creator statements from visual inference and presenter discretion.
6. Build deterministic OHLC fixtures with expected decisions derived only from validated rules.
7. Replay historical candles without look-ahead; preserve spread, slippage, commissions and conservative exit assumptions.
8. Keep the system simulation-only and audit every decision.

## Bibliography and source register

- Creator, *FIMATHE PCM M5 | FOREX | FIMATHE* (2026-01-08): https://www.youtube.com/watch?v=l-nScfFSmQo
- Creator, *Costurada: What is it and how to apply?* (2024-09-05): https://www.youtube.com/watch?v=33cbXpqv-k8
- Creator, *Costurada | Forex Scalper Fimathe*: https://www.youtube.com/watch?v=rP_CF9bJ1ZU
- Creator, *Os Segredos da Costurada no Day Trade*: https://youtu.be/hF2nrtVK68o
- Independent XAUUSD PCM M5 example (2026-07-01): https://www.youtube.com/watch?v=HCbGR9kORrg
- Creator channel catalogue: https://open.subsub.io/channels/marceloferreirafimathe/view/content
- Creator official Telegram channel: https://t.me/s/marceloferreirafx?after=2264
- Secondary transcript, Fimathe 4.0 lesson *Mapeando Pontos de Negociação*: https://pdfcoffee.com/fimathe-marcelo-ferreira-aula-03-mapeando-pontos-de-negociaao-pdf-free.html
- Secondary transcript, *A Verdade por Trás da Estratégia dos Ciclos*: https://pickscribe.com/v/eovvSv62p9Q
- Third-party educational simulation repository: https://github.com/carllos43/fimathe-engine
- Third-party MQL5 cycle marker: https://www.mql5.com/pt/market/product/208316


---

📡 Signals: [free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
