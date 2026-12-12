# Contributing

Gold Engine is a research laboratory for XAUUSD strategies on MetaTrader 5.
It is not investment advice and makes no profit promise. Live order execution
is disabled and out of scope.

## Ground rules

- **Criteria before results.** Every strategy test defines its success ruler
  before running (see `docs/VALIDATION_PROTOCOL.md`): positive net profit and
  maximum drawdown smaller than that profit, on real ticks, costs included.
- **No parameter hunting** on a period that has already been seen. A failed
  hypothesis is closed and recorded, not retuned until it passes.
- **Backtest/demo only.** Do not wire strategies to real-money orders.
- **No black boxes.** Do not add compiled `.ex5` files, broker-locked or
  affiliate-locked EAs, or code copied from sources whose licence does not
  allow it. Reimplementing a public recipe in your own code, with attribution
  of the idea, is welcome.
- **No secrets.** Never commit credentials, account numbers, API keys or
  personal paths.
- Keep changes small, tested (`dotnet test GOLD-ENGINE.slnx -c Release`) and
  documented with the evidence: period, broker, costs, trades, PF, drawdown.

## Good first contributions

See the open issues: validating the CA reconstruction, reviewing recovery
caps, testing on an unseen period or another broker, and modelling realistic
commission/swap/slippage.


---

📡 Signals: [free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
