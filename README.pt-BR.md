# GOLD ENGINE

[English](README.md) · **Português (Brasil)**

Motor de pesquisa em trading algorítmico para Forex, focado inicialmente em XAUUSD, feito em C#/.NET.

## Objetivos
- Pesquisar e implementar a metodologia Fimathe, incluindo o conceito de reversão Costurada.
- Conectar ao MetaTrader 5 por uma integração validada, somente de dados de mercado.
- Oferecer backtest determinístico, simulação em papel, controles de risco, gestão de posição e decisões auditáveis.
- Manter as regras de estratégia explícitas, testáveis e rastreáveis até material de origem validado.

## Situação de segurança
**Somente pesquisa / simulação. A execução de ordens reais está desativada e fora do escopo até autorização explícita.** Credenciais de conta real e segredos de trading não pertencem a este repositório.


## Placar final do laboratório (17/12/2026): testes encerrados

Em 17/12/2026 o dono encerrou todos os testes de estratégias de robô e abriu
este repositório ao público para ver se alguém quer ajudar. Cada estratégia
abaixo foi julgada em seis meses de ticks reais da Hantec (15/06/2026 a
12/12/2026), lote 0,01, com critérios definidos **antes** de cada resultado:
uma hipótese só continuava viva com lucro líquido positivo **e** drawdown
máximo menor que esse lucro. Nenhuma passou. Isto é um registro de
laboratório, não um produto, não é recomendação de investimento e não é
promessa de lucro. Nada aqui está ligado a ordens em conta demo ou real.

| Estratégia | Resultado (6 meses) | Veredito |
|---|---|---|
| PCM rompimento (ciclo 15) | +188,72 USD, PF 1,05, DD 289,94 | Inconclusivo: a margem some com custos reais |
| PCM fade (ciclo 10) | -108,63 USD, PF 0,98 | Encerrada |
| Donchian 40 + EMA 50/200 | +137,53 USD, PF 1,05, DD 318,52 | Inconclusivo: DD maior que o lucro |
| Reconstrução H1M1 (PR #56) | +87,02 USD, PF 1,12, DD 206,85 | Encerrada: DD 2,4x o lucro |
| Grade/martingale (PR #55) | Banca de 1.000 USD quebrou por stop-out em 2 a 3 dias, nas duas variantes | Encerrada para essa banca |
| IQUANK Heikin Ashi + RSI/ATR/ADX (PR #57) | -10,52 USD, PF 0,89, 18 trades | Encerrada |
| Regra auditada do BAKOME: EMA200 H4 killzone (PR #60) | -37,97 USD, PF 0,98, DD 330,45, 389 trades | Encerrada: bruto +13,09, só o spread custou 43,28 |

Procuramos ajuda: veja as issues abertas. Contribuições seguem
`docs/VALIDATION_PROTOCOL.md`: critérios antes do teste, walk-forward,
sensibilidade de parâmetros, block bootstrap. Nada de caçar parâmetros em
período já visto, nada de EAs compilados de caixa-preta, nada de travas de
corretora afiliada.

## Premissas atuais
- Escopo de instrumento: Forex; o símbolo na demo Hantec do dono é `XAUUSD` (verificado em 12/12/2026, sem sufixo `m`).
- Corretora/plataforma alvo: Hantec Markets via MetaTrader 5.
- Linguagem/runtime: C# / .NET.
- Timeframes e regras de sessão são provisórios e precisam ser validados.
- Tamanho de contrato, valor do tick, limites de volume, margem, sessões, taxas e swap da corretora devem ser lidos da especificação real do símbolo no MT5; nunca fixe valores presumidos no código.

## Mapa do repositório
- src/: projetos de aplicação e domínio.
- tests/: testes automatizados.
- docs/: livro de regras da estratégia, arquitetura, risco, execução e restrições de integração.

## Estado do desenvolvimento
A solução inclui motores Fimathe e Costurada separados, uma guarda de risco, um executor de simulação com premissas conservadoras de preenchimento e saída, auditoria de decisões, testes de segurança de arquitetura, uma fronteira validada de dados de mercado do MT5 somente leitura e infraestrutura determinística de replay de candles históricos.

A avaliação Fimathe falha fechada de propósito enquanto as regras exatas de entrada não estiverem validadas. `Mt5PythonProcessTransport` oferece uma ponte local, somente leitura, para o pacote Python oficial do MT5, para metadados de símbolo e candles fechados. Ela exige um terminal MT5 no Windows já conectado pelo usuário; nenhuma conexão de terminal foi verificada aqui. Ela não fornece ticks históricos Bid/Ask nem paper trading. As referências ao pacote StockSharp e a conectividade com a corretora continuam adiadas até que uma sessão somente de dados de mercado possa ser verificada de forma independente. O conector não pode expor capacidades de transação ou de ordens.

Um `StopReversalSimulator` isolado modela reversão opcional de direção acionada por stop e progressão de volume martingale, com tetos explícitos de nível, volume e perda acumulada. Ele não está ligado aos motores de decisão Fimathe ou Costurada e não envia ordens.

`FinancialBacktestRunner` liga o replay validado de candles históricos ao módulo de contabilidade isolado por callbacks fornecidos por quem chama. O modo de comparação avalia variantes nomeadas em sequência sobre o mesmo fluxo de candles; os callbacks fornecem trades simulados fechados, e o runner não gera sinais nem deduz preenchimentos.

`HistoricalCandleCsvReader` lê arquivos CSV OHLCV estritos, `HistoricalBacktestRunner` chama um callback de estratégia por candle com uma cotação Bid/Ask explícita, e `HistoricalTradeLifecycle` abre e fecha uma posição simulada por vez a partir dessas cotações. Trades fechados usam `SimulatedTradeCalculator`, que registra spread, slippage realizado arredondado ao tick e comissões como custos explícitos.

Ticks históricos Bid/Ask podem ser baixados em modo somente leitura pelo mesmo adaptador MT5, salvos com `HistoricalTickCsv` e transformados em uma cotação por candle, sem olhar o futuro, por `TickQuoteProvider` (veja `docs/MT5_READ_ONLY_ADAPTER.md`). `GoldEngine.Tools.TickExport` é um console somente leitura que salva em CSV um intervalo de ticks do terminal logado. `HistoricalTradeLifecycle` pode, opcionalmente, conferir stop/alvo em cada tick entre candles em vez de uma foto por candle (veja `docs/HISTORICAL_REPLAY.md`).

`GoldEngine.Tools.Backtest` roda o pipeline de ponta a ponta a partir de arquivos: um CSV de ticks e o JSON de especificação do símbolo salvo por `TickExport --spec-out`. `quality` reporta lacunas de ticks, spreads largos e ticks no mesmo milissegundo; `run` monta candles Bid a partir dos ticks, cota cada candle com seu último tick e roda o ciclo de vida simulado com uma estratégia explícita: `none`, `plumbing-test` (teste do pipeline, não é estratégia de trading), `pcm-experimental` (variantes de rompimento/fade do ciclo de quatro candles) ou `donchian-experimental` (Donchian de 40 candles + tendência EMA 50/200 + stop/alvo por ATR), estas duas últimas ferramentas de medição somente para backtest (veja `docs/BACKTEST_CONSOLE.md`).

Dimensionamento, execução, ciclo de vida do trade e contabilidade leem `InstrumentSpecification` da mesma forma. Os volumes ficam numa grade da corretora ancorada no mínimo (`min + k * step`, no máximo o máximo), e perdas e custos realizados usam o mesmo valor de tick de perda que o dimensionamento usa (veja `docs/RISK_MANAGEMENT.md` e `docs/FINANCIAL_ACCOUNTING.md`).

Nenhum desempenho lucrativo é afirmado. A fidelidade da estratégia está incompleta até que as regras ambíguas sejam confirmadas com material de origem primário e exemplos de gráfico.

## Situação da pesquisa de estratégias (12/12/2026)

Ticks reais da Hantec foram exportados com o exportador manual de console
(`tools/mt5-readonly/export_ticks_manual.py`, Python 3.12; o transporte em C#
ainda dá timeout na máquina do dono) e três estratégias experimentais foram
medidas com critérios predefinidos e períodos fora da amostra intocados,
lote 0,01, spread máximo 0,50, saídas por tick, comissão/slippage zero:

- **PCM rompimento** (ciclo de 4 candles, faixa mínima 15): +202,78 USD / PF 1,22
  em 09/11 a 11/12/2026, mas **-20,69 / PF 0,95** fora da amostra
  (05/10 a 08/11/2026). Filtros de zona neutra, múltiplo de ATR e tendência
  por EMA pioraram o resultado. Seis meses (15/06 a 12/12/2026): +188,72 / PF 1,05,
  inconclusivo, drawdown maior que o líquido.
- **PCM fade** (vende o rompimento de alta mirando o meio do ciclo, faixa mínima 10):
  positivo em dois períodos, **-70,71 / PF 0,93** no período intocado
  31/08 a 04/10/2026 e -108,63 / PF 0,98 em seis meses.
  Hipótese encerrada.
- **Donchian 40 + EMA 50/200 + stop 2,5x ATR / alvo 3,5x ATR** (M5):
  +176,10 / PF 1,31, depois -74,35 e -82,29 nos outros períodos;
  seis meses +137,53 / PF 1,05, inconclusivo. H1 em seis meses:
  -29,27 / PF 0,96.

Conclusão: nenhuma estratégia testada mostra vantagem robusta em XAUUSD M5
depois do spread, e nenhuma está ligada a execução em demo ou real. O valor
construído é o laboratório: exportação de ticks reais, backtest honesto,
critérios predefinidos e períodos de validação intocados. As skills do projeto
para esse fluxo ficam em `.claude/skills/` (`gold-timemachine`, `gold-risk`,
`gold-news`, `gold-scanner`).

## Documentação de pesquisa e experimentos
- docs/FIMATHE_KNOWLEDGE_BASE.md: evidências e conceitos conhecidos da metodologia.
- docs/FIMATHE_PUBLIC_RESEARCH.md: registro de pesquisa em fontes públicas.
- docs/FIMATHE_VERSION_MATRIX.md: separação entre CR/ZN clássico, Teoria dos Ciclos, PCM M5, CA/C1/C2 e famílias de gestão.
- docs/PCM_M5_XAUUSD_RESEARCH.md: registro preliminar de evidências PCM M5/XAUUSD, perguntas abertas e critérios de aceite.
- docs/THIRD_PARTY_PCM_IMPLEMENTATION_COMPARISON.md: alegações de implementações de terceiros, separadas das regras canônicas do criador.
- docs/CREATOR_PCM_FOLLOWUP_LESSON_QUEUE.md: metadados de aulas do canal do criador priorizados para revisão de fonte primária.
- docs/H1M1_STOP_REVERSAL_MARTINGALE_EXPERIMENT.md: contrato da simulação isolada de reversão e martingale no estilo H1M1.
- docs/FINANCIAL_ACCOUNTING.md: contabilidade explícita de trades fechados, semântica das métricas e persistência em JSONL.
- docs/FINANCIAL_BACKTEST_REPLAY.md: fronteira de callback entre o replay validado de candles e a contabilidade financeira.
- docs/HISTORICAL_REPLAY.md: contrato do CSV, runner guiado por cotações e ciclo de vida simulado do trade.
- docs/BACKTEST_CONSOLE.md: fluxo de ponta a ponta da exportação de ticks ao relatório de qualidade e à execução do backtest.
- docs/DEMO_ORDERS.md: worker de ordens MT5 somente para conta demo, guarda, executor e console; nenhuma estratégia ligada.
- docs/NEXT_STEPS_PROMPT.md: prompt de passagem com o trabalho restante separado pelo que precisa só do repositório, do terminal MT5 do usuário ou de fontes primárias da estratégia.
- docs/INTEGRATION_STATUS.md: o que está integrado, o que funciona, o que está pendente e o mapa de PRs abertos.

## Build e testes

    dotnet restore GOLD-ENGINE.slnx
    dotnet build GOLD-ENGINE.slnx -c Release
    dotnet test GOLD-ENGINE.slnx -c Release

O GitHub Actions roda restore, build e testes em todo push de branch e em todo pull request.

## Situação da versão (pesquisa v1)
- **Pronto para:** pesquisa e backtest histórico a partir de ticks exportados e metadados de símbolo da corretora, seja pelo console de backtest (só estratégias de teste do pipeline) ou com um callback de estratégia que *você* escreve no código.
- **Não está pronto para:** paper trading com dados ao vivo (não existe feed MT5/StockSharp ao vivo) nem qualquer trading real (a execução de ordens está fora do escopo).
- **Sem sinais de estratégia:** Fimathe retorna NoTrade e Costurada fica Pending até as regras serem validadas com fontes primárias.
- Veja `docs/INTEGRATION_STATUS.md` para a lista completa de pendências.

## Roteiro (onde continuar)
Situação em 12/12/2026: estratégias experimentais de backtest PCM/Donchian e skills do Gold Engine mergeadas no PR #52; existe execução de ordens somente em demo, com travas de segurança e nenhuma estratégia ligada. Detalhes e o prompt de continuação estão em `docs/NEXT_STEPS_PROMPT.md`.

1. **Só o repositório**
   - Feito: saídas por tick, exportação de ticks (com `--spec-out`), relatório de qualidade de ticks, agregação de ticks em candles e o console de backtest de ponta a ponta (`docs/BACKTEST_CONSOLE.md`).
   - Timeout de conexão MT5: feito no PR #44.
   - Grade de volume martingale: só se o `StopReversalSimulator` for ligado algum dia.
2. **Precisa do terminal MT5 demo do usuário (Windows)**
   - Exportar um dia de ticks com `--spec-out`, rodar `quality` e `run --strategy plumbing-test`, conferir os metadados do símbolo (incluindo `TickValueLoss` e a grade de volume) e a cobertura de ticks, e registrar as conclusões sem dados de conta.
3. **Precisa de fontes primárias da estratégia**
   - Fimathe continua NoTrade e Costurada continua Pending até as regras serem confirmadas com referências de aulas e gráficos, e então viram testes primeiro.


---

📡 Signals: [free trading signals — daily picks](https://194-242-56-10.sslip.io/m/gh)
