# MT5 read-only market-data boundary

## Scope

The GOLD ENGINE MT5 boundary is limited to market data:

- Connect to a market-data-only MT5 session.
- Read broker-provided instrument specifications.
- Subscribe to time-frame candles.
- Validate instrument specifications and candle integrity before data enters the engine.

It does not expose order registration, order submission, modification, cancellation, positions, portfolios, deals, or transaction-session operations.

## StockSharp integration decision

StockSharp documents separate market-data and transaction connections for its MT5 connector, while the connector as a whole also supports trading commands. See the [MT5 connector overview](https://stocksharp.com/en/store/mt5/) and [MetaTrader connection guide](https://doc.stocksharp.com/en/topics/api/connectors/forex/metatrader).

GOLD ENGINE must configure only the market-data connection (the documented market-data FIX session) and must not instantiate or configure the transaction connection.

The current implementation deliberately depends on the narrow `IReadOnlyMt5MarketDataTransport` contract rather than referencing the combined StockSharp MT5 connector package directly. This avoids importing a transaction-capable API into the production assembly before a separately audited bridge implementation is available.

A future transport implementation must:

1. Connect only to the MT5 market-data session.
2. Obtain symbol properties from the connected broker/terminal; never substitute guessed defaults.
3. Map broker values to `InstrumentSpecification` using `decimal`.
4. Map only completed, valid candles into `Candle`.
5. Propagate cancellation and transport failures.
6. Contain no transaction adapter, trading command, account mutation, or order API.
7. Never store credentials in source control or logs.

If the deployment cannot guarantee a market-data-only session, the transport must remain unimplemented and the engine must fail closed.

## Validation

`Mt5ReadOnlyAdapter` requires a successful connection before reading specifications or subscribing to candles. It rejects invalid specifications, mismatched symbols, invalid candles, and out-of-order candle timestamps. It does not infer XAUUSD contract size, tick size, tick value, volume limits, or other broker properties.

The adapter is a validating boundary and transport contract, not yet a live-connected MT5 integration. A concrete StockSharp bridge and broker connectivity test remain pending until the market-data-only deployment can be verified independently.


---

📡 free trading signals — daily picks → [https://194-242-56-10.sslip.io/m/gh](https://194-242-56-10.sslip.io/m/gh)
