# Fimathe Rulebook — Working Draft

**Status: incomplete. Ambiguous rules are disabled, not guessed.**

See [FIMATHE_KNOWLEDGE_BASE.md](FIMATHE_KNOWLEDGE_BASE.md) for the rule register (Known / Interpretation / Pending), the gap analysis against the code, and proposed tests.

## Concepts represented
- Canal de Referência (CR).
- Zona Neutra (ZN).
- 50% / 100% reference levels and subsequent expansions.
- Cycles and subcycles.
- Surfada / protective stop progression.
- Costurada / qualified opposite-direction setup after a stop.

## Current implementation policy
The software may store and visualize these concepts, but must not emit a tradable signal until the corresponding exact rule has been confirmed with the user's primary course material and chart examples.

A stop-loss event alone is never a Costurada signal. A reversal requires a new, independently valid opposite-side Fimathe setup and all required confirmations, including ZN transition and candle-close rules where applicable.

## Unresolved rules
- Exact selection of opening and reversal candles.
- Body-versus-wick mapping rules.
- Exact long and short triggers around CR 50% / 100%.
- Exact Costurada confirmation sequence.
- Subcycle construction and Surfada stop offsets.
- Meaning and offsets of bot-specific parameters such as Dedinho no Zero and Dedinho no Stop.
- XAUUSD timeframe and session configuration.

## Instrument portability
Do not copy point distances, B3 session rules, or mini-contract assumptions to XAUUSD. Calibrate only from XAUUSD data and the Hantec MT5 symbol specification.

## Validation gate
Every enabled rule needs a plain-language definition, deterministic implementation, approved chart examples, unit tests, replay tests, and an audit reason code.
