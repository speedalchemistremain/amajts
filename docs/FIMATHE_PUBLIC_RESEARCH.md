# Fimathe public-source research register

**Research date:** 2026-12-08  
**Purpose:** evidence-based study of publicly accessible material by Marcelo Ferreira, primarily his verified YouTube channel and official Telegram channel.  
**Code status:** research only. This document does not authorize signal generation. FimatheAnalyzer remains fail-closed until a versioned rule set is reconciled and approved.

## Source hierarchy and limitations

1. **Primary public sources:** videos published by the verified MARCELO FERREIRA - FIMATHE YouTube channel; posts and video links on the creator's official Telegram channel.
2. **Primary-source transcripts:** transcript text made available by third-party transcript services for videos attributed to that channel. These are useful for discovery, but speech recognition can corrupt trading terms, numbers, directions and conditions. Every implementation-critical rule must be checked against the actual video and chart.
3. **Secondary documents:** publicly reposted manuals and course notes. These can describe software parameter behavior, but are not necessarily current or universally applicable Fimathe rules.
4. **Community notes:** never treated as authoritative without creator confirmation.

A video about a robot's configurable parameters is evidence of what that robot setting does, not proof that the same setting is a universal Fimathe rule. Newer setups (for example CA/C1/C2 and PCM M5) are tracked separately from older Fimathe 4.0 material and the weekly/CR/ZN framework.

## Source catalogue

### Creator's public videos

| Topic | Source | What it supports | Limit |
|---|---|---|---|
| CR, ZN and M15 marking | [Curso de Marcações em 15 Minutos](https://www.youtube.com/watch?v=VVfEcDLrrIE) — transcript: [Pickscribe](https://pickscribe.com/v/VVfEcDLrrIE) | Trend-first M15 marking; support/resistance pair; channel width judged contextually; wick/body can both be used; project channel to form ZN; weekly context and M15 execution | The transcript is ASR and has ambiguous buy/sell wording near the 50% discussion |
| CR sizing | [Nunca Mais Erre o Tamanho do Canal de Referência](https://www.youtube.com/watch?v=oy96SQ_L_wY) — transcript: [Pickscribe](https://pickscribe.com/v/oy96SQ_L_wY) | No universal fixed point width; choose a relevant, usable channel near price; channel is formed by support and resistance | Exact algorithm for selecting pivots remains discretionary |
| Beginner overview of Fimathe | [O Que É e Como Funciona a Técnica Fimathe na Prática?](https://www.youtube.com/watch?v=WKvPofQbS3Y) — transcript: [Pickscribe](https://pickscribe.com/pt/v/WKvPofQbS3Y) | Fimathe combines support/resistance, channels, candle closes, positioning, stops and mathematically projected expansions; weekly context paired with M15, M1 described as advanced | Introductory overview explicitly does not disclose every entry criterion |
| Macro analysis | [Como Iniciar uma Análise no Gráfico](https://www.youtube.com/watch?v=C__PKxBAOfo) — transcript: [Pickscribe](https://pickscribe.com/v/C__PKxBAOfo) | Start from higher timeframe; macro levels inform M15; choose a frequency from a top/fund pair and project levels | Exact pivot selection and timeframe depend on setup |
| Macro markings | [Marcações Macro](https://www.youtube.com/watch?v=EveXzkrhINo) — transcript: [Pickscribe](https://pickscribe.com/v/EveXzkrhINo) | Macro lines, CR/ZN and cycle theory may be combined; different marking families exist | Must not merge all families into one automatic strategy |
| Expansion and retracement | [Domine de uma Vez por Todas as Expansões no Trade](https://www.youtube.com/watch?v=G5kq7Wk_gME) — transcript: [Pickscribe](https://pickscribe.com/v/G5kq7Wk_gME) | Expansion/retracement levels, weekly candle formation, cycle levels and potential return zones | Includes probabilistic commentary; not a deterministic entry rule |
| Cycle theory | [A Verdade por Trás da Estratégia dos Ciclos](https://www.youtube.com/watch?v=eovvSv62p9Q) — transcript: [Pickscribe](https://pickscribe.com/v/eovvSv62p9Q) | Weekly opening channel, first cycle on breakout, subsequent cycles project prior ranges; cycle 1 may be riskier, cycle 2 may be more selective; weekly candle formation context | This is a distinct cycle framework, not automatically interchangeable with CR/ZN entry logic |
| Costurada overview | [Costurada: What Is It and How to Apply It?](https://www.youtube.com/watch?v=33cbXpqv-k8) | Creator's dedicated public lesson on Costurada | Video must be visually reviewed for full conditions |
| Costurada class | [Complete Class on Costurada to Profit in Forex](https://www.youtube.com/watch?v=odzs3bj7THQ) | Dedicated lesson with chapters on risk, stop-loss scenario, first-candle execution, practice, GBP/USD example and subcycles | Chapters/descriptions are not enough to derive a complete machine rule |
| Costurada, later explanation | [Os Segredos da Costurada no Day Trade](https://youtu.be/hF2nrtVK68o) — linked from creator's official Telegram | Creator says this explains his reasoning for deciding whether stitching is needed after a stop | Full transcript/chart evidence still needed |

### Secondary / software documentation

- [Manual do Robô Fimathe 2.0](https://pt.scribd.com/document/752720192/Manual-Robo-Fimathe-2-0-Definitivo) describes robot parameters: Surfada moves the stop on subcycle/cycle breakouts; Dedinho no Stop offsets the stop away from the neutral line; Dedinho no 0x0 moves it slightly beyond entry after the stop is advanced; if both offsets are enabled, the manual says Dedinho no Stop takes priority; Costurada in that robot is triggered when an open order hits stop and a candle closes breaking the ZN. **This is robot-manual evidence, not sufficient to authorize those exact mechanics in the engine.**
- [Fimathe 4.0 Aula 3 — Mapeando Pontos de Negociação](https://pdfcoffee.com/fimathe-marcelo-ferreira-aula-03-mapeando-pontos-de-negociaao-pdf-free.html) is a reposted course document. It describes trend, last-candle position relative to 50%, ZN movement and a return/break of the 50% as a purchase condition in one bullish example. It is secondary, incomplete and not enough to settle all directions or variants.

### Official channel discovery and recent variants

- [Creator's official Telegram channel](https://t.me/marceloferreirafx) links the later Costurada video and shares current creator material.
- [Creator channel video catalogue](https://open.subsub.io/channels/marceloferreirafimathe/view/content) and [recent video index](https://www.speakrj.com/audit/report/UCwk7RuafgXHRqSmS3qO8qQQ/youtube/media-stats) show newer subjects such as CA/C1/C2, PCM M5, XAU/USD, three Forex sessions, candle structure, stop placement and zero-to-zero management. These titles identify research targets, not verified rules.

## Findings supported by the public material

### FIM-PUB-01 — Multi-timeframe workflow

**Evidence:** The creator's beginner lesson recommends starting with a higher timeframe (weekly in the Forex example) and M15 for execution; M1 is described as more advanced. The macro-analysis lesson also describes higher-to-lower timeframe work.  
**Confidence:** High for the described example; not universal across all newer setups.  
**May implement now:** timeframe metadata and replay datasets may support multiple timeframes. Do not hardcode weekly/M15 for every setup.

### FIM-PUB-02 — Frequency / reference channel

**Evidence:** A frequency is described as a market expansion/retracement rhythm, commonly identified through a relevant top and bottom. In a downtrend example, the first line is drawn at the latest relevant low/support, then a resistance/top is found to complete the channel. The creator rejects a universal fixed point width and says to judge the channel in relation to current price and structure.  
**Confidence:** High for the described downtrend example; medium for generalization.  
**May implement now:** a manual/reference-channel data model can store anchors, timeframe, source candles and whether each anchor uses body or wick.  
**Must remain pending:** automatic pivot selection, channel width scoring, and a symmetric uptrend algorithm until more examples confirm them.

### FIM-PUB-03 — Body versus wick

**Evidence:** In the M15 marking lesson, the creator explicitly says the relevant low may be marked on the wick or on the body; he treats either as acceptable in the demonstrated context.  
**Confidence:** High that both are permitted in that example.  
**May implement now:** preserve anchor basis (Body or Wick) as explicit input and audit metadata.  
**Must remain pending:** an automatic selector or universal preference.

### FIM-PUB-04 — Channel projection and ZN

**Evidence:** In the downtrend M15 example, after selecting a suitable support/resistance channel, the creator projects the channel and identifies the projected region as the neutral zone. He says the channel should not be excessively wide or narrow.  
**Confidence:** High for the demonstrated downtrend example; medium for a generalized geometric definition.  
**May implement now:** explicit manual geometry and visualization in research tools.  
**Must remain pending:** automatic ZN placement, universal projection direction, and exact distances.

### FIM-PUB-05 — Macro levels inform M15 decisions

**Evidence:** The weekly frequency is projected to provide levels for M15; the creator says this helps avoid targets that are too distant and to identify likely areas price may reach.  
**Confidence:** High for the weekly/M15 Forex example.  
**May implement now:** store higher-timeframe levels as context, with provenance and timeframe.  
**Must remain pending:** deterministic target selection.

### FIM-PUB-06 — Reaction patterns at projected levels

**Evidence:** The marking lesson discusses two reactions around marked regions: reaching a level and continuing, or reaching it, pulling back and returning. It describes a breakout/retest example.  
**Confidence:** Medium; transcript wording is noisy and the video chart is essential.  
**May implement now:** record candidate observations in research annotations only.  
**Must remain pending:** signal rules, candle counts, breakout thresholds and entry timing.

### FIM-PUB-07 — 50%, 100%, expansions and protection

**Evidence:** The creator discusses 50% and 100% levels as meaningful projected regions, and the robot demonstration describes a close beyond a projected 100% level followed by moving the stop to break-even. The robot manual describes stop progression on subcycle/cycle breakouts.  
**Confidence:** Medium for the general role of levels; low-to-medium for exact stop automation outside that robot configuration.  
**May implement now:** level calculation as a neutral visualization primitive once the channel geometry is explicit.  
**Must remain pending:** any stop movement, take-profit selection or entry authorization based solely on these levels.

### FIM-PUB-08 — Surfada and Dedinho settings

**Evidence:** The robot demonstration exposes subcycle, take levels, Surfada, break-even, Dedinho no Zero and Dedinho no Stop. The manual describes their robot-specific behavior.  
**Confidence:** Medium for parameter descriptions; insufficient for a universal method rule.  
**May implement now:** configuration/audit schemas in a future isolated simulation step, marked as robot-profile-specific and disabled by default.  
**Must remain pending:** stop automation until the creator's chart examples and version-specific behavior are reconciled.

### FIM-PUB-09 — Costurada

**Evidence:** The creator has multiple dedicated lessons, including a 2022 complete class with chapters on risk management, stop-loss scenarios, execution on the first candle, practice and subcycles; a 2024 lesson is specifically titled “What is it and how to apply it”; the official Telegram later links “Os Segredos da Costurada” and describes it as the creator's reasoning about whether stitching is needed after a stop. The robot manual states that its Costurada trigger is stop hit plus a candle close breaking the ZN.  
**Confidence:** High that Costurada is a conditional, context-dependent topic after a stop; medium for the robot-manual trigger; insufficient for the complete universal rule.  
**May implement now:** retain stop-event audit, opposite-side requirement, independent risk gate and fail-closed behavior.  
**Must remain pending:** automatic reversal, stop-to-candle timing, setup expiry, candle timeframe and whether the robot's simple trigger represents the complete manual technique.

### FIM-PUB-10 — Cycle theory is a distinct framework

**Evidence:** The creator describes an opening channel built from the first hour/four M15 candles in a weekly context; breaking it creates cycle 1, and subsequent cycles project accumulated prior ranges. He describes cycle 1 as more exposed to a return and cycle 2 as potentially more selective in the illustrated weekly pattern.  
**Confidence:** High for the described cycle-theory framework.  
**May implement now:** separate research model and chart annotations, isolated from the CR/ZN Fimathe signal engine.  
**Must remain pending:** combining cycle-theory signals with CR/ZN entries or applying weekly-candle statistical claims as deterministic rules.

## Updated rule status

| Rule area | Status after public research | Engine action |
|---|---|---|
| Higher-timeframe context | Publicly supported examples | Store timeframe and provenance; no entry |
| CR anchor selection | Partially supported, visual/contextual | Manual anchors only |
| Body / wick | Both permitted in an example | Store explicit anchor basis |
| CR fixed width | Explicitly rejected as universal | Never hardcode a point width |
| ZN geometry | Partially supported | Manual visualization only |
| 50% / 100% levels | Concept supported; exact use varies | Visualization only |
| Entry combination | Incomplete / variant-dependent | NoTrade |
| Pullback / breakout trigger | Examples exist; thresholds and sequence incomplete | NoTrade |
| Surfada / subcycle stop | Robot settings documented; not universal | Disabled |
| Dedinho no Zero / Stop | Robot manual description only | Disabled |
| Costurada | Dedicated public lessons exist; complete rules not yet extracted | NoTrade unless all existing strict gates independently pass; current rule-set status remains Pending |
| Cycle theory | Separate framework described | Research-only, no signals |
| CA/C1/C2, PCM M5 | Newer variant names identified | Separate research queue, no merge into legacy Fimathe |

## Implementation guardrails

- Do not turn manual visual discretion into arbitrary pivot heuristics.
- Do not hardcode a channel width, stop distance, subcycle distance, session time or instrument-specific points from examples.
- Do not transfer Forex, XAU/USD, binary-options or B3 values across instruments or versions without explicit evidence.
- Do not infer a buy/sell direction from an ASR transcript where the chart or wording is ambiguous.
- Do not treat promotional robot backtests or profit claims as validation.
- All research-derived signals remain disabled until a versioned rule specification is reviewed, chart examples are reproduced candle-by-candle, and tests demonstrate no look-ahead.
- Live trading remains disabled; MT5 remains read-only.


---

## 6. December 2026 creator-channel update

A fresh review of the creator-channel video catalogue identified a set of recent, directly relevant lessons:
- [Surfei 2 níveis e meio nesse trade](https://www.youtube.com/watch?v=IHQ1mteN3IQ)
- [Qual o tamanho mínimo do canal no M5?](https://www.youtube.com/watch?v=67dvEFrRrqQ)
- [Fimathe Checkpoint de Novembro](https://www.youtube.com/watch?v=FSe1TtzJudI)
- [Qual é o melhor horário para marcar as 4 velas no M5?](https://www.youtube.com/watch?v=pQJrWgBtfTM)
- [A Matemática do Zero a Zero: proteger ou deixar a operação andar?](https://www.youtube.com/watch?v=dAN44xrRFr4)

The titles establish current research topics, not the detailed trading rules. The source catalogue exposes titles, video links and channel attribution, but the full transcripts and chart context for these short videos were not reliably available in this research pass. Consequently, no new numeric thresholds, time windows, entry triggers or stop movements have been inferred.

The updated version matrix at [FIMATHE_VERSION_MATRIX.md](FIMATHE_VERSION_MATRIX.md) separates:
- classic CR/ZN,
- macro reference,
- cycle theory,
- PCM M5,
- CA/C1/C2,
- Surfada/subcycle and zero-to-zero management,
- Costurada/post-stop decision-making.

The creator's macro-markings transcript explicitly distinguishes trend-reference and short-channel markings and says the creator combines macro, cycle theory and CR/ZN in a broader toolkit, while also describing them as approaches that can be used separately. This is a key reason to keep the engine's strategy families isolated.

**Implementation status unchanged:** research only; no Fimathe signals enabled; Costurada remains fail-closed; simulation only; MT5 read-only.


---

📡 Signals: [free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
