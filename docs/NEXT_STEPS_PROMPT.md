# Prompt de continuação — GOLD-ENGINE

Cole o texto abaixo numa nova sessão do Claude. Ele separa o que pode ser feito só com o repositório do que depende do terminal MT5 do Henrique ou das regras originais da estratégia.

---

Você vai continuar o projeto **GOLD-ENGINE** em https://github.com/gfirecsgo/GOLD-ENGINE. Ele é um motor de pesquisa e backtest para XAUUSD em C#/.NET 10, **apenas simulação**.

## Antes de tudo
1. Leia `README.md`, `docs/INTEGRATION_STATUS.md`, `docs/MT5_READ_ONLY_ADAPTER.md` e `docs/HISTORICAL_REPLAY.md`.
2. Confirme no GitHub o estado do `main`, os PRs abertos e o último CI. Não confie neste texto sem conferir.
3. Rode `dotnet restore GOLD-ENGINE.slnx`, `dotnet build GOLD-ENGINE.slnx -c Release`, `dotnet test GOLD-ENGINE.slnx -c Release` e `python -m unittest discover -s tools/mt5-readonly -p "test_*.py"` e `python -m unittest discover -s tools/mt5-demo-trade -p "test_*.py"`. Tudo precisa passar antes de qualquer mudança.

## Regras fixas (não negociáveis)
- Nenhuma ordem em conta real. Desde 2026-12-11 o dono permitiu ordens **só em conta demo**, e só pelo worker `tools/mt5-demo-trade` e por `GoldEngine.LiveExecution` (veja `docs/DEMO_ORDERS.md`). O worker read-only continua sem nenhuma API de ordens/posições. Nenhuma estratégia (nem `plumbing-test`) envia ordens até a Fimathe ser validada.
- Nenhuma credencial, senha ou segredo no repositório nem em argumentos de linha de comando.
- `decimal` para preço e dinheiro. Nada de especificação de XAUUSD hard-coded: tudo vem do MT5 ou de fixture de teste `TEST.SYM`.
- Fimathe continua NoTrade e Costurada continua Pending. **Não invente regras de estratégia.**
- Martingale e reversão automática não podem virar estratégia ativa. `StopReversalSimulator` fica isolado e opt-in.
- Não prometa rentabilidade.
- Prefira um PR coeso por bloco, com escopo, dependências, validação e limitações descritas. Nada de dezenas de PRs empilhados.
- Commits e PRs no nome do dono (`gfirecsgo <gfirecsgo@gmail.com>`), sem `Co-Authored-By: Claude`, sem link de sessão e sem rodapé "Generated with Claude Code".
- Nada destrutivo (force-push, apagar branch, fechar PR) sem autorização explícita.

## Já pronto (não refazer)
- Replay de candles via CSV, runner histórico com cotações Bid/Ask explícitas e ciclo de vida de uma posição por vez com slippage realizado e comissão.
- Contabilidade, métricas, comparação de cenários, JSONL, dimensionamento de posição e bloqueio de risco.
- Transporte Python read-only do MT5 para metadados, candles fechados e **download de ticks históricos Bid/Ask** (`GetHistoricalTicksAsync`).
- `HistoricalTickCsv` (formato `time,bid,ask`) e `TickQuoteProvider`, que entrega uma cotação por candle sem olhar o futuro.
- `GoldEngine.Tools.TickExport` (PR #41): console read-only que baixa um intervalo de ticks do terminal logado e salva em CSV.
- Regra única de volume (PR #42): `InstrumentSpecification.IsTradableVolume` / `FloorToVolumeStep` (`min + k * step`, até o máximo), usada por `PositionSizer`, `SimulationExecutor` e `HistoricalTradeLifecycle`.
- PnL realizado com o mesmo tick value de perda do dimensionamento (PR #42): ganho usa `TickValue`; perda, spread e slippage usam `LossTickValue`.

- Saídas de stop/alvo por tick (PR #40): modo opcional do `HistoricalTradeLifecycle`, sem olhar o futuro; o modo padrão continua uma cotação por candle.

Situação em 2026-12-10, com os PRs #40 e #43 mergeados: 501 testes .NET e 7 testes Python passando localmente.

## Bloco A — pode ser feito só com o repositório
Faça nesta ordem e pare ao fim do bloco:
1. ~~**Saídas por tick.**~~ Feito no PR #40.
2. ~~**Ferramenta de exportação de ticks.**~~ Feito no PR #41.
3. ~~**Timeout de conexão do MT5.**~~ Feito no PR #44 (`ConnectTimeoutSeconds`, padrão 60 s).
4. ~~**Relatório de qualidade dos ticks.**~~ Feito no branch `feat/backtest-console`: `GoldEngine.Tools.Backtest quality`. O mesmo branch traz o console de backtest ponta a ponta (`run`), candles a partir de ticks e `TickExport --spec-out` (veja `docs/BACKTEST_CONSOLE.md`).
5. **Martingale e grade de volume (só se for conectado).** `StopReversalSimulator` propõe `volume * multiplicador` sem conhecer o `InstrumentSpecification`. Ele continua isolado; se algum dia for ligado ao `SimulationExecutor`, use `FloorToVolumeStep`, senão o executor rejeita o volume.
6. ~~Atualize `docs/INTEGRATION_STATUS.md` e o README (seção Roadmap).~~ Atualizados no mesmo branch.

## Bloco B — depende do terminal MT5 do Henrique (Windows, conta demo Hantec)
Não é possível fazer no ambiente de nuvem. Prepare e explique o passo a passo:
1. Instalar Python 3.10+ e `pip install MetaTrader5` na máquina com o MT5 logado na demo.
2. Rodar a exportação (Bloco A.2) para o símbolo exato do Market Watch (por exemplo `XAUUSDm`) num intervalo curto, como 1 dia, com `--spec-out` para salvar os metadados.
3. Conferir os metadados retornados (tamanho do contrato, tick size/value, **tick value de perda**, volume mínimo/passo/máximo, stops level, moeda da conta) e a cobertura dos ticks. Confirmar se o volume mínimo é múltiplo do passo e se `TickValueLoss` difere de `TickValue`. Anotar em `docs/` **sem** dados da conta.
4. Rodar `GoldEngine.Tools.Backtest quality` e depois `run --strategy plumbing-test` sobre esses arquivos, só para validar o encanamento (comandos em `docs/BACKTEST_CONSOLE.md`).

## Bloco C — depende das regras originais da estratégia
Fimathe e Costurada continuam desligados até que o Henrique forneça material primário (aulas do curso e exemplos de gráfico suficientes). Quando houver material:
1. Registre cada regra com a fonte exata (aula, minuto, gráfico).
2. Transforme as regras em testes primeiro, usando os exemplos reais.
3. Só depois habilite sinais, ainda em simulação. Regras ambíguas continuam fail-closed.

## Entrega esperada a cada bloco
- O que foi integrado e em qual PR.
- Os comandos rodados e seus resultados reais.
- O que funciona agora e o que continua pendente, com o motivo.
- Se o projeto está pronto para pesquisa/backtest, paper trading ou ainda não está pronto.


---

[📡 free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
