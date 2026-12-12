# EMA200 killzone experimental (regra real do BAKOME auditado)

Somente backtest. Não é o EA original, nenhum código do autor foi copiado e
nada está ligado a demo, conta real ou ordens.

## Origem

Auditoria do código-fonte público do BAKOME Gold Scalper feita em
16/12/2026. O README alegava estratégia ICT (Fair Value Gaps, Order Blocks,
varredura de liquidez, partial close, "1800+ linhas", PF 1,82 em
2024-2025). A auditoria encontrou: 612 linhas, partial close inexistente e
FVG/Order Blocks/liquidez/EMA H1 calculados sem entrar em nenhuma decisão.
Os parâmetros padrão batiam com o README, mas o efeito real não.

## Regra real implementada

- Janelas de entrada: 08-09h e 15-16h (hora do tick/servidor;
  parametrizável com `--ema200-window1-hour` e `--ema200-window2-hour`).
- EMA200 calculada sobre velas H4 fechadas, sem repaint: o fecho de um
  bloco H4 só entra na EMA quando o bloco seguinte começa.
- Preço acima da EMA200: compra. Abaixo: venda. Igual: não entra.
- Stop 2x ATR(14) do timeframe base, alvo 3x ATR, lote mínimo (0,01).
- Máximo de 10 trades por dia (parametrizável), spread máximo opcional.
- Uma posição por vez, como o restante do motor de backtest.

## Simplificações e limites

- Sem trailing stop, break-even, partial close nem limite diário de perda:
  o motor segura uma posição com stop/alvo fixos.
- Risco de 1% por trade do EA original vira lote fixo mínimo; a régua de
  julgamento usa lucro vs. drawdown máximo, não percentual de banca.
- Hora do servidor é a hora UTC dos ticks exportados; se o servidor da
  Hantec usar outro fuso, as janelas deslocam junto. Conferir antes de
  concluir qualquer coisa do resultado.
- Warmup: 200 fechos H4 levam cerca de 33 dias de mercado; esse trecho
  inicial dos 6 meses não opera.

## Régua (definida antes do resultado)

- Só fica viva com lucro líquido positivo **e** drawdown máximo menor que
  o lucro.
- Drawdown maior ou igual ao lucro: hipótese encerrada nesta forma, sem
  caçar parâmetro no mesmo período.
- Mesmo se passar, próximo passo seria validação fora da amostra/demo,
  nunca dinheiro real direto.

## Como rodar (6 meses de ticks, PowerShell)

```powershell
git fetch origin
git checkout feat/ema200-killzone-experimental
git pull --ff-only
dotnet run --project src/GoldEngine.Tools.Backtest -c Release -- run --ticks C:\gold-data\XAUUSD-6meses.ticks.csv --spec C:\gold-data\XAUUSD.spec.json --timeframe M5 --strategy ema200-killzone-experimental --ema200-max-spread 0.50 --slippage-ticks 1 --commission-per-lot 0 --tick-exits --trades-out C:\gold-data\ema200-killzone-trades.jsonl
```

## Resultado (17/12/2026, 6 meses de ticks Hantec, M5)

389 trades, líquido -37,97 USD, profit factor 0,9834, win rate 41,90%,
drawdown máximo 330,45 USD. Bruto +13,09 USD, spread custou 43,28 USD.
Pela régua definida antes do teste, hipótese encerrada nesta forma.
Henrique encerrou todos os testes do robô em 17/12/2026; este código fica
como registro do laboratório, só backtest, sem ligação a ordens.
