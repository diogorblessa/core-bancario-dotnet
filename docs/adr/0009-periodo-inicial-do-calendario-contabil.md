# 0009 — Período inicial do calendário contábil

- **Status:** Aceito
- **Data:** 2026-12-07

## Contexto

O [ADR 0005](0005-data-contabil-com-fechamento-mensal.md) define que os períodos fecham em ordem e nunca reabrem, mas não diz quando o calendário começa. Na prática, o primeiro fechamento aceitava qualquer mês já terminado, e a data contábil não tinha limite inferior.

A [auditoria da fase 1](../auditoria/2026-12-07-auditoria-fase-1.md) (BUG-002) reproduziu o problema:

- um depósito com data `0001-01-01` era aceito;
- `POST /periods/0001-01/close` funcionava como primeiro fechamento.

Como fechar é irreversível, uma única chamada ancorava o calendário no ano 1. Para fechar qualquer mês real, seria preciso fechar cerca de 24 mil meses em sequência. O relatório regulatório da fase 3 só é gerado para meses fechados, então a única saída seria editar o banco à mão.

## Decisão

**O calendário tem um período inicial fixo, `2026-01`, gravado pela migration `AddCalendarFirstPeriod`.**

- Nenhum lançamento pode ter data contábil anterior ao primeiro dia do período inicial: `422 entry.booking_date_before_calendar_start`.
- O primeiro fechamento só aceita o período inicial. Depois dele, só o mês seguinte ao último fechado. A regra fica em `AccountingCalendar.NextToClose`. Qualquer outro mês recebe `422 period.out_of_order`.
- Janeiro de 2026 dá quase um ano de histórico aos dados de demonstração, que precisam de uma carteira com vários meses ([ADR 0005](0005-data-contabil-com-fechamento-mensal.md)).

## Alternativas consideradas

- **Ancorar no lançamento mais antigo:** o calendário começaria no mês do primeiro lançamento. O início dependeria dos dados, e um único lançamento com data errada (o mesmo `0001-01-01`) ainda ancoraria o calendário no lugar errado.
- **Período inicial em configuração (`appsettings`):** muda sem deixar rastro no banco, e dois ambientes poderiam discordar sobre o mesmo ledger. O início é um fato dos dados contábeis, então fica junto deles, na tabela do calendário.
- **Endpoint para definir o início:** seria mais uma chamada irreversível, com o mesmo risco de ancorar errado, e mais um passo operacional.
- **Permitir reabrir períodos:** resolveria o erro de ancoragem, mas contradiz o ADR 0005. Um relatório de um mês fechado deixaria de ser reproduzível.

## Consequências

- Uma chamada errada não ancora mais o calendário: o pior caso é um `422`.
- Mudar o início exige uma migration nova. É uma operação deliberada, registrada no histórico do esquema.
- Lançamentos com data anterior a janeiro de 2026 são recusados. Os dados de demonstração começam nesse mês.
- Os testes de integração fecham períodos a partir do mesmo `2026-01` que a migration grava. Assim, eles também conferem o valor gravado pela migration.
