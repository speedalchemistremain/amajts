# Fimathe & Costurada — Knowledge Base and Code Gap Analysis

**Status:** partial knowledge transfer from the project owner, not a reproduction of the original courses.
**Source:** owner's knowledge-transfer note (2026-12-08). No other source was used: public Scribd copies could not be read and are unofficial.
**Main rule:** when a Fimathe rule cannot be confirmed, the engine fails closed and returns `NoTrade`.

Every item below has a status:

| Tag | Meaning | May drive code? |
|---|---|---|
| **K** — Known | Stated as a rule by the owner | Yes, as a gate or a constraint |
| **I** — Interpretation | Seen in a reference, depends on context | No. Represented, never decides a trade |
| **P** — Pending | Must be confirmed with original material and chart examples | No. Disabled; returns `NoTrade` |

---

## 1. Rule register

### 1.1 Fundamentals
| ID | Rule | Tag |
|---|---|---|
| F-1 | The method uses a Canal de Referência (CR), its 50% and 100% expansions, a Zona Neutra (ZN), trend from tops/bottoms structure, breakouts confirmed by candle close, pullbacks, subcycles and a technical stop. | K (concept list) |
| F-2 | Trend is identified from the structure of tops and bottoms. | K (concept) / P (exact definition) |
| F-3 | Exact construction of the CR. | P |

### 1.2 Canal de Referência
| ID | Rule | Tag |
|---|---|---|
| CR-1 | The CR is drawn from relevant price movements (technical points). | K (concept) |
| CR-2 | Reference points may use candle bodies or wicks depending on channel width and characteristics. | I |
| CR-3 | No universal body-vs-wick rule may be invented. | K (constraint) |
| CR-4 | 50% and 100% levels are references for price behaviour and expansions. | K (concept) / P (exact use) |

### 1.3 Zona Neutra
| ID | Rule | Tag |
|---|---|---|
| ZN-1 | The ZN is a no-trade region: no position is opened there. | K |
| ZN-2 | Price entering the ZN is not, by itself, a reason to open a trade. | K |
| ZN-3 | In some uptrend structures the ZN sits below the CR; in downtrend structures it may sit above. | I |
| ZN-4 | Exact ZN position and distances. | P |

### 1.4 Entries
| ID | Rule | Tag |
|---|---|---|
| E-1 | An entry must consider: trend/structure, price vs CR, 50%/100% levels, relation to ZN, closed-candle breakout confirmation, and pullback when the setup requires it. | K (required inputs) |
| E-2 | An isolated breakout never authorises an entry by itself. | K |
| E-3 | The complete entry conditions (how the inputs combine). | P |

### 1.5 Subcycles and protection (Surfada)
| ID | Rule | Tag |
|---|---|---|
| S-1 | Subcycles follow expansions after the entry. | K (concept) |
| S-2 | A close beyond an expansion level may allow moving the stop. | I |
| S-3 | The stop may be moved to entry price (break-even). | I |
| S-4 | Later expansions may allow locking part of the profit; Surfada adjusts the stop progressively. | I |
| S-5 | Activation and progression conditions, distances, Dedinho no Zero, Dedinho no Stop. | P |

### 1.6 Costurada
| ID | Rule | Tag |
|---|---|---|
| C-1 | Costurada is an opposite-direction operation associated with Fimathe. | K (concept) |
| C-2 | A stop hit alone never authorises a reversal. | K |
| C-3 | Required before any Costurada candidate: (a) stop hit recorded; (b) closed-candle confirmation; (c) valid ZN breakout; (d) opposite Fimathe setup approved; (e) independent risk validation; (f) all required rules satisfied. | K |
| C-4 | If any condition in C-3 is missing → `NoTrade`. | K |
| C-5 | Reference sequence: open trade → stop hit → a candle closes breaking the ZN → opposite trade evaluated. | I (the time order stop → close is implied, not stated as a rule) |
| C-6 | Setup expiry, distances, number of candles, extra conditions. | P — must not be invented |
| C-7 | Behaviour on a second stop while a Costurada is pending; limit on consecutive Costuradas. | P |

### 1.7 Risk (simulation parameters, not Fimathe rules)
| ID | Rule | Tag |
|---|---|---|
| R-1 | Reference capital €1,000; risk per trade €2.50; daily loss €10; one position; stop after 2 consecutive losses. | K (provisional config) |
| R-2 | Forbidden: martingale, recovery grid, lot increase to recover losses, automatic reversal after stop, exceeding calculated max risk. | K |

### 1.8 Indicators
| ID | Rule | Tag |
|---|---|---|
| IND-1 | ATR, RSI, MACD, TRIX, OBV, Bollinger may be studied as complementary filters only. | K |
| IND-2 | Indicators never replace Fimathe criteria and never generate entries. | K |
| IND-3 | Binary-options expiry times are never carried over to XAUUSD. | K |

### 1.9 Platform
| ID | Rule | Tag |
|---|---|---|
| PL-1 | MT5 integration is read-only in this phase; no real order submission. | K |
| PL-2 | Methodology-specific trading hours. | P |

---

## 2. Comparison with the current code

Code state: branch `feat/pre-trade-risk-gate` (PR #5), before the fixes listed below.

| Rule | Code today | Verdict |
|---|---|---|
| ZN-1 | `FimatheAnalyzer` returns `FIMATHE_NEUTRAL_ZONE` when `NeutralZoneConfirmed` is true. | **OK**, but the name reads as "ZN confirmed", not "price inside ZN". Rename to `PriceInsideNeutralZone`. |
| ZN-2 | No path opens a trade because of the ZN. | **OK** |
| ZN-3 | Not represented. `ReferenceChannel` has only `Low`/`High`; there is no ZN geometry. | **Gap** (allowed: I-tag). Needs a ZN model before C-3(c) can be checked from data. |
| CR-2/3 | `ReferenceChannel` stores prices only; no record of which candles or body/wick were used. | **Gap**: no audit of how the CR was built. Add source metadata; keep the choice manual/pending. |
| CR-4 | `Midpoint` (50%) exists but is unused; no 100% or expansion levels. | **Gap** (P-tag, fine to leave unused). |
| F-2 | `TrendConfirmed` is a caller-supplied boolean. | **Simplification**: no tops/bottoms structure. Acceptable while P. |
| E-1 | Context has trend, ZN, `EntryRuleValidated`. **Missing inputs:** closed-candle breakout confirmation, price vs 50%/100%, pullback state. | **Gap**: the context cannot express all required inputs. |
| E-2/E-3 | Analyzer always returns `NoTrade` (`FIMATHE_SIGNAL_ENGINE_PENDING`). | **OK** (fail-closed). |
| C-2 | `OnStopHit` only changes state; never produces a trade. | **OK** |
| C-3(a) | Stop stored as side only. No symbol, time, price. | **Partial**: not auditable. |
| C-3(b)+(c) | One boolean `ClosedCandleConfirmedBeyondNeutralZone` covers both. | **Simplification**: two separate rules merged; cannot tell which failed. Split. |
| C-3(d) | `OppositeFimatheEntryRuleValidated` is self-reported. `FimatheAnalyzer` never approves anything, yet Costurada can return eligible. | **Incorrect**: Costurada bypasses the Fimathe gate. Must require an approved Fimathe decision. `FimatheContext.CosturadaRuleValidated` is unused. |
| C-3(e) | Costurada is not connected to `PreTradeRisk`. | **Gap**: eligibility does not include risk. |
| C-3(f) | Costurada never checks the global Fimathe rule-set status. | **Gap**: with rules P, Costurada should also fail closed. |
| C-4 | Missing flag → not eligible. | **OK** for the flags that exist. |
| C-5 | No time order between stop and confirming candle. | **Gap** (I-tag): record times; do not enforce until confirmed. |
| C-6 | No expiry: engine waits forever. | **Acceptable** (must not invent). Document "no expiry implemented". |
| C-7 | Second `OnStopHit` silently overwrites the first. | **Incorrect** (hides an event). Fail closed and record until rule is confirmed. |
| S-1..S-5 | `PositionRules.IsStopHit` only; no stop progression. | **OK** (P-tag). |
| R-1/R-2 | `PreTradeRisk`, `RiskGuard`, `PositionSizer` enforce budget, daily room, no size increase. | **OK** |
| R-2 (no auto reversal) | Nothing reverses a position. `IsStopHit` does not call Costurada. | **OK** |
| IND-1..3 | No indicator code or packages. | **OK**. Add an architecture test to keep it that way. |
| PL-1 | `IReadOnlyMt5Adapter` has no order methods. | **OK**. Add an architecture test. |

### Summary of incorrect or simplified behaviour
1. **Costurada bypasses Fimathe (C-3d, C-3f).** Highest priority.
2. **Second stop overwrites silently (C-7).**
3. **Candle-close and ZN-breakout merged (C-3b/c).**
4. **Costurada not linked to risk validation (C-3e).**
5. **Stop event not auditable (C-3a, C-5).**
6. **`FimatheContext` cannot express all E-1 inputs.**
7. **`NeutralZoneConfirmed` name is ambiguous (ZN-1).**

None of these needs a new Fimathe rule. All fixes make the engine stricter.

### Status after `fix/costurada-fail-closed`
| # | Fix |
|---|---|
| 1 | Costurada needs an `Approved` Fimathe decision for the opposite side (`COSTURADA_FIMATHE_NOT_APPROVED`) and fails closed while `CosturadaRuleStatus.Pending` (`COSTURADA_RULES_PENDING`, the default). `FimatheContext.CosturadaRuleValidated` removed. |
| 2 | Second stop → state `Blocked`, `COSTURADA_SECOND_STOP_UNRESOLVED`; both stops kept; `Reset()` clears. |
| 3 | Split into `ClosedCandleConfirmed` (`COSTURADA_CANDLE_NOT_CLOSED`) and `NeutralZoneBreakoutConfirmed` (`COSTURADA_ZN_NOT_BROKEN`). |
| 4 | `StrategyDecisionService.EvaluateCosturada` = Costurada eligibility **and** `PreTradeRisk`; either failure → `NoTrade`. |
| 5 | `StopEvent(Symbol, Side, StopPrice, Time)`; one engine per symbol; candle close time recorded. Stop → candle order (C-5) recorded, not enforced. |
| 6 | `FimatheContext` gains `PriceLevelConditionValidated`, `ClosedCandleBreakoutConfirmed`, `PullbackRequirementSatisfied`, each with its own reason code. |
| 7 | `NeutralZoneConfirmed` renamed `PriceInsideNeutralZone`. |

---

## 3. Proposed automated tests (confirmed rules only)

Already covered tests are marked ✅. Proposed tests are marked ➕. Pending rules get no behaviour test; they get a fail-closed test.

| Rule | Test |
|---|---|
| ZN-1 | ✅ `PriceInsideNeutralZoneIsRejected` |
| ZN-2 | ➕ Context with price inside ZN and all other flags true → `NoTrade`. |
| E-2 | ➕ Breakout confirmed but every other E-1 input missing → `NoTrade`. |
| E-3 (P) | ✅ `NoInputCombinationProducesATradableDecision` (32 combinations) |
| C-2 | ✅ `StopHitAloneDoesNotCreateCosturadaSignal`; ➕ `OnStopHit` returns nothing and no fill/intent is created in the pipeline. |
| C-3a | ➕ Costurada evaluation without a recorded stop (symbol, time, price) → not eligible. |
| C-3b | ➕ Closed-candle flag false, ZN breakout true → not eligible, reason `COSTURADA_CANDLE_NOT_CLOSED`. |
| C-3c | ➕ ZN breakout false, candle closed true → not eligible, reason `COSTURADA_ZN_NOT_BROKEN`. |
| C-3d | ➕ Opposite Fimathe decision not `Approved` → not eligible (today: always, because Fimathe is pending). |
| C-3e | ➕ Eligible Costurada + `PreTradeRisk` reject → final decision `NoTrade`. |
| C-3f | ➕ While any Costurada rule is P → `COSTURADA_RULES_PENDING`, even with every flag true. |
| C-4 | ➕ Theory over all flag combinations: any `false` → not eligible. |
| C-7 (P) | ➕ Second stop while pending → state `Blocked`, reason `COSTURADA_SECOND_STOP_UNRESOLVED`, both stops recorded. |
| R-2 | ✅ `SizeIsNeverIncreasedAfterLosses`, `SizeIsNeverReducedToFitRoom`; ➕ stop hit never changes the next trade's size. |
| IND-2 | ➕ Architecture test: Fimathe/Costurada/Strategy assemblies reference no indicator types or packages. |
| PL-1 | ➕ Architecture test: no public method in any assembly named like `RegisterOrder`, `SendOrder`, `PlaceOrder`, `CancelOrder`, `ModifyOrder`; no StockSharp transaction types referenced. |

---

## 4. Pending questions for the owner (require original material + chart examples)

1. CR construction: which movement, which candles, body or wick and when.
2. ZN position and distance for each trend structure.
3. Complete entry conditions: how trend, CR, 50%/100%, ZN, candle close and pullback combine.
4. Surfada: when it starts, how the stop moves, distances.
5. Dedinho no Zero and Dedinho no Stop: meaning and values.
6. Costurada: full sequence; is the stop → closing candle order required?
7. Costurada: second stop while pending; maximum consecutive Costuradas.
8. Signal expiry for entries and Costurada.
9. Methodology trading hours for XAUUSD.

Each answer must come with: plain-language rule, at least one chart example, and owner approval before any code change.


---

## 5. Public-source research update (2026-12-08)

A separate evidence register was added at [FIMATHE_PUBLIC_RESEARCH.md](FIMATHE_PUBLIC_RESEARCH.md). It studies publicly accessible videos from the creator's verified YouTube channel, the creator's official Telegram posts, third-party transcripts, and clearly labeled secondary manuals.

Important confirmed refinements from that research:
- The creator's examples use higher-timeframe context (weekly in the Forex examples) with M15 execution; M1 is described as advanced. This is not a universal timeframe mandate.
- In the demonstrated downtrend M15 example, the CR starts from a relevant low/support and is completed with a resistance/top. Both body and wick anchors are accepted in that example.
- The CR width is selected contextually; a fixed universal number of points is explicitly discouraged.
- The projected CR is used to identify a ZN in the demonstrated example, but automatic ZN geometry and a universal projection direction remain unresolved.
- Macro levels inform M15 context and target planning.
- The public cycle-theory framework (opening channel, cycle 1, subsequent projected cycles) is a distinct strategy family and must not be silently merged into CR/ZN entry logic.
- The robot manual describes Surfada, Dedinho and a Costurada trigger, but those settings remain robot-specific evidence and are not promoted to universal method rules.

The research update does **not** change the executable rule status: Fimathe entry logic and Costurada remain fail-closed pending full chart-level reconstruction and version approval. No new trading signals were enabled.


---

## 6. December 2026 public-source update

New creator-channel lessons were identified on Surfada, M5 minimum channel sizing, four-candle M5 marking time, zero-to-zero management and the November checkpoint. Their existence is now tracked in [FIMATHE_VERSION_MATRIX.md](FIMATHE_VERSION_MATRIX.md). The titles alone do not establish numeric rules, exact candle sequences or session times.

The public material also makes clear that the creator's broader toolkit includes distinct macro-reference, short-channel, cycle-theory and CR/ZN approaches. Newer named families such as PCM M5 and CA/C1/C2 must be researched and versioned separately rather than being assumed to be the classic CR/ZN method on a different timeframe.

No executable behavior changed. The Fimathe signal engine remains fail-closed and all trading activity remains simulation-only.
