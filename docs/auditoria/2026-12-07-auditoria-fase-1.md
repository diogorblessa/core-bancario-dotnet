# Auditoria técnica — Fase 1 (Ledger)

> Auditoria feita ao fim da fase 1, antes de documentar a fase como concluída. Primeiro os problemas foram encontrados e reproduzidos, sem mudar nada. Depois, cada correção entrou com um teste que falhava antes dela. As citações `arquivo:linha` referem-se ao **commit auditado**, não ao código atual. O que mudou desde então está em [Status das correções](#status-das-correções).

- **Commit auditado:** `e2c2c69` (`main`, depois do PR #19). Toda citação arquivo:linha refere-se a ele.
- **Data:** 2026-12-07
- **Escopo:** módulo Ledger (Domain, Application, Infrastructure, Contracts), host `CoreBanking.Api`, migrations, compose, Dockerfile e CI.
- **Método:**
  - leitura integral do código de produção (~2.100 linhas, sem contar as migrations);
  - ferramentas (seção "Linha de base");
  - testes de reprodução numa cópia descartável do repositório, depois incorporados à suíte (ver o Apêndice);
  - sondagens HTTP numa stack compose isolada em ambiente `Production`;
  - revisão independente, que tentou refutar cada achado e trouxe um novo, o BUG-003.

**Status da evidência:**
- **Reproduzido:** um teste ou uma requisição mostra o defeito.
- **Inspeção:** o caminho de código é inequívoco, mas não foi executado.
- **Risco potencial:** depende de uma condição não verificada.
- **Decisão documentada:** coberto por ADR ou pela especificação do projeto. Não conta como bug.

**Severidade:**

| Severidade | Critério |
|---|---|
| Crítica | Cria ou perde dinheiro, ou persiste estado contábil inválido, por um caminho comum. |
| Alta | O mesmo dano, mas dependente de uma corrida ou falha; ou violação de uma garantia escrita em ADR. |
| Média | Contrato errado num caminho financeiro, ou regra com lacuna irreversível. |
| Baixa | Erro de borda, de documentação ou de qualidade. |

**Prioridade das ações:**
- **P0:** risco crítico.
- **P1:** confiabilidade ou arquitetura que afeta a fase 1 ou bloqueia a fase seguinte.
- **P2:** manutenção e qualidade.
- **P3:** otimização futura.

## Status das correções

Todos os bugs foram corrigidos, cada um com um teste que reproduzia o defeito antes da correção. Das dívidas técnicas, as duas que cabiam na fase 1 foram resolvidas. As demais foram para a fase em que passam a importar, e o status abaixo mostra as que já foram resolvidas depois.

| ID | Status | O que mudou | Teste |
|---|---|---|---|
| BUG-001 | Corrigido | `Money.MaxStoredAmount` (o máximo de `decimal(19,2)`), conferido no valor de cada partida (`JournalEntry`) e no novo saldo (`Account.Apply`): `422 money.out_of_range` | `JournalEntryTests.Create_AmountAboveMaxStored_Throws`, `AccountTests.Apply_BalanceAboveMaxStored_Throws`, `PostingEndpointTests.Post_DepositAboveMaxStored_Returns422WithCode` |
| BUG-002 | Corrigido | Período inicial `2026-01` gravado por migration; o primeiro fechamento só aceita esse período, e datas anteriores recebem `422 entry.booking_date_before_calendar_start` ([ADR 0009](../adr/0009-periodo-inicial-do-calendario-contabil.md)) | `AccountingCalendarTests` (3 testes novos), `PostingEndpointTests.Post_DepositBeforeCalendarStart_Returns422WithCode` |
| BUG-003 | Corrigido | `EndDate` calculado pelo número de dias do mês. Recusar `9999-12` no `Parse` mostrou-se desnecessário: `Next()` só é chamado sobre o último mês fechado, e dezembro de 9999 não fecha antes de terminar | `AccountingPeriodTests.EndDate_InDecember9999_IsLastDayOfTheMonth`, `PeriodEndpointTests.Get_PeriodDecember9999_AfterAClose_Returns200Open` |
| BUG-004 | Corrigido | Coluna `Key` com collation binária `Latin1_General_100_BIN2`; a migration recria a chave primária, porque o SQL Server não muda a collation de uma coluna de chave ([ADR 0007](../adr/0007-idempotencia-por-chave-na-mesma-transacao.md)) | `IdempotencyTests.KeysDifferingOnlyInCase_AreDifferentKeys` |
| BUG-005 | Corrigido | O handler recusa página cujo deslocamento não cabe em `int`: `422 query.invalid_page` | `GetAccountEntriesHandlerTests.GetEntries_PageBeyondIntRange_Throws`, `AccountEndpointTests.Get_EntriesWithPageBeyondIntRange_Returns422WithCode` |
| BUG-006 | Corrigido | `ThrowOnBadRequest` ligado em todos os ambientes e `BadHttpRequestException` mapeada no `LedgerExceptionHandler`. O código ficou `request.invalid` em vez do `request.invalid_body` proposto, porque a mesma exceção cobre um tipo de conteúdo errado (`415`), não só o corpo | `RequestErrorTests` (Development e Production) |
| BUG-007 | Corrigido | O ADR 0006 descreve o índice que existe de fato. Na fase 2, o DEBT-004 criou os índices de cobertura e o ADR passou a trazer a medição | — |

| ID | Status |
|---|---|
| DEBT-001 | **Resolvido** no início da fase 3, antes do módulo de crédito. O `IdempotentExecutor` (trava da chave, replay, operação e registro da chave no mesmo commit, com até 3 tentativas) saiu do host para o `Ledger.Infrastructure` e não conhece `HttpContext`. O `HandlerRunner` da API virou um adaptador: lê o header e escreve a resposta. O serviço de lançamento usado pelo Credit (`ILedgerPostingService`) passa pelo mesmo executor ([ADR 0012](../adr/0012-integracao-credit-ledger-por-idempotencia.md)). Os testes HTTP de idempotência, concorrência e logs passaram sem mudança. Testes: `ModuleBoundaryTests.ApiErrorHandling_DoesNotUseLedgerPersistence` (falhava enquanto o host usava o `LedgerDbContext`), `IdempotentExecutorTests`. |
| DEBT-002 | **Resolvido.** Logs com `[LoggerMessage]`, em JSON e com escopos. A chave de idempotência é um escopo de toda a operação, então o log do lançamento (`JournalEntryId`) sai junto da chave, do `RequestId` e do `TraceId`. O mesmo `TraceId` volta ao cliente no `traceId` de qualquer ProblemDetails. Commit, replay, conflito e rejeição (com o `code`) são registrados. Testes: `LoggingTests`. |
| DEBT-003 | **Resolvido** na fase 2, antes do relay. Uma migration adiciona `Sequence` (`bigint IDENTITY`), `Attempts`, `LastError` e o índice filtrado `IX_OutboxMessages_Pending` (`WHERE [ProcessedAt] IS NULL`), e renomeia o `Type` das mensagens antigas para `ledger.journal_entry_posted.v1`. Uma precisão sobre a refatoração proposta: o `IDENTITY` também é atribuído antes do commit, então uma marca d'água por sequência pularia mensagens do mesmo jeito. O que impede a perda é o relay ler as pendentes (`ProcessedAt IS NULL`), sem marca d'água. A sequência dá uma ordem sem empates e que não depende do relógio, mas a ordem de publicação entre transações concorrentes continua sem garantia, por isso o evento é autocontido (o estorno leva a referência externa do original). Testes: `OutboxTests`. |
| DEBT-004 | **Resolvido** na fase 2, com medição em 200 mil partidas registrada no [ADR 0006](../adr/0006-saldo-armazenado-so-em-contas-de-cliente.md) (seção "Índices de leitura"). A migration `AddLedgerReadIndexes` cria `Postings(AccountId) INCLUDE (Id, Side, Amount, JournalEntryId)` e `JournalEntries(BookingDate) INCLUDE (Id, RecordedAt, ExternalReference)`. O candidato da auditoria sem `INCLUDE` na data foi medido e o otimizador não o usou. As tabelas continuam heaps: trocar a chave clusterizada exige escolher uma chave sequencial e fica fora do escopo. A medição também achou um *parameter sniffing* no extrato da conta de liquidação, registrado no ADR como ponto aberto. |
| DEBT-005 | **Resolvido** no início da fase 4, junto com o DEBT-007. A migration `AddIntegrityChecks` cria três `CHECK` constraints: `CK_Postings_Amount_Positive` (`Amount > 0`), `CK_Postings_Side` (`Side` escrito exatamente `Debit` ou `Credit`; a comparação é binária porque a collation do banco não diferencia maiúsculas) e `CK_Accounts_CustomerBalance_NonNegative` (saldo `>= 0` nas contas de cliente; as internas não guardam saldo, pelo [ADR 0006](../adr/0006-saldo-armazenado-so-em-contas-de-cliente.md)). A imutabilidade vem da permissão: o papel `ledger_writer`, do login da API, tem `DENY UPDATE, DELETE` em `JournalEntries` e `Postings`, que vence o `GRANT` do schema. Testes: `CheckConstraintTests` e `DatabasePermissionTests` do ledger. |
| DEBT-006 | **Resolvido** na fase 2. Retenção de 7 dias definida no [ADR 0007](../adr/0007-idempotencia-por-chave-na-mesma-transacao.md). Uma migration cria o índice `IX_IdempotencyRecords_CreatedAt`, e o `BackgroundService` `IdempotencyCleanup` apaga os registros vencidos em lotes de 1.000, na subida da API e depois a cada hora. Testes: `IdempotencyCleanupTests`. |
| DEBT-007 | **Resolvido** no início da fase 4, antes do deploy na AWS. Um serviço `db-init` roda `db/init/init.sql` como `sa` e cria dois logins por database: o do migrator, `db_owner` só da própria database, e o da aplicação, que só lê e grava dados: `core_banking_api` nos schemas `ledger` e `credit`, e `reconciliation_service` no schema `reconciliation`. As permissões ficam em papéis (`ledger_writer`, `credit_writer` e `reconciliation_writer`), com o `GRANT` e o `DENY` dados pelas migrations. O script cria as databases, os logins, os usuários e os papéis que faltarem, e coloca cada usuário no seu papel. Os papéis da aplicação também não gravam no `__EFMigrationsHistory`, onde o migrator registra o que já aplicou. As fixtures de teste rodam o mesmo script e sobem a API e o serviço com os logins deles, então a suíte inteira roda sem `sa` na aplicação. Testes: `DatabasePermissionTests` do ledger, do crédito e da conciliação. |
| DEBT-008 | Mantido como decisão documentada (ADR 0008). Revisto na fase 2 se a taxa de `409` importar. |
| DEBT-009 | **Resolvido** no ADR 0008. A origem foi identificada: o EF Core ligava `READ_COMMITTED_SNAPSHOT` quando ele mesmo criava o banco. Desde a fase 4, quem cria as databases é o `db-init`, que liga a opção ao criá-las, e o teste `InitScript_TurnsOnReadCommittedSnapshot` confere o estado. A correção continua sem depender dessa opção. |
| DEBT-010 | **Resolvido** no início da fase 4. As imagens do compose e dos Dockerfiles levam o digest ao lado da tag: o SQL Server numa CU específica da 2025 (`2025-CU11-GDR1-ubuntu-24.04`), o RabbitMQ na `4.4.1-management` e as bases do .NET na versão do SDK do `global.json` (`sdk:10.0.404`, `runtime` e `aspnet` `10.0.15`). As Actions levam o SHA do commit. O `scripts/check-pinned.sh` roda no CI, falha com qualquer referência sem digest ou sem SHA e confere que as fixtures de teste e o `db/Dockerfile` usam as mesmas imagens do compose. O Dependabot abre PRs semanais para NuGet, Docker, compose e Actions; a CU do SQL Server ele não compara, então a troca de CU é manual. |

**Testes da seção D:** todos escritos. Além dos testes de cada bug, foram incorporados os cenários de transferências cruzadas em paralelo e de encerramento disputando com depósitos, com a invariante "saldo armazenado = soma das partidas". Também foram cobertos a ausência de evento no rollback do runner, o evento de estorno e a transferência recusada. A suíte passou de 147 para 172 testes.

---

## Linha de base

| Verificação | Resultado |
|---|---|
| `dotnet build -c Release` (warnings como erro) | 0 avisos, 0 erros |
| `dotnet format --verify-no-changes` | limpo |
| `dotnet test -c Release` | 147/147 verdes |
| 20 testes de concorrência e idempotência × 10 execuções | 200/200 verdes, nenhuma instabilidade |
| Analisadores `AnalysisMode=Recommended` (só código de produção) | 2 avisos menores: CA1036 (`Money` sem `<=`/`>=`) e CA1859 (`IdempotencyFilter.BadRequest`) |
| `dotnet list package --vulnerable --include-transitive` | nenhum pacote vulnerável |
| `dotnet list package --deprecated` | nenhum |
| `dotnet list package --outdated` | só a linha 11.x (descartada pelo ADR 0004) e um patch do xunit (4.0.3 → 4.0.4) |
| `dotnet ef migrations has-pending-model-changes` | sem drift |
| Configuração do banco (teste e compose) | `READ_COMMITTED_SNAPSHOT` ligado, collation `SQL_Latin1_General_CP1_CI_AS` |

**Limitações:**
- Não há scanner de imagem (Trivy etc.).
- Não foi feito teste de carga: o desempenho foi avaliado pelo DDL e pelas consultas.
- Os alertas do GitHub (Dependabot) não foram consultados.

---

## SEÇÃO A — Resumo executivo

**Avaliação geral: boa e defensável.** Não há nota numérica. A avaliação usa quatro critérios:
1. existe algum caminho que crie ou perca dinheiro, ou desbalanceie o ledger?
2. as garantias escritas nos ADRs se sustentam sob concorrência real?
3. os defeitos encontrados corrompem dados ou só devolvem o erro errado?
4. a estrutura aguenta as fases 2 e 3 sem reescrita?

- Para (1) e (2), **nenhum problema foi encontrado.**
  - A partida dobrada é garantida na fábrica de `JournalEntry`.
  - A conta de cliente tem `rowversion`.
  - O estorno único é garantido por um índice filtrado.
  - A idempotência usa trava (`sp_getapplock`) mais chave primária.
  - O outbox é gravado na mesma transação.
  - O calendário usa as dicas `HOLDLOCK`/`UPDLOCK`.
  - Isso resistiu a 10 execuções seguidas dos testes paralelos e a 2 cenários novos da auditoria: transferências cruzadas A↔B e encerramento de conta disputando com depósitos. Em todos, o saldo armazenado bateu com a soma das partidas.
- Para (3): os 7 defeitos encontrados são de **borda de entrada, regra de calendário ou documentação**. Nenhum grava estado inválido, porque a transação é desfeita.
- Para (4): a estrutura aguenta, com 3 ajustes P1 antes das fases 2 e 3.

**Contagem:**
- Bugs: 0 Crítica, 0 Alta, 2 Média, 5 Baixa (seção B). Todos reproduzidos, menos o BUG-007, que é de documentação.
- Dívida técnica: 3 P1, 4 P2, 3 P3 (seção C).
- Vulnerabilidade de segurança confirmada: **nenhuma.**

**Principais riscos:**
1. **BUG-002:** o primeiro fechamento de período aceita qualquer mês passado, e o fechamento é irreversível. Uma chamada a `0001-01` obriga a fechar cerca de 24 mil meses em sequência.
2. **BUG-001:** um valor acima de `decimal(19,2)` vira `500`. Isso vale também para um saldo que estoura o limite pela soma de depósitos válidos.
3. **DEBT-001:** a idempotência mora na camada HTTP. A fase 3 exige chamar o Ledger dentro do processo, com a mesma garantia.
4. **DEBT-002:** não há logs da aplicação nem correlação entre requisição, lançamento e evento. A especificação do projeto prevê logs estruturados.

**Pontos positivos:**
- TDD consistente: 147 testes, com integração contra SQL Server real.
- Nenhum `sync-over-async` (`.Result`, `.Wait()`, `Task.Run`); `CancellationToken` propagado em todas as chamadas.
- Repositórios `internal`, `Domain` sem pacotes, `Contracts` sem dependências.
- SQL bruto sempre parametrizado.
- Erros com `ProblemDetails` e `code` estável.
- Um `500` em Production não vaza detalhes internos.
- Containers sem root; CI com `permissions: contents: read` e smoke test.
- ADRs explicam as alternativas descartadas.

**Módulos que merecem atenção:**
- calendário contábil (`Domain/Periods`);
- a fronteira entre o host e a idempotência (`Api/ErrorHandling/HandlerRunner.cs`);
- o outbox, antes do relay.

**Aderência ao monólito modular:** alta.
- O grafo de projetos segue a especificação do projeto, sem ciclos.
- O schema `ledger` é isolado, incluindo `__EFMigrationsHistory`.
- O único acoplamento indevido é o host acessando o `LedgerDbContext` (DEBT-001).

**Principais recomendações:**
- Antes de documentar a fase 1 (README e exemplos HTTP), corrigir BUG-001 a BUG-007. Os códigos de erro novos entram no README.
- No início da fase 2, resolver DEBT-002 e DEBT-003.
- Antes da fase 3, resolver DEBT-001.

---

## SEÇÃO B — Bugs, vulnerabilidades e problemas encontrados

### BUG-001 — Valor acima da precisão da coluna vira 500

| Campo | Informação |
|---|---|
| Severidade | **Média** · Reproduzido |
| Problema | `Money` aceita qualquer `decimal` não negativo com até 2 casas. A coluna é `decimal(19,2)`, com máximo de 99.999.999.999.999.999,99. O valor passa por todas as regras e estoura no `SaveChanges`. |
| Arquivos | `src/Modules/Ledger/CoreBanking.Ledger.Domain/Money.cs:11-24`; `src/Modules/Ledger/CoreBanking.Ledger.Domain/Accounts/Account.cs:63-70`; `src/Modules/Ledger/CoreBanking.Ledger.Infrastructure/Persistence/LedgerDbContext.cs:43`; `.../Persistence/EfUnitOfWork.cs:22-40` |
| Evidência | `POST /deposits` com `amount: 100000000000000000` devolve `500`, com `DbUpdateException → ArgumentException: Valor de parâmetro '100000000000000000,00' está fora do intervalo`. Teste `R1_DepositAboveColumnPrecision_IsRejectedAs422` falhou com `Expected: UnprocessableEntity, Actual: InternalServerError`. |
| Impacto | Nenhum dado é corrompido, porque a transação é desfeita. Mas uma operação financeira responde com o contrato errado (`500` em vez de `422`). A revisão independente notou que o mesmo vale para o **saldo**: depósitos válidos podem somar além do limite em `Account.Apply`. |
| Correção | 1) Criar uma constante de máximo armazenável no domínio. 2) Validar o máximo em `JournalEntry` (`Build`, valor de cada partida) e em `Account.Apply` (novo saldo), com `DomainException("money.out_of_range")` → `422`. **Não** validar em `Money.Of`: o total da conta de liquidação passa por `Money.Of` em `EfAccountRepository.cs:35`, pode legitimamente ficar acima do limite e viraria `422` numa leitura. 3) Testes em `JournalEntryTests`, `AccountTests` e `PostingEndpointTests`. |

### BUG-002 — Calendário sem âncora: o primeiro fechamento aceita qualquer mês passado

| Campo | Informação |
|---|---|
| Severidade | **Média** · Reproduzido (HTTP, Production) |
| Problema | Com `LastClosed` nulo, a regra "fechar em ordem" não se aplica: qualquer mês terminado pode ser o primeiro fechamento, e fechar é irreversível. Também não há limite inferior para `BookingDate`. Nem o ADR 0005 nem a especificação definem quando o calendário começa. |
| Arquivos | `src/Modules/Ledger/CoreBanking.Ledger.Domain/Periods/AccountingCalendar.cs:10-20` (`EnsureCanBook`), `:23-41` (`Close`; a checagem de ordem fica na linha 30 e só roda com `LastClosed` preenchido) |
| Evidência | Na stack isolada: `POST /deposits` com `bookingDate: "0001-01-01"` devolve `201`; `POST /periods/0001-01/close` (primeiro fechamento) devolve `200 {"period":"0001-01","isClosed":true}`. |
| Impacto | Uma única chamada (sem autenticação, qualquer cliente) ancora o calendário no ano 1. Lançar continua funcionando, porque as datas seguintes ficam abertas. Mas fechar qualquer mês real exige cerca de 24.300 fechamentos em sequência. Na fase 3, o relatório só é gerado para meses fechados. A única saída é editar o banco manualmente. |
| Correção | Exige uma decisão de produto (quando o calendário começa) e a atualização do ADR 0005. Proposta: um período inicial do calendário (seed na migration, por exemplo o mês de implantação). O primeiro fechamento só aceita esse período, e `EnsureCanBook` recusa datas anteriores ao início com `entry.booking_date_before_calendar_start`. Arquivos: `AccountingCalendar.cs`, `AccountingCalendarConfiguration.cs` mais uma migration, ADR 0005, `AccountingCalendarTests` e `LedgerScope.NextPeriodToCloseAsync`, onde os testes hoje começam em `2000-01`. |

### BUG-003 — Período `9999-12` gera 500 (achado da revisão independente)

| Campo | Informação |
|---|---|
| Severidade | **Baixa** · Reproduzido |
| Problema | `EndDate` calcula `StartDate.AddMonths(1)`. Para dezembro de 9999 isso passa de `DateOnly.MaxValue` e lança `ArgumentOutOfRangeException`, que não está mapeada. |
| Arquivos | `src/Modules/Ledger/CoreBanking.Ledger.Domain/Periods/AccountingPeriod.cs:19` (e `Next()` na linha 33); quem chama: `AccountingCalendar.cs:35,43`, `GetAccountingPeriodHandler.cs:14` |
| Evidência | Na stack isolada, com um período já fechado: `GET /periods/9999-12` e `POST /periods/9999-12/close` respondem `500`. No log: `System.ArgumentOutOfRangeException: The added or subtracted value results in an un-representable DateTime. (Parameter 'months')`. |
| Impacto | Contrato errado (`500`) para uma entrada absurda. Sem efeito nos dados. |
| Correção | `EndDate => new(Year, Month, DateTime.DaysInMonth(Year, Month))`, e `AccountingPeriod.Parse` recusa `9999-12` com `period.invalid_format`, porque `Next()` também não é representável. Teste em `AccountingPeriodTests`. |

### BUG-004 — Chaves de idempotência que diferem só em maiúsculas e minúsculas viram a mesma chave

| Campo | Informação |
|---|---|
| Severidade | **Baixa** · Reproduzido (a variante de replay foi confirmada por inspeção) |
| Problema | A chave primária e o `FindAsync` usam a collation do banco, que não diferencia maiúsculas de minúsculas (CI). A trava `sp_getapplock` diferencia. |
| Arquivos | `.../Persistence/Configurations/IdempotencyRecordConfiguration.cs:17-18`; `.../Repositories/EfIdempotencyStore.cs:14,31`; `src/Hosts/CoreBanking.Api/ErrorHandling/HandlerRunner.cs:69-72` |
| Evidência | O teste `R2_KeysDifferingOnlyInCase_AreDifferentKeys` falhou: um depósito com `Audit-Key-…` e outro, de corpo diferente, com a mesma chave em minúsculas → `422 idempotency.key_reuse_mismatch`. Com o **mesmo** corpo, o segundo pedido é tratado como replay e **não é executado**: a resposta vem com `Idempotent-Replayed: true`. |
| Impacto | Exige um cliente que gere chaves diferentes só na caixa, o que é raro com UUIDs. Não há lançamento duplicado: a chave primária e o retry seguram. Mas duas cópias concorrentes com caixas diferentes não são serializadas pela trava, e uma delas pode devolver um `422` de regra de negócio em vez de replay. É exatamente o caso que o ADR 0007:33 diz evitar. |
| Correção | Coluna `Key` com collation binária: `.UseCollation("Latin1_General_100_BIN2")`, mais uma migration. Assim a chave primária, a busca e a trava ficam todas sensíveis à caixa. Teste em `IdempotencyTests`. |

### BUG-005 — Paginação do extrato estoura `int` e vira 500

| Campo | Informação |
|---|---|
| Severidade | **Baixa** · Reproduzido |
| Problema | O handler só confere `page >= 1`. `(page - 1) * pageSize` estoura `int` e gera um `OFFSET` negativo. |
| Arquivos | `src/Modules/Ledger/CoreBanking.Ledger.Application/Queries/GetAccountEntriesHandler.cs:12-20`; `.../Repositories/EfJournalEntryRepository.cs:31` |
| Evidência | `GET /accounts/{id}/entries?page=2147483647&pageSize=200` → `500`, com `SqlException: The offset specified in a OFFSET clause may not be negative.` O teste `R3_HugePage_IsNot500` falhou com `Got 500`. |
| Impacto | `500` numa consulta, a partir de cerca de 10,7 milhões de páginas. |
| Correção | No handler, recusar `query.Page > int.MaxValue / query.PageSize` com `query.invalid_page` → `422`. Testes em `GetAccountEntriesHandlerTests` e `AccountEndpointTests`. |

### BUG-006 — Os 400 de leitura do corpo saem sem ProblemDetails em Production

| Campo | Informação |
|---|---|
| Severidade | **Baixa** · Reproduzido (HTTP, Production) |
| Problema | JSON malformado, data inválida ou número fora do alcance do `decimal` → `400` com **corpo vazio**, sem `code`. A especificação pede ProblemDetails em todos os erros. Em Development, a exceção passa pelo handler, então os testes não pegam o problema. |
| Arquivos | `src/Hosts/CoreBanking.Api/Program.cs:18,29`; `src/Hosts/CoreBanking.Api/ErrorHandling/LedgerExceptionHandler.cs:20-27` |
| Evidência | Sondagem: `POST /deposits` com `{"accountId":` → `400` e corpo vazio. O mesmo acontece com `bookingDate: "2026-13-01"` e com `amount: 1e30`. |
| Impacto | O cliente não recebe o `code` estável prometido para todos os erros. |
| Correção | Mapear `BadHttpRequestException` → `400` com `code = "request.invalid_body"` no `LedgerExceptionHandler`, e ligar `RouteHandlerOptions.ThrowOnBadRequest = true` em todos os ambientes, ou usar `app.UseStatusCodePages()`. Teste com `builder.UseEnvironment("Production")` num factory próprio. |

### BUG-007 — O ADR 0006 descreve um índice que não existe

| Campo | Informação |
|---|---|
| Severidade | **Baixa** · Inspeção (documento comparado com o DDL) |
| Problema | O ADR 0006, linha 32, diz que a soma do saldo é "indexada por conta e por data contábil". O esquema só tem `IX_Postings_AccountId`, sem `INCLUDE`, e nenhum índice em `JournalEntries.BookingDate`. |
| Arquivos | `docs/adr/0006-saldo-armazenado-so-em-contas-de-cliente.md:32`; DDL da migration `20261130231818_InitialLedgerSchema` |
| Impacto | Documentação de decisão divergente do código; numa entrevista, a afirmação não se sustenta. |
| Correção | Corrigir o ADR, ou criar o índice (ver DEBT-004). |

**Segurança: nenhuma vulnerabilidade confirmada.** O que foi verificado:
- **SQL injection:** não encontrado. `FromSql` e `SqlQuery` com interpolação são parametrizados (`EfIdempotencyStore.cs:16`, `EfAccountRepository.cs:26`, `EfAccountingCalendarRepository.cs:16,23`).
- **Exposição em erro:** um `500` em Production devolve só `title`, `status` e `traceId`, sem stack.
- **Pacotes vulneráveis:** nenhum.
- **Containers e CI:** containers sem root (`Dockerfile:27,34`); CI com `contents: read`.
- **Dados pessoais:** o CPF não sai em nenhuma resposta, evento ou log.
- **Riscos aceitos por decisão documentada:**
  - Sem autenticação e autorização: qualquer cliente movimenta qualquer conta (BOLA/IDOR), e chaves de idempotência são globais. A especificação declara isso como não objetivo.
  - Só HTTP, sem HTTPS.
  - Usuário `sa` e senha de desenvolvimento no compose (`docker-compose.yml:4,13`).
  - Sem limite de taxa (rate limiting).
  - CPF guardado em texto puro.

---

## SEÇÃO C — Riscos de dívida técnica

### DEBT-001 — A idempotência e a transação moram na camada HTTP

| Campo | Informação |
|---|---|
| Prioridade | **P1** · Horizonte: médio (antes da fase 3) |
| Componente | `src/Hosts/CoreBanking.Api/ErrorHandling/HandlerRunner.cs`, `src/Hosts/CoreBanking.Api/Idempotency/*` |
| Evidência | `HandlerRunner.cs:8` importa `Ledger.Infrastructure.Persistence`; a linha 29 lê a chave de `HttpContext.Features`; a linha 63 abre a transação direto no `LedgerDbContext`. A especificação da fase 3 diz que o Credit chama `ILedgerPostingService` **dentro do processo**, com uma chave de idempotência, e que "a idempotência do ledger garante que o reenvio nunca duplica". |
| Consequência | Numa chamada dentro do processo, nada aplica a trava, o registro de idempotência nem o retry. O reenvio do `BackgroundService` do Credit duplicaria lançamentos, a menos que a lógica seja copiada. |
| Refatoração | Mover o "executar com chave, transação e retry" para dentro do módulo Ledger (Application/Infrastructure), recebendo `(key, requestHash)`. O host só traduz HTTP: lê o header, calcula o hash e serializa. O serviço público da fase 3 reutiliza o mesmo caminho. Isso não é abstração especulativa: o consumidor já está especificado. |

### DEBT-002 — Sem logs da aplicação e sem correlação entre requisição, lançamento e evento

| Campo | Informação |
|---|---|
| Prioridade | **P1** · Horizonte: curto |
| Componente | todo `src/` |
| Evidência | Nenhum `ILogger` no código (só o log padrão do framework e o do middleware de exceção). Hoje só dá para ligar a chave de idempotência ao lançamento procurando o texto JSON em `IdempotencyRecord.ResponseBody`. O `traceId` aparece só em respostas de erro e não é gravado. Transferências não têm `ExternalReference`. A especificação só exclui a observabilidade **além** de logs estruturados. |
| Consequência | Investigar uma divergência (por exemplo, "o cliente diz que depositou duas vezes") depende de consultas manuais e não tem trilha do lado HTTP. Na fase 2, um evento no RabbitMQ também não volta à requisição que o originou. |
| Refatoração | Logs estruturados (`ILogger` com escopo) no runner e no `PostingWorkflow`, com `traceId`, chave de idempotência e `journalEntryId`. Opcional, quando houver uso concreto: uma coluna `CorrelationId` em `JournalEntries` e no payload do outbox. |

### DEBT-003 — O outbox não está pronto para o relay

| Campo | Informação |
|---|---|
| Prioridade | **P1** · Horizonte: curto (primeiro passo da fase 2) |
| Componente | `.../Infrastructure/Outbox/OutboxMessage.cs`, `OutboxMessageConfiguration.cs`, `Contracts/Events/JournalEntryPosted.cs` |
| Evidência | DDL: só a chave primária não clusterizada, sem índice em `ProcessedAt` e sem colunas de tentativa ou erro. `OutboxMessage.cs:28` tem `Type = nameof(...)`, sem versão. A linha 30 tem `OccurredAt = RecordedAt`, um horário anterior ao commit. |
| Consequência | Um relay que ordena por `OccurredAt` com marca d'água **pula mensagens** que fazem commit depois de outra com horário maior. Sem índice, cada varredura de pendentes lê a tabela inteira. Sem versão, evoluir o contrato quebra os consumidores. |
| Refatoração | Antes de escrever o relay: uma coluna de sequência (`IDENTITY` ou sequence), índice filtrado `WHERE ProcessedAt IS NULL`, `Type` com versão (`ledger.journal_entry_posted.v1`), e colunas `Attempts` e `LastError`. Uma migration. |

### DEBT-004 — Tabelas sem índice clusterizado e consulta de saldo sem índice de cobertura

| Campo | Informação |
|---|---|
| Prioridade | **P2** · Horizonte: médio |
| Componente | `Configurations/*` (todas as chaves com `IsClustered(false)`), `EfAccountRepository.cs:26-32` |
| Evidência | DDL: todas as tabelas são heaps, menos `AccountingCalendar`. `IX_Postings_AccountId` não tem `INCLUDE`. A soma por `asOf` faz `JOIN` em `JournalEntries` filtrando por `BookingDate`, que não tem índice. O extrato ordena por `BookingDate, RecordedAt`. |
| Consequência | Lookups de linha e ordenações crescem com o volume de partidas, em especial na conta de liquidação, que recebe uma partida por operação. Heaps também acumulam registros encaminhados. |
| Refatoração | Medir com plano de execução e um volume sintético antes de mexer. Candidatos: `Postings(AccountId) INCLUDE (Side, Amount, JournalEntryId)` e `JournalEntries(BookingDate)`. Corrigir o ADR 0006 junto (BUG-007). |

### DEBT-005 — A integridade só é garantida pela aplicação

| Campo | Informação |
|---|---|
| Prioridade | **P2** · Horizonte: médio. *(Reclassificado de bug para dívida após a revisão: nenhum caminho de código viola essas regras.)* |
| Componente | DDL das migrations |
| Evidência | Nenhuma `CHECK` constraint: `Postings.Amount > 0`, `Side IN ('Debit','Credit')` e saldo de cliente `>= 0` não existem no banco. Nenhum trigger, `DENY` ou permissão impede `UPDATE` ou `DELETE` em `JournalEntries` e `Postings`. |
| Consequência | Um script manual, uma migration errada ou um módulo futuro pode gravar lançamento negativo ou alterar o histórico sem nenhuma barreira. |
| Refatoração | `CHECK` constraints nas três regras. Imutabilidade: login da API sem `UPDATE`/`DELETE` nessas tabelas, o que depende do DEBT-007. |

### DEBT-006 — A tabela de idempotência cresce sem limite

| Campo | Informação |
|---|---|
| Prioridade | **P2** · Horizonte: médio |
| Componente | `IdempotencyRecords` (`IdempotencyRecordConfiguration.cs`) |
| Evidência | Uma linha por escrita, com `ResponseBody nvarchar(max)`. Sem índice em `CreatedAt` e sem limpeza. O ADR 0007 não define retenção. |
| Consequência | Cresce no mesmo ritmo dos lançamentos, sem o valor contábil deles. |
| Refatoração | Definir a retenção no ADR 0007 (por exemplo, N dias), índice em `CreatedAt` e limpeza por um `BackgroundService` (a fase 2 já traz essa infraestrutura). |

### DEBT-007 — API e migrator conectam como `sa`

| Campo | Informação |
|---|---|
| Prioridade | **P2** · Horizonte: longo (fase 4, AWS) |
| Componente | `docker-compose.yml:4` |
| Evidência | A mesma connection string com `User Id=sa` serve ao migrator e à API. |
| Consequência | A API tem permissão de DDL e de apagar tudo. Isso impede usar permissões do banco como barreira (DEBT-005). |
| Refatoração | Dois logins: o do migrator, com DDL; o da API, com DML e sem `UPDATE`/`DELETE` em lançamentos. |

### DEBT-008 — Retry sem espera entre tentativas

| Campo | Informação |
|---|---|
| Prioridade | **P3** · decisão documentada |
| Componente | `src/Modules/Ledger/CoreBanking.Ledger.Application/Concurrency/ConcurrencyRetry.cs:18` |
| Evidência | Repete imediatamente. O plano de implementação previa repetir na hora. Nos testes de concorrência, uma execução em 13 teve 9 sucessos em vez de 10, e o `409` foi aceito como contrato (ADR 0008). |
| Consequência | Sob disputa por uma conta, há `409` com saldo disponível. |
| Refatoração | Só se a taxa de `409` importar: espera curta com jitter entre as tentativas. |

### DEBT-009 — RCSI ligado, mas não documentado

| Campo | Informação |
|---|---|
| Prioridade | **P3** |
| Componente | ADR 0008 |
| Evidência | Os bancos de teste e do compose têm `is_read_committed_snapshot_on = 1`. Nada no repositório configura isso, e o ADR 0008 não menciona. A revisão independente conferiu que a correção não depende disso: as contas usam `rowversion`, o calendário usa dicas de bloqueio, e a idempotência e as unicidades usam trava e índices. |
| Consequência | Quem ler o ADR imagina leituras com bloqueio. Um banco com outra configuração muda o comportamento de espera, não o resultado. |
| Refatoração | Uma frase no ADR 0008, mais um teste que confere o estado do banco. |

### DEBT-010 — Imagens e Actions sem versão fixa

| Campo | Informação |
|---|---|
| Prioridade | **P3** |
| Componente | `docker-compose.yml:8` (`mssql/server:2025-latest`), `Dockerfile:2,24,31` (`:10.0`), `.github/workflows/ci.yml:15,17` (`@v4`) |
| Consequência | Builds não reproduzíveis e superfície de cadeia de suprimentos. |
| Refatoração | Fixar versões ou digests das imagens e SHAs das Actions; Dependabot para atualizar. |

**Avaliado e não classificado como dívida:**
- `Customer` dentro do Ledger: decisão documentada na especificação.
- Versionamento da API: não há quebra de contrato prevista.
- Microsserviços: a extração da conciliação já está planejada na fase 2, com ADR.

---

## SEÇÃO D — Testes ausentes ou insuficientes

**Matriz dos 12 cenários críticos** (lido o corpo de cada teste, não só o nome):

| # | Cenário | Situação | Teste existente | Avaliação |
|---|---|---|---|---|
| 1 | Falha depois de gravar o lançamento, antes de publicar o evento | Parcial | `OutboxTests.FailedSave_WritesNoOutboxMessage`, `SaveEntry_WritesOutboxMessageInSameTransaction`; `HandlerRunnerTests.KeySavedByAnotherRequest_RollsBackAndReplaysIt` | Não há janela: o evento é gravado na mesma transação. O teste do runner prova o rollback do saldo, mas **não** confere que o outbox ficou vazio. "Publicar" (relay) é da fase 2. |
| 2 | Mensagem recebida em duplicidade | Fase 2 | — | Inbox ainda não existe (fase 2). |
| 3 | Duas transferências simultâneas na mesma conta | **Lacuna** | — | Os testes paralelos cobrem saques e depósitos. O teste da auditoria `S3_ParallelTransfersBothDirections_ConserveMoney` **passou** e foi incorporado à suíte (Apêndice). |
| 4 | Duas requisições simultâneas com a mesma chave | Coberto | `IdempotencyTests.ParallelRequestsSameKey_PostOnlyOnce`, `ParallelCreateCustomerSameKey_ExecutesOnce`, `ParallelCloseAccountSameKey_ExecutesOnce`; `HandlerRunnerTests.KeySavedByAnotherRequest…` | Reproduz de verdade: 10 requisições, 1 execução, saldo conferido. Lacuna: chaves que diferem só na caixa (BUG-004). |
| 5 | Falha durante a transferência | Parcial | `TransferHandlerTests.Transfer_ToClosedAccount_Throws` (unitário, `SaveChangesCalls == 0`) | É atômico por desenho (um `SaveChanges` só). Falta o teste de integração: transferência recusada não altera nenhum saldo nem grava outbox. |
| 6 | RabbitMQ indisponível | Fase 2 | — | — |
| 7 | Conciliação indisponível | Fase 2 | — | — |
| 8 | Worker reiniciado durante o processamento | Fases 2 e 3 | — | — |
| 9 | Falha na persistência depois de receber mensagem | Fase 2 | — | — |
| 10 | Retentativa de operação já concluída | Coberto | `IdempotencyTests.SameKeySameBody_ReturnsOriginalResponse_AndPostsOnce`, `SameKeyPathInOtherCase_Replays`, `FailedRequest_RunsAgainWithSameKey` | Confere o replay, o lançamento único e o reenvio depois de um `422`. |
| 11 | Reprocessamento de mensagens depois de falha | Fase 2 | — | — |
| 12 | Operação financeira não autorizada | Não objetivo | — | Não objetivo declarado na especificação. |

**Testes a escrever:**

| O que testar | Comportamento garantido | Tipo | Onde |
|---|---|---|---|
| Valor e saldo acima de `decimal(19,2)` (BUG-001) | `422 money.out_of_range`, nada gravado | Unitário + HTTP | `JournalEntryTests`, `AccountTests`, `PostingEndpointTests` |
| Início do calendário (BUG-002) | Primeiro fechamento só no período inicial; data anterior ao início recusada | Unitário | `AccountingCalendarTests` |
| Período `9999-12` (BUG-003) | `422 period.invalid_format` | Unitário | `AccountingPeriodTests` |
| Chave que difere só na caixa (BUG-004) | Chaves distintas, duas execuções | HTTP | `IdempotencyTests` |
| Página enorme (BUG-005) | `422 query.invalid_page` | Unitário + HTTP | `GetAccountEntriesHandlerTests`, `AccountEndpointTests` |
| 400 em Production (BUG-006) | ProblemDetails com `code` | HTTP com `UseEnvironment("Production")` | factory novo nos testes de integração |
| Transferências cruzadas em paralelo (cenário 3) | Dinheiro conservado, sem `500`, saldo armazenado igual à soma das partidas | Integração paralela | `ConcurrencyTests` |
| Encerramento disputando com depósitos | Conta encerrada nunca guarda saldo | Integração paralela | `ConcurrencyTests` |
| Invariante saldo armazenado = soma das partidas | Depois de cada teste paralelo | Asserção auxiliar | `ConcurrencyTests` |
| Rollback do runner sem evento (cenário 1) | Nenhuma `OutboxMessage` do lançamento desfeito | Integração | `HandlerRunnerTests.KeySavedByAnotherRequest…` |
| Payload do evento de estorno | `ReversalOf` preenchido e lados invertidos | Integração | `OutboxTests` |
| Transferência recusada (cenário 5) | Nenhum saldo alterado, nenhum evento | Integração | `PostingEndpointTests` |

---

## SEÇÃO E — Plano de correção e evolução

**P0:** nada.

**P1:**

| Ação | Depende de |
|---|---|
| BUG-001: limite de valor e saldo | — |
| BUG-002: início do calendário | Decisão sobre o período inicial; atualização do ADR 0005 |
| DEBT-002: logs estruturados com `traceId`, chave e `journalEntryId` | — (pode entrar já na fase 1) |
| DEBT-003: preparar o outbox | Início da fase 2, antes do relay |
| DEBT-001: tirar a idempotência do host | Antes da fase 3 (`ILedgerPostingService`) |

**P2:**

| Ação | Depende de |
|---|---|
| BUG-003, BUG-004, BUG-005, BUG-006 | — |
| BUG-007: corrigir o ADR 0006 | DEBT-004, se a decisão for criar o índice |
| Testes da seção D | Cada bug correspondente |
| DEBT-004: índices | Medição com volume sintético |
| DEBT-005: `CHECK` constraints | — (a imutabilidade por permissão depende do DEBT-007) |
| DEBT-006: retenção da idempotência | Decisão no ADR 0007; `BackgroundService` da fase 2 |
| DEBT-007: logins separados | Fase 4, ou junto com o DEBT-005 |

**P3:** DEBT-008, DEBT-009 e DEBT-010.

**Ordem sugerida em relação à documentação da fase 1:**
1. **Antes do README da fase 1:** BUG-001 a BUG-007 e os testes da seção D. O README lista os códigos de erro, e três deles são novos: `money.out_of_range`, `query.invalid_page` e `request.invalid_body`.
2. **Recomendado:** DEBT-002 (logs) ainda na fase 1, porque a especificação já prevê.
3. **Início da fase 2:** DEBT-003.
4. **Antes da fase 3:** DEBT-001.

---

## SEÇÃO F — Conclusão

1. **A arquitetura é adequada para a proposta?** Sim. Monólito modular com schema por módulo, outbox na mesma transação e idempotência no banco é o desenho certo para um ledger que vai publicar eventos e receber chamadas de outro módulo.
2. **O monólito modular está implementado corretamente?** Sim, com uma ressalva:
   - o grafo de projetos segue a especificação, sem ciclos;
   - o `Domain` não tem dependências e os repositórios são `internal`;
   - a ressalva é o host acessando o `LedgerDbContext` e concentrando a idempotência (DEBT-001).
3. **O Ledger está protegido como fonte de verdade?** Na aplicação, sim:
   - não há outro módulo;
   - nenhum caminho de código altera ou apaga lançamentos;
   - a partida dobrada, o saldo não negativo e o estorno único estão garantidos e testados sob concorrência real.
   - No banco, não: não há `CHECK` constraints nem barreira contra `UPDATE`/`DELETE` (DEBT-005), e a API conecta como `sa` (DEBT-007).
4. **Há risco de inconsistência financeira?**
   - Nenhum caminho encontrado cria ou perde dinheiro nem desbalanceia o ledger. Todos os testes paralelos passaram 10 vezes seguidas, e os 2 cenários novos também.
   - Os riscos restantes são operacionais: o calendário pode ser ancorado errado (BUG-002) e o relay da fase 2 pode pular mensagens se ordenar por `OccurredAt` (DEBT-003).
5. **Há vulnerabilidade de segurança confirmada?** Não. A ausência de autenticação é um não objetivo declarado e, por isso, um risco aceito: qualquer cliente movimenta qualquer conta.
6. **As três refatorações mais importantes:**
   - tirar a idempotência e a transação do host (DEBT-001);
   - logs estruturados com correlação (DEBT-002);
   - preparar o outbox para o relay (DEBT-003).
7. **O que resolver antes de adicionar novos módulos:** o DEBT-001, porque o Credit depende da idempotência do Ledger dentro do processo; e o BUG-002, porque o relatório da fase 3 depende de meses fechados.
8. **O projeto evolui sem reescrita estrutural?** Sim. Todas as ações acima são locais: uma migration, mover uma classe de camada, ajustar regras de domínio. Nenhuma exige redesenhar módulos ou persistência.

---

## Apêndice — Testes de reprodução

Os testes de reprodução foram escritos numa cópia descartável do commit auditado. Cada um afirmava o comportamento **correto**: os de bug falharam ali, e os de cenário passaram. Depois, entraram na suíte com o mesmo comportamento afirmado:

| Teste da auditoria | Resultado em `e2c2c69` | Teste na suíte |
|---|---|---|
| `R1_DepositAboveColumnPrecision_IsRejectedAs422` (BUG-001) | falhou: `500` | `PostingEndpointTests.Post_DepositAboveMaxStored_Returns422WithCode` |
| `R2_KeysDifferingOnlyInCase_AreDifferentKeys` (BUG-004) | falhou: `422` | `IdempotencyTests.KeysDifferingOnlyInCase_AreDifferentKeys` |
| `R3_HugePage_IsNot500` (BUG-005) | falhou: `500` | `AccountEndpointTests.Get_EntriesWithPageBeyondIntRange_Returns422WithCode` |
| `S3_ParallelTransfersBothDirections_ConserveMoney` (cenário 3) | passou | `ConcurrencyTests.ParallelTransfersBothDirections_ConserveMoney` |
| `CloseRacingDeposits_ClosedAccountNeverHoldsMoney` | passou | `ConcurrencyTests.CloseRacingDeposits_ClosedAccountNeverHoldsMoney` |

**Sondagens HTTP (stack isolada, `Production`):**

| Entrada | Status auditado | Observação | Depois das correções |
|---|---|---|---|
| Valor 1e17 | `500` | BUG-001 | `422 money.out_of_range` |
| Valor 1e30 | `400` | corpo vazio (BUG-006) | `400 request.invalid` |
| 3 casas decimais | `422` | `money.invalid_scale` | igual |
| Valor negativo | `422` | `money.negative` | igual |
| JSON malformado | `400` | corpo vazio (BUG-006) | `400 request.invalid` |
| Data `2026-13-01` | `400` | corpo vazio (BUG-006) | `400 request.invalid` |
| Data `0001-01-01` | `201` | BUG-002 | `422 entry.booking_date_before_calendar_start` |
| Corpo `{}` | `422` | `entry.external_reference_required` | igual |
| Saque na conta de liquidação | `422` | `account.not_customer_account` | igual |
| Transferência para a mesma conta | `422` | `transfer.same_account` | igual |
| GUID inválido na rota | `404` | — | igual |
| `asOf` no futuro | `422` | — | igual |
| `pageSize` 1000 | `422` | — | igual |
| `page` = `int.MaxValue` | `500` | BUG-005 | `422 query.invalid_page` |
| Período `abcd` | `422` | — | igual |
| Primeiro fechamento `0001-01` | `200` | BUG-002 | `422 period.out_of_order` (ou `period.already_closed`, se já houver mês fechado) |
| Período `9999-12` (GET e POST, com um período já fechado) | `500` | BUG-003 | GET `200`; POST `422 period.out_of_order` |
| Descrição com 201 caracteres | `422` | — | igual |
