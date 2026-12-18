# 0006 — Saldo armazenado só nas contas de cliente

- **Status:** Aceito
- **Data:** 2026-11-24

## Contexto

O ledger tem dois tipos de conta:

- **contas de cliente** (depósitos, `4.1.1.NNNNNN`): cada uma é movimentada por um único cliente e não pode ficar com saldo negativo;
- **contas internas** (por exemplo, a conta de liquidação `1.1.2`): participam de **todas** as operações. Todo depósito e todo saque de qualquer cliente gera uma partida nelas.

Para garantir que um saque não deixe a conta negativa com requisições simultâneas, o saldo precisa ser lido e gravado de forma consistente. O projeto usa concorrência otimista com `rowversion` ([ADR 0002](0002-sql-server-como-banco.md)): se duas transações alteram a mesma linha, a segunda falha e tenta de novo.

## Decisão

**Só as contas de cliente guardam o saldo corrente**, numa coluna atualizada a cada lançamento e protegida por `rowversion`.

- O saldo das contas internas **não é armazenado**. Ele é calculado somando as partidas: débitos menos créditos ou o contrário, conforme a natureza da conta.
- No domínio, `Account.Apply` só altera o saldo em contas do tipo `CustomerDeposit`. Em contas internas, apenas valida que a conta está ativa.
- Contas internas não são alteradas depois de criadas, então nunca entram em conflito de concorrência.

## Alternativas consideradas

- **Saldo armazenado em todas as contas:** toda operação de qualquer cliente atualizaria a linha da conta de liquidação. Duas requisições paralelas de clientes diferentes colidiriam nessa linha, e uma delas teria de repetir a transação. Com volume, a conta interna vira um gargalo: é o problema conhecido como **hot account**.
- **Saldo sempre calculado, inclusive para clientes:** elimina a coluna de saldo, mas a regra "não pode ficar negativo" exigiria somar o histórico dentro de uma transação com bloqueio a cada saque. É mais lento e mais difícil de garantir sob concorrência.
- **Contas internas divididas em sub-contas (sharding):** reduz a disputa espalhando as partidas por várias linhas. Resolve a escala, mas é uma complexidade que o volume deste projeto não justifica.

## Consequências

- Requisições de clientes diferentes não disputam nenhuma linha. A concorrência otimista só atua onde há conflito real: dois saques na mesma conta de cliente.
- O saldo de uma conta interna custa uma consulta de soma, usada na conciliação e no relatório, que não estão no caminho de cada operação. Ela usa dois índices de cobertura, criados depois de uma medição com volume sintético (seção "Índices de leitura", que resolve o DEBT-004 da [auditoria da fase 1](../auditoria/2026-12-07-auditoria-fase-1.md)).
- Duas formas de obter saldo convivem: o campo armazenado (clientes) e o cálculo pelas partidas (internas e saldos em datas passadas). A conciliação da fase 2 confere que as duas formas batem.

## Índices de leitura

Medição de 2026-12-18 (fase 2), feita antes de a conciliação virar a primeira grande leitora destas consultas.

**Volume:** 100 mil lançamentos e 200 mil partidas, em 2 mil contas de cliente e 90 datas contábeis. Cada lançamento tem uma partida na conta de liquidação `1.1.2`, que fica com 100 mil partidas. As tabelas são heaps (chaves `NONCLUSTERED`).

**Método:** SQL Server 2025 num contêiner próprio, com o mesmo SQL parametrizado que o EF Core gera, `SET STATISTICS IO, TIME ON` e o plano de execução. O cache de planos é limpo antes de cada consulta, para cada uma ter o próprio plano.

**Índices criados** (migration `AddLedgerReadIndexes`):

- `IX_Postings_AccountId`, que já existia para a chave estrangeira, agora com `INCLUDE (Id, Side, Amount, JournalEntryId)`;
- `IX_JournalEntries_BookingDate`, com `INCLUDE (Id, RecordedAt, ExternalReference)`.

**Leituras lógicas** (`Postings` + `JournalEntries`):

| Consulta | Antes | Depois |
|---|---|---|
| Saldo em uma data (`asOf`), conta `1.1.2` | 2.223 + 1.368 | 1.008 + 657 |
| Saldo em uma data, conta de cliente | 53 + 293 | 4 + 292 |
| Extrato paginado, conta de cliente, página 1 | 53 + 212 | 4 + 212 |
| Extrato paginado, conta `1.1.2`, página 1 | 2.223 + 1.368 | 1.059 + 1.368 |
| Partidas de um dia, conta `1.1.2`, 200 linhas | 2.223 + 1.368 | 1.008 + 13 |

O que a medição mostrou:

- O índice em `JournalEntries(BookingDate)` **sem** `INCLUDE`, o candidato da auditoria, não foi usado por nenhuma consulta: o otimizador preferiu varrer a tabela a fazer uma busca por linha. Com as colunas incluídas, a consulta de um dia lê 13 páginas em vez de 1.368.
- O `INCLUDE` de `Postings` precisa do `Id`, porque o extrato e a consulta do dia ordenam por ele. Sem o `Id`, essas duas consultas continuavam varrendo a tabela.
- O custo é uma cópia das colunas incluídas em cada índice, mantida a cada lançamento. As partidas nunca mudam depois de gravadas, então essa manutenção acontece só no `INSERT`.

**Ponto aberto:** o extrato paginado usa o mesmo SQL para qualquer conta, e o SQL Server guarda um plano só (*parameter sniffing*). Se o plano for compilado para uma conta de cliente (poucas partidas), o extrato da `1.1.2` reaproveita esse plano e lê 406 mil páginas de `JournalEntries`, com ou sem os índices novos. Nenhum fluxo lê o extrato da `1.1.2` hoje: o gerador de extrato usa a consulta de um dia. Se isso mudar, as saídas são `OPTION (RECOMPILE)` nessa consulta ou um caminho próprio para as contas internas.
