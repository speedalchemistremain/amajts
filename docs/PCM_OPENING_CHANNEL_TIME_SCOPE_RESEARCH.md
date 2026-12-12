# PCM opening-channel time scope — source review

**Research date:** 2026-12-08  
**Status:** primary-source discovery; video contents not yet verified by transcript or chart review  
**Scope:** whether a four-candle opening channel remains valid throughout a session/day  
**Safety:** documentation only; no executable strategy rule added.

## Newly identified creator lesson

The creator's verified YouTube channel has a video titled:

**Do the 4 opening candles work all day? Understand FIMATHE PCM | FOREX | FIMATHE**

- Original video: https://www.youtube.com/watch?v=LzAwMMg8uR0
- Published: 2026-05-07
- Creator/channel: MARCELO FERREIRA - FIMATHE
- Evidence available in this review: YouTube result metadata, creator identity, title, publication date and description.
- Evidence not available: transcript, timestamps, chart captures, instrument-specific demonstration, and exact conclusion.

The title makes this video directly relevant to the open question of the opening channel's time scope. It does **not** establish whether the channel is valid all day, whether it expires, or whether it must be rebuilt for another session. Those are questions for the video itself.

## Why this matters to GOLD ENGINE

The PCM M5 specification must distinguish at least these separate concepts before implementation:

1. **Channel formation window:** which four closed M5 candles are selected and by what session clock.
2. **Channel activation:** when the formed channel becomes eligible for a breakout setup.
3. **Channel validity/expiry:** whether the same channel remains active throughout the day or has a defined expiry/reset condition.
4. **Session transitions:** whether a new session requires a new channel or changes the validity of the prior one.
5. **Late breakout:** whether an otherwise valid breakout is rejected after a time or distance threshold.

These are specification questions only. No default expiry or all-day validity should be inferred.

## Related creator sources

- Four-candle timing short lesson: https://www.youtube.com/watch?v=pQJrWgBtfTM
- PCM M5 lesson, 2026-01-08: https://www.youtube.com/watch?v=l-nScfFSmQo
- PCM NO M5 lesson, indexed 2026-11-12, approx. 15:16: direct URL/transcript still unresolved.
- Creator public upload metadata: https://www.speakrj.com/audit/report/UCwk7RuafgXHRqSmS3qO8qQQ/youtube/media-stats

Do not conflate the May 2026 all-day question, the January 2026 PCM M5 lesson, and the November 2026 PCM NO M5 lesson. Treat them as distinct versions/sources until the actual contents are compared.

## Acceptance checklist

- [ ] Review the original May 7 video and record timestamps.
- [ ] Capture the creator's explicit answer about all-day validity.
- [ ] Record any session/timezone assumptions shown on screen.
- [ ] Determine whether the channel expires, resets, or remains active.
- [ ] Record positive and negative examples, including a late breakout.
- [ ] Compare the answer with the four-candle timing short lesson.
- [ ] Cross-check against the November 2026 PCM NO M5 lesson and user-provided primary course material.
- [ ] Keep any discretionary conditions explicit rather than converting them into arbitrary thresholds.

## GOLD ENGINE decision

- No runtime changes.
- Fimathe remains fail-closed / NoTrade.
- Costurada remains Pending; a stop alone never authorizes reversal.
- Indicators do not generate entries.
- No automatic re-entry, martingale, grid recovery, or loss-based volume increase.
- MT5 remains read-only and execution simulation-only.
- No profitability or win-rate claim is made.
