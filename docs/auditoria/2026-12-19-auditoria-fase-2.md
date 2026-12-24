# Auditoria técnica — Fase 2 (Conciliação e mensageria)

> Auditoria feita ao fim da fase 2, antes de começar a fase 3. Primeiro os problemas foram encontrados e reproduzidos, sem mudar nada. Depois, cada correção entrou com um teste. As citações `arquivo:linha` referem-se ao **commit auditado**, não ao código atual. O que mudou desde então está em [Status das correções](#status-das-correções).

- **Commit auditado:** `e63b89c` (`main`, depois do PR #40). Toda citação arquivo:linha refere-se a ele.
- **Data:** 2026-12-19
- **Escopo:** o que mudou desde o fim da fase 1 (`078b849..e63b89c`, 165 arquivos, ~6.700 linhas de C#): outbox relay, consumidor com inbox, retry e DLQ, módulo e serviço de conciliação, upload do extrato, migrations, compose e testes. A auditoria da fase 1 não foi refeita.
- **Método:**
  - leitura do código novo, com prioridade para as garantias de entrega ([ADR 0010](../adr/0010-mensageria-com-rabbitmq-client.md)) e a extração do serviço ([ADR 0011](../adr/0011-extracao-da-conciliacao-para-servico-proprio.md));
  - ferramentas (seção "Linha de base");
  - testes de reprodução numa cópia descartável do repositório (ver o Apêndice);
  - falhas provocadas numa stack compose isolada: broker e serviço derrubados, `kill` com a trava da data presa, conexão fechada pelo painel, fila apagada durante o consumo;
  - revisão independente, que tentou refutar cada achado e trouxe um novo, o BUG-011.

**Critérios:** os mesmos da [auditoria da fase 1](2026-12-07-auditoria-fase-1.md): severidade (Crítica, Alta, Média, Baixa), status da evidência (Reproduzido, Inspeção, Risco potencial, Decisão documentada) e prioridade (P0 a P3). A numeração continua a dela: BUG-008 em diante, DEBT-011 em diante. O que o ADR 0010 lista em "O que mudaria em produção" (nó único, filas `classic`, um usuário, sem TLS) é decisão documentada.

## Status das correções

Todos os bugs e as duas dívidas foram corrigidos. Cada bug tem um teste que falhava antes da correção.

| ID | Status | O que mudou | Teste |
|---|---|---|---|
| BUG-008 | Corrigido | Migration `StoreReferencesAsUnicode`: as três colunas de referência passam a `nvarchar(100)`, como no ledger. Uma referência já gravada com `?` não tem como ser recuperada: só uma nova entrega do evento a regravaria | `ReconciliationEndpointTests.UnicodeReferences_AreKeptAndNotMatchedWithEachOther` |
| BUG-009 | Corrigido | O consumidor espera o fim da assinatura (`UnregisteredAsync`) ou o fechamento do canal (`ChannelShutdownAsync`) e então sai, e o laço que já existia reconecta e declara a fila de novo. A recuperação automática do cliente foi desligada para não disputar o mesmo canal ([ADR 0010](../adr/0010-mensageria-com-rabbitmq-client.md)) | `ConsumerTests.QueueDeletedWhileConsuming_ConsumerComesBack` |
| BUG-010 | Corrigido | A desserialização exige os campos obrigatórios e recusa `null` onde o contrato não aceita (`RespectRequiredConstructorParameters`, `RespectNullableAnnotations`). O consumidor também recusa `JournalEntryId` vazio, evento sem linhas, lado diferente de `Debit`/`Credit` e valor menor ou igual a zero. Tudo isso vai direto para a DLQ, como mensagem venenosa | `RetryAndDlqTests.IncompleteEvent_GoesToDlqImmediately` (6 casos) |
| BUG-011 | Corrigido | `LedgerItem.Create` apara a referência, como o parser já fazia com o extrato, e a migration `ReconcileByReference` apara as referências gravadas antes. A vírgula não tem como entrar num CSV sem aspas: virou limitação documentada no README | `LedgerItemTests.Create_WithSpacesAroundReference_TrimsIt` |
| DEBT-011 | **Resolvido** | Ver abaixo | Ver abaixo |
| DEBT-012 | **Resolvido** | `CoreBanking.Reconciliation.Service` entrou na regra "não depende do Ledger além dos Contracts", e `CoreBanking.Api` entrou na regra "não depende da conciliação". Uma mutação temporária (o `Api` na regra da conciliação) fez o teste falhar nos tipos do host, o que prova que a regra enxerga os hosts | `ModuleBoundaryTests` |

**DEBT-011, em três partes:**

- **Recálculo por referência.** Um item novo do ledger recalcula só o grupo da referência dele. O upload continua recalculando a data inteira. Para isso:
  - a chave de `ReconciliationResults` passou de `(Date, Position)` para `(Date, ExternalReference, Position)`, com a posição contada dentro da referência;
  - entraram os índices `(BookingDate, ExternalReference)` em `LedgerItems` e `(StatementDate, ExternalReference)` em `StatementLines`;
  - as colunas de referência ganharam a collation binária `Latin1_General_100_BIN2`. Com a collation padrão, que ignora maiúsculas, recalcular `PIX-1` também leria `pix-1`, que o `Reconciler` trata como outro grupo, e os dois grupos colidiriam na chave `(data, referência, posição 0)`.

  Testes: `RunReconciliationHandlerTests.RunForReference_*` e `ReconciliationEndpointTests.ReferencesDifferingOnlyInCase_AreSeparateGroups`.
- **Paginação.** `GET /reconciliations` aceita `page` e `pageSize`, com as mesmas regras e códigos do ledger. `summary` e o novo `totalItems` contam a data inteira, no banco. O upload responde com a primeira página. Testes: `GetReconciliationHandlerTests.Get_ReturnsTheRequestedPage_SummaryCountsAll`, `Get_InvalidPaging_Throws` e `ReconciliationEndpointTests.Get_IsPaged_SummaryCountsTheWholeDate`.
- **Limite de linhas.** O extrato aceita até 50.000 linhas; acima disso, `422 statement.too_many_lines`. Testes: `StatementCsvParserTests.LinesUpToTheLimit_AreAccepted`, `LinesAboveTheLimit_AreRejected` e `StatementEndpointTests.UploadTooManyLines_Returns422`.

A medição depois da correção achou mais um custo: a consulta carregava todas as linhas do extrato só para ler a data de envio, porque as linhas são uma coleção própria do extrato e vêm junto. Agora ela lê só a data.

**Medição na stack compose, antes e depois:**

| Operação | Auditoria (`e63b89c`) | Depois das correções |
|---|---|---|
| Upload do maior extrato aceito | 209.697 linhas (5 MB): 37,7 s, ~925 MiB no serviço | 50.000 linhas: 7,1 s, ~320 MiB |
| Depósito novo na data desse extrato | ~30 s por evento | 1,5 s do `POST` ao `Matched`, contando o ciclo de 1 s do relay |
| Consulta da data | 30 MB em 22 s, sem paginação | ~30 ms por página de 200 |

As duas migrations também foram aplicadas sobre um banco com dados da versão auditada. O resultado gravado continuou legível, com os mesmos status, e um depósito novo recalculou só a referência dele.

**Testes da seção D:**
- Os cenários 2, 5, 9 e 10 ganharam testes, além dos testes dos bugs (fila recriada e referência Unicode).
- O cenário 3 (dois relays) não ganhou teste: é decisão documentada, e a reprodução da auditoria já mediu o comportamento (Apêndice).
- A suíte passou de 289 para 318 testes.

**Revisão independente das correções.** Um segundo revisor leu a branch das correções e confirmou o recálculo por referência, a paginação, a reconexão do consumidor e que a validação estrita não recusa evento legítimo do ledger. Ele trouxe 4 pontos, todos corrigidos:

| Ponto | Correção | Teste |
|---|---|---|
| **Média.** O SQL Server ignora espaços no fim ao comparar e ao checar unicidade, em qualquer collation. Um item gravado antes da correção do BUG-011 com `'PIX-1 '` colidia com a linha `PIX-1` na chave nova, e todo upload da data respondia `500`. Com espaço no início, o item nunca casava | A migration `ReconcileByReference` apara as referências antigas antes de criar a chave | `ReconcileByReferenceMigrationTests.OldReferenceWithSpaces_IsTrimmed_AndTheMigrationGoesBackDown` (falhava com `500`) |
| **Baixa.** O `Down` da mesma migration falhava com duas referências na mesma data, porque as posições recomeçam em cada referência | O `Down` numera as posições de novo, por data, antes de recriar a chave antiga | O mesmo teste (falhava com chave duplicada) |
| **Baixa.** Depois do recálculo por referência, o teste do BUG-008 não relia mais as referências Unicode do banco | Um depósito Unicode depois do upload recalcula o grupo a partir do banco | `ReconciliationEndpointTests.UnicodeReferences_AreKeptAndNotMatchedWithEachOther` |
| **Baixa.** Com a recuperação automática do cliente desligada, nenhum teste cobria a conexão fechada pelo broker | — (o comportamento já estava certo) | `ConsumerTests.ConnectionClosedByBroker_ConsumerComesBack`. Uma mutação que impede o consumidor de perceber o fim da assinatura faz o teste falhar |

Ficou como está: a consulta lê o resumo e a página em duas leituras. Um upload que termine entre elas pode deixar as duas de versões diferentes até a próxima consulta.

---

## Linha de base

| Verificação | Resultado |
|---|---|
| `dotnet build -c Release` (warnings como erro) | 0 avisos, 0 erros |
| `dotnet format --verify-no-changes` | limpo |
| `dotnet test` (integração com Testcontainers: SQL Server e RabbitMQ) | 289/289 verdes |
| `dotnet list package --vulnerable --include-transitive` | nenhum pacote vulnerável |

**Limitações:**
- Não houve teste de carga além das medições do DEBT-011.
- Não há scanner de imagem, como na fase 1.

---

## SEÇÃO A — Resumo executivo

**Avaliação geral: sólida.**
- Nenhum achado cria, perde ou duplica dinheiro, e o ledger continua protegido.
- As garantias de entrega estão no banco e no broker, não em convenção.
- As falhas foram provocadas de propósito, e nenhuma mensagem se perdeu nem teve efeito em dobro:
  - queda entre publicar e marcar: a mensagem sai de novo com o mesmo `MessageId`;
  - falha depois de gravar no inbox: a transação desfaz a linha;
  - `kill` com a trava da data presa: a mensagem volta para a fila e é processada uma vez;
  - broker fora e serviço fora: tudo acumula e é entregue depois;
  - cópia de um evento já consumido: absorvida pelo inbox.

**Contagem:**
- Bugs: 0 Crítica, 0 Alta, 1 Média, 3 Baixa (seção B). Três reproduzidos e um por inspeção.
- Dívida técnica: 1 P2, 1 P3 (seção C).
- Vulnerabilidade de segurança confirmada: **nenhuma.**

**Principais riscos:**
1. **BUG-008:** referências fora do Latin-1 eram gravadas com `?` na conciliação. Duas referências diferentes podiam casar e esconder uma divergência.
2. **DEBT-011:** cada evento recalculava a data inteira. Com um extrato de 5 MB, cada evento levava ~30 s, e o consumidor processa um por vez, então todas as datas atrasavam.
3. **BUG-009:** com a fila apagada e recriada, o consumidor parava sem log e com o `/health/ready` verde. Isso acontece justamente na migração para quorum queues que o ADR 0010 descreve.

**Pontos positivos:**
- O inbox usa a chave primária como única checagem, e o erro 2627 só conta como duplicata quando cita `PK_ProcessedMessages`.
- O ack sai só depois do commit, e o relay só marca a mensagem depois da confirmação do broker.
- Retry e DLQ publicam a cópia antes do ack da original.
- A conciliação não tem caminho até a database do ledger: nem connection string, nem referência de projeto, nem chamada HTTP.
- O casamento é determinístico e não depende da ordem dos eventos, porque recalcula a partir do banco.
- O contrato do evento tem versão (`ledger.journal_entry_posted.v1`), e os casos de borda do CSV estão cobertos por testes.

**Achados e dívidas da fase 1:**
- **BUG-001 a BUG-006:** os testes das correções existem e passam. O BUG-007 era de documentação. O serviço novo manteve o `ThrowOnBadRequest`. Não houve regressão.
- **DEBT-003:** resolvido, confirmado. O relay lê por `Sequence` as mensagens com `ProcessedAt IS NULL`, o índice filtrado existe e a migration renomeia o `Type`.
- **DEBT-004:** resolvido, confirmado. A migration `AddLedgerReadIndexes` cria os índices.
- **DEBT-006:** resolvido, confirmado. `IdempotencyCleanup` apaga em lotes, em ordem, pelo índice `IX_IdempotencyRecords_CreatedAt`.
- **DEBT-008:** mantido como decisão documentada. O `HandlerRunner` não mudou na fase 2.
- **DEBT-001** continua aberto e é pré-requisito da fase 3, como a auditoria da fase 1 registrou. *Resolvido depois, no início da fase 3: a idempotência saiu do host para o módulo Ledger (teste `ModuleBoundaryTests.ApiErrorHandling_DoesNotUseLedgerPersistence`; ver a [auditoria da fase 1](2026-12-07-auditoria-fase-1.md#status-das-correções)).*

---

## SEÇÃO B — Bugs, vulnerabilidades e problemas encontrados

### BUG-008 — Referência gravada como `varchar` corrompe caracteres e pode casar referências diferentes

| Campo | Informação |
|---|---|
| Severidade | **Média** · Reproduzido |
| Problema | As três colunas de referência da conciliação eram `varchar(100)`. O ledger grava `nvarchar(100)`, e nem ele nem o parser do CSV restringem a referência a ASCII. Um caractere fora da página de código do banco vira `?`. |
| Arquivos | `src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure/Persistence/Configurations/LedgerItemConfiguration.cs:18`, `StatementConfiguration.cs:32` e `ReconciliationResultConfiguration.cs:22` (`.HasMaxLength(...).IsUnicode(false)`); o ledger em `src/Modules/Ledger/CoreBanking.Ledger.Infrastructure/Persistence/Configurations/JournalEntryConfiguration.cs:20` |
| Evidência | Depósito `PIX-日本` de 100,00 e linha de extrato `PIX-中国` de 100,00, na mesma data. As duas foram gravadas como `PIX-??` (`0x5049582D3F3F`). A resposta do upload mostrou `MissingInStatement` e `MissingInLedger`, porque o extrato ainda estava em memória (`EfStatementRepository.cs:12`). Depois de um depósito qualquer na mesma data, o `GET` passou a mostrar `PIX-??` como `Matched`. |
| Impacto | O casamento falso esconde uma divergência real. A referência gravada não tem como ser recuperada, e o resultado da data muda conforme o caminho que recalculou. Exige caracteres fora do cp1252: os acentos do português eram preservados. |
| Correção | Migration trocando as três colunas para `nvarchar(100)`, mais um teste com referência Unicode pelos dois caminhos (upload e consumidor). |

### BUG-009 — O consumidor não volta a consumir depois de um cancelamento pelo broker

| Campo | Informação |
|---|---|
| Severidade | **Baixa** · Reproduzido |
| Problema | O consumidor assinava a fila e esperava em `Task.Delay(Timeout.Infinite, ct)`. Nada tratava o cancelamento da assinatura nem o fechamento do canal. |
| Arquivos | `src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure/Messaging/JournalEntryPostedConsumer.cs:75-79` |
| Evidência | Com o serviço no ar, a fila `reconciliation.journal-entries` foi apagada e recriada. Resultado: `consumers 0`, a mensagem parada em *Ready*, nenhuma linha de log e `/health/ready` com `200`. Só um restart retomou o consumo. Uma conexão fechada à força pelo painel se recuperava sozinha: a recuperação automática do cliente cobre a conexão, não a assinatura. |
| Impacto | A conciliação para em silêncio até alguém reiniciar o serviço. As mensagens não se perdem: esperam na fila. O gatilho mais provável é a troca para quorum queue prevista no ADR 0010, que exige recriar a fila. Qualquer erro no nível do canal tem o mesmo efeito. |
| Correção | Tratar o cancelamento da assinatura e o fechamento do canal saindo da espera, para que o laço de reconexão que já existe reconecte e declare a topologia de novo. Teste: apagar a fila durante o consumo e ver o consumidor voltar. |

### BUG-010 — Evento incompleto não é tratado como mensagem venenosa

| Campo | Informação |
|---|---|
| Severidade | **Baixa** · Reproduzido |
| Problema | O consumidor só classificava como venenoso um corpo que não desserializasse. Um JSON válido com campos faltando passava. |
| Arquivos | `JournalEntryPostedConsumer.cs:158-169`; `src/Modules/Reconciliation/CoreBanking.Reconciliation.Application/LedgerItems/RegisterLedgerItemHandler.cs:14` e `:16` |
| Evidência | Corpo `{}` com `MessageId` e `Type` válidos: `ArgumentNullException`, tratada como falha transitória. Foram 3 tentativas em ~10 s até a DLQ, com `x-last-error: "Value cannot be null. (Parameter 'source')"`. Um evento sem `bookingDate` foi **aceito** e gravado com a data `0001-01-01`. Por inspeção: um `side` diferente de `"Debit"` (por exemplo `"debit"`) virava crédito sem aviso. |
| Impacto | O ADR 0010 diz que mensagem ilegível vai direto para a DLQ. Um evento incompleto gastava tentativas e chegava com um diagnóstico ruim, ou era aceito com valores padrão. Só o ledger produz o evento, então o risco depende de um bug ou de uma versão futura do produtor. |
| Correção | Desserialização estrita (campos obrigatórios e anotações de nulidade) e conferência do conteúdo antes do processador, para cair no ramo de mensagem venenosa. |

### BUG-011 — Referência com espaço nas pontas nunca casa (achado da revisão independente)

| Campo | Informação |
|---|---|
| Severidade | **Baixa** · Inspeção |
| Problema | O ledger guarda a referência como recebeu: `src/Modules/Ledger/CoreBanking.Ledger.Application/Deposits/DepositHandler.cs:15` só recusa a referência vazia. O parser do extrato apara cada campo: `Split(',', StringSplitOptions.TrimEntries)` em `src/Modules/Reconciliation/CoreBanking.Reconciliation.Application/Statements/StatementCsvParser.cs:74`. |
| Impacto | Um depósito `"PIX-1 "` contra a linha `PIX-1` gera `MissingInStatement` e `MissingInLedger` para sempre, sem erro. O mesmo vale para uma referência com vírgula, que o CSV sem aspas não consegue representar. É uma divergência falsa, não um casamento falso. |
| Correção | Aparar a referência no item da conciliação, que é o lado que compara, sem mudar o que o ledger grava. Documentar a vírgula como limitação. |

### Decisões documentadas (não são bugs)

- **Dois relays publicam tudo em dobro.** Com duas instâncias, 60 lançamentos geraram 120 entregas, e o inbox absorveu as cópias. O ADR 0010 aceita isso e limita a API a uma instância.
- **Sem autenticação nos endpoints novos.** Não objetivo declarado na especificação, como na fase 1.
- **Extrato só com cabeçalho substitui o anterior e esvazia a data.** Intencional e testado (`StatementCsvParserTests.HeaderOnly_IsEmptyStatement`), mas não estava no README.

---

## SEÇÃO C — Riscos de dívida técnica

### DEBT-011 — Cada evento recalcula a data inteira

| Campo | Informação |
|---|---|
| Prioridade | **P2** · Horizonte: curto |
| Componente | `src/Modules/Reconciliation/CoreBanking.Reconciliation.Infrastructure/Messaging/InboxJournalEntryPostedProcessor.cs:52`; `src/Modules/Reconciliation/CoreBanking.Reconciliation.Application/Reconciliations/RunReconciliationHandler.cs:26-27`; `GetReconciliationHandler.cs:15` |
| Evidência | Cada evento apagava e regravava todos os resultados da data, e o `GET` não paginava. Medido na stack compose: um extrato válido de 5 MB tem 209.697 linhas. O upload levou 37,7 s e deixou o serviço com ~925 MiB. Cada depósito seguinte na mesma data levou ~30 s. O `GET` da data devolveu 30 MB em 22 s. |
| Consequência | O custo por evento cresce com o tamanho da data, então o custo de um dia cresce com o quadrado do volume. O consumidor é sequencial, e uma data pesada atrasa todas as outras. **Risco potencial:** o upload segura a trava da data até o commit, e o timeout padrão dos comandos é 30 s. Um evento que espera mais que isso cai como falha transitória e gasta uma tentativa. Com extratos maiores, ele chegaria à DLQ sem defeito real. Falta medir onde exatamente o limite passa. |
| Refatoração | Recalcular só o grupo da referência afetada, paginar o `GET` e limitar as linhas por extrato. |

### DEBT-012 — Os testes de arquitetura não cobrem os hosts

| Campo | Informação |
|---|---|
| Prioridade | **P3** · Horizonte: antes do host da fase 3 |
| Componente | `tests/CoreBanking.ArchitectureTests/ModuleBoundaryTests.cs:11-14` e `:29-32` |
| Evidência | As regras verificam só os assemblies dos módulos. `CoreBanking.Api` e `CoreBanking.Reconciliation.Service` ficam de fora. |
| Consequência | O serviço poderia referenciar o `Ledger.Infrastructure` com os testes verdes. Hoje isso é atenuado pelo `Dockerfile` do serviço, que copia só o `Ledger.Contracts` e faria o build do compose no CI falhar. A fase 3 traz mais um host e mais um módulo. |
| Refatoração | Incluir os hosts nas regras. |

---

## SEÇÃO D — Testes ausentes ou insuficientes

**Matriz dos 11 cenários de entrega** (lido o corpo de cada teste, não só o nome):

| # | Cenário | Situação | Teste existente | Avaliação |
|---|---|---|---|---|
| 1 | Falha depois do commit e antes de publicar | Coberto | `OutboxRelayTests.BrokerDown_MessagesStayPendingAndArePublishedLater` | A mensagem fica pendente e sai no ciclo seguinte. |
| 2 | Relay reinicia entre publicar e marcar | **Lacuna** | — | Provado na reprodução: a mensagem sai de novo com o mesmo `MessageId`. |
| 3 | Duas instâncias do relay | Decisão documentada | — | Medido na reprodução: tudo em dobro, absorvido pelo inbox. |
| 4 | Mesma mensagem duas vezes, inclusive em paralelo | Coberto | `ConsumerTests.SameMessageTwice_CreatesOneLedgerItem`, `ConcurrentCopies_CreateOneLedgerItem` | No nível do processador, com o banco real. |
| 5 | Falha na persistência depois de receber | Parcial | `RetryAndDlqTests` (com processador falso) | Falta o processador real falhando depois do insert no inbox. |
| 6 | Broker fora e de volta | Parcial | `OutboxRelayTests.BrokerDown_…` | Lado do relay coberto. A reconexão do consumidor só foi conferida à mão. |
| 7 | Mensagem venenosa vai para a DLQ sem travar a fila | Parcial | `RetryAndDlqTests.PoisonMessage_GoesToDlqImmediately` | Falta o corpo `{}` e o evento sem data (BUG-010). |
| 8 | Falha transitória esgota as tentativas | Coberto | `RetryAndDlqTests.PersistentFailure_GoesToDlqAfter3Attempts` | — |
| 9 | Reprocessar a DLQ sem duplicidade | **Lacuna** | — | Conferido à mão. |
| 10 | Serviço reinicia no meio do processamento | **Lacuna** | — | Conferido à mão, com a trava presa e `kill`. |
| 11 | Serviço fora enquanto o ledger publica | Coberto | `ConsumerTests.PublishedEvent_IsConsumed` | A mensagem espera na fila até o consumidor subir. |

**Testes a escrever:**

| O que testar | Comportamento garantido | Tipo | Onde |
|---|---|---|---|
| Referência Unicode (BUG-008) | Gravada intacta, sem casar com outra | HTTP + processador | `ReconciliationEndpointTests` |
| Fila apagada durante o consumo (BUG-009) | O consumidor volta e consome | Integração com RabbitMQ | `ConsumerTests` |
| Evento incompleto (BUG-010) | DLQ na hora, sem chamar o processador | Integração com RabbitMQ | `RetryAndDlqTests` |
| Referência com espaço (BUG-011) | Aparada no item | Unitário | `LedgerItemTests` |
| Relay cai depois de publicar (cenário 2) | Mesmo `MessageId` publicado de novo | Integração | `OutboxRelayTests` |
| Falha depois do inbox (cenário 5) | Nada fica gravado, e o retry processa | Integração | `ConsumerTests` |
| Cópia republicada da DLQ (cenário 9) | Nenhum item novo, nada volta para a DLQ | Integração com RabbitMQ | `ConsumerTests` |
| Parada no meio da mensagem (cenário 10) | Reentrega e um item só | Integração com RabbitMQ | `ConsumerTests` |

---

## SEÇÃO E — Plano de correção e evolução

**P0:** nada.

**P1:**

| Ação | Depende de |
|---|---|
| BUG-008: `nvarchar(100)` nas três colunas, com teste Unicode | — |

**P2:**

| Ação | Depende de |
|---|---|
| BUG-010: contrato estrito, com os testes de evento incompleto | — |
| BUG-009: reconectar quando a assinatura ou o canal caírem, com o teste da fila recriada | Antes de qualquer migração para quorum queue |
| Testes dos cenários 2, 5, 9 e 10 | — |
| DEBT-011: recálculo por referência, paginação e limite de linhas | BUG-008 (mexe nas mesmas tabelas) |

**P3:**

| Ação | Depende de |
|---|---|
| BUG-011: regra de normalização da referência | Decisão sobre qual lado apara |
| DEBT-012: hosts nos testes de arquitetura | Antes do host da fase 3 |
| README: o extrato só com cabeçalho esvazia a data | — |

---

## SEÇÃO F — Conclusão

1. **As garantias de entrega são reais ou dependem de convenção?** São reais. Cada uma é aplicada por um mecanismo, não por disciplina:
   - a chave primária do inbox impede o efeito duplo;
   - a confirmação do broker vem antes da marca no outbox;
   - o ack vem depois do commit;
   - a cópia para retry ou DLQ é publicada antes do ack.

   A única convenção é rodar **uma** instância da API, e ela está documentada. Com duas, o tráfego dobra, mas o inbox absorve as cópias.
2. **O Ledger continua protegido?** Sim:
   - a conciliação não tem connection string, referência de projeto nem chamada HTTP para o ledger;
   - a fase 2 tocou o ledger só no outbox, nos índices, na limpeza da idempotência e na rota por código, que só expõe contas internas;
   - os testes dos bugs da fase 1 continuam verdes.
3. **A fase 2 pode continuar marcada como concluída?** Sim. Não há achado Crítico nem Alto. O BUG-008 é o primeiro a corrigir, porque afeta o resultado da conciliação.
4. **A fase 3 pode começar?** Sim, do lado da fase 2. O pré-requisito que resta é o DEBT-001 da fase 1: tirar a idempotência do host HTTP.
5. **As três primeiras correções:** BUG-008, BUG-010 e BUG-009.

---

## Apêndice — Reproduções e falhas provocadas

Os testes de reprodução foram escritos numa cópia descartável do commit auditado:

| Reprodução | Resultado em `e63b89c` | Teste na suíte |
|---|---|---|
| R1: o `SaveChanges` do relay falha depois do publish | a mensagem saiu de novo com o mesmo `MessageId` (comportamento esperado, sem teste) | `OutboxRelayTests.SaveFailsAfterPublish_SameMessageIdIsPublishedAgain` |
| R2: dois relays ao mesmo tempo | 60 lançamentos, 120 entregas (decisão documentada) | — |
| R3: falha depois do insert no inbox, e um 2627 numa chave que não é a do inbox | a transação desfez a linha; o 2627 de outra chave não contou como duplicata | `ConsumerTests.SaveFailsAfterInboxRow_NothingIsKeptAndRetryProcessesIt` |

**Falhas provocadas na stack compose isolada:**

| Falha | Resultado |
|---|---|
| Broker parado e religado com lançamentos sendo feitos | As mensagens ficaram pendentes no outbox e saíram quando o broker voltou |
| Serviço de conciliação parado enquanto o ledger publicava | As mensagens esperaram na fila e foram consumidas quando o serviço voltou |
| `kill` no serviço com a trava da data presa por outra transação | A mensagem voltou para a fila e gerou um item só |
| Conexão do consumidor fechada pelo painel | Recuperada sozinha |
| Fila apagada e recriada com o serviço no ar | O consumidor parou em silêncio (BUG-009) |
| Cópia de um evento já consumido publicada de novo | Absorvida pelo inbox |

Depois das correções, os cenários 5, 9 e 10 viraram testes automáticos: `ConsumerTests.SaveFailsAfterInboxRow_NothingIsKeptAndRetryProcessesIt`, `ProcessedMessageRepublishedFromDlq_IsSkipped` e `StoppedMidMessage_MessageIsRedeliveredAndProcessedOnce`.
