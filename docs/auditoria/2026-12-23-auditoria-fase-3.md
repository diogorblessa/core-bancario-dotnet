# Auditoria técnica — Fase 3 (Crédito e relatório regulatório)

> Auditoria feita ao fim da fase 3, antes de publicar a documentação da fase. Primeiro os problemas foram encontrados e reproduzidos, sem mudar nada. Depois, cada correção entrou com um teste. As citações `arquivo:linha` referem-se ao **commit auditado**, não ao código atual. O que mudou desde então está em [Status das correções](#status-das-correções).

- **Commit auditado:** `9e53f13` (`main`, depois do PR #60). Toda citação arquivo:linha refere-se a ele.
- **Data:** 2026-12-23
- **Escopo:** o que mudou desde o fim da fase 2 (`4a4185e..9e53f13`, 181 arquivos): a idempotência fora do host HTTP (DEBT-001), o estorno com data, o serviço de lançamento para outros módulos, o módulo Credit, o seeder da carteira, o Worker Service do relatório, o Floci e o compose. As auditorias anteriores não foram refeitas.
- **Método:**
  - leitura do código novo, com prioridade para a integração do Credit com o Ledger: lançamento em dobro, contrato inconsistente e a trava por contrato;
  - ferramentas (seção "Linha de base");
  - testes de reprodução numa cópia descartável do repositório (ver o Apêndice);
  - falhas provocadas numa stack compose isolada: API e Floci derrubados durante o worker, reinício do modo agendado, nome inválido no cadastro, contrato com 200 mil parcelas;
  - um checklist de segurança de 14 itens, adaptado a um backend sem interface (seção "Checklist de segurança");
  - revisão independente, que tentou refutar cada achado, corrigiu citações, reclassificou dois itens e trouxe três achados novos (BUG-015, BUG-017 e DEBT-016).

**Critérios:** os mesmos da [auditoria da fase 1](2026-12-07-auditoria-fase-1.md): severidade (Crítica, Alta, Média, Baixa), status da evidência (Reproduzido, Inspeção, Risco potencial, Decisão documentada) e prioridade (P0 a P3). A numeração continua a da [fase 2](2026-12-19-auditoria-fase-2.md): BUG-012 em diante, DEBT-013 em diante. O que a especificação da fase já declara fora do escopo (sem autenticação, sem juros, sem conformidade com o Documento 3040, divergência depois de estornar uma concessão) é decisão documentada.

## Status das correções

Todos os bugs e as quatro dívidas foram corrigidos. Cada um tem um teste que falhava antes da correção, menos o BUG-014, que é configuração.

| ID | Status | O que mudou | Teste |
|---|---|---|---|
| BUG-012 | Corrigido | O cadastro recusa nome com caractere de controle ou que o XML não aceita (`422 customer.invalid_name`). O validador do relatório recusa os nomes gravados antes disso com um erro de validação, em vez de deixar o `XmlWriter` lançar exceção | `CustomerTests.Register_InvalidCharacter_Throws` (4 casos), `Register_AccentsAndCharacterOutsideBmp_AreAccepted`; `ReportValidatorTests.NameWithCharacterXmlCannotHold_ReturnsInvalidNameWithCustomerId` (3 casos) |
| BUG-013 | Corrigido | Um contrato tem no máximo 420 parcelas (35 anos de parcelas mensais). Acima disso, `422 loan.invalid_schedule` | `LoanContractTests.Create_MoreThanMaxInstallments_Throws`, `Create_MaxInstallments_IsAccepted` |
| BUG-014 | Corrigido | Todas as portas do compose ficam em `127.0.0.1`. O README avisa | `docker compose config`: as 6 portas publicadas com `host_ip: 127.0.0.1` |
| BUG-015 | Corrigido | A concessão e o pagamento consultam o calendário do ledger pelo `Ledger.Contracts` (`IAccountingPeriodLookup`) antes de gravar o pendente. Uma data já fechada recebe o mesmo `422 entry.booking_date_in_closed_period`, sem gravar nada | `GrantLoanHandlerTests.Grant_DateInClosedPeriod_ThrowsWithoutSavingOrPosting`, `PayInstallmentHandlerTests.Payment_DateInClosedPeriod_ThrowsWithoutSavingOrPosting`, `AccountingPeriodLookupTests.PeriodLookup_LastDayOfClosedPeriodIsClosed_NextDayIsOpen` |
| BUG-016 | Corrigido | Só o parse de `--reference-date` vira "Invalid --reference-date". Uma `ArgumentException` de dentro do job sai como "Report run failed", com a exceção | `RunOnceServiceTests.JobThrowsArgumentException_IsLoggedAsRunFailedWithTheException`, `InvalidReferenceDate_IsLoggedAsSuch_WithoutRunningTheJob` |
| BUG-017 | Corrigido | Quando pegar a trava falha, ela é liberada na mesma conexão se tiver sido concedida (`APPLOCK_MODE`). Se isso falhar, ou se a liberação normal falhar, a conexão é descartada (`SqlConnection.ClearPool` antes de fechar) em vez de voltar ao pool, e o SQL Server encerra a sessão e solta a trava | `SqlLoanLockTests.Acquire_FailsAfterLockGranted_DoesNotLeaveItHeld`, `Release_Fails_DoesNotLeaveItHeld`, `Acquire_Cancelled_KeepsTheOtherPooledConnections` |
| DEBT-013 | **Resolvido** | A espera pela trava tem `@LockTimeout` de 10 s, abaixo do timeout de comando de 30 s: um contrato ocupado vira `409 concurrency.conflict`. O reenvio pula o contrato ocupado e segue com os outros | `SqlLoanLockTests.Acquire_WhileHeldElsewhere_ThrowsConflictBeforeCommandTimeout`, `ResendPendingPostingsHandlerTests.Resend_ContractLockedTooLong_SkipsItAndResendsTheOthers` |
| DEBT-014 | **Resolvido** | O validador confere as faixas contra o total de cada cliente (`position.total_mismatch`) e recusa contrato repetido (`position.duplicate_contract`) | `ReportValidatorTests.TotalDiffersFromBuckets_ReturnsTotalMismatchWithCustomerId`, `SameContractTwice_ReturnsDuplicateContract` |
| DEBT-015 | **Resolvido** | Cada ciclo do modo agendado gera todo mês fechado ainda sem arquivo, do mais antigo para o mais novo. Um mês que falha não impede os outros e volta no ciclo seguinte | `ScheduledReportServiceTests.Scheduled_ReturnsEveryClosedMonthWithoutReport_OldestFirst`, `Cycle_OneMonthFails_TheNextIsStillReported` |
| DEBT-016 | **Resolvido** | No caminho dos módulos, a chave já lançada com outro pedido vira falha técnica (`InvalidOperationException`) com log de erro, e não recusa. O Credit deixa a operação pendente em vez de desfazer o que o ledger guardou | `LedgerPostingServiceTests.SameKeyDifferentRequest_ThrowsTechnicalFailureNotRejection` |

**Na stack compose, depois das correções:**

| Operação | Auditoria (`9e53f13`) | Depois das correções |
|---|---|---|
| `POST /customers` com `Ana\u0001Teste` ou `Bia\uFFFFTeste` | `201` | `422 customer.invalid_name` |
| `POST /loans` com 421 parcelas | `201` (até 200 mil parcelas, 8,4 MB) | `422 loan.invalid_schedule` |
| `POST /loans` com data num mês já fechado | `422` direto, mas a concessão era efetivada hoje se a primeira chamada falhasse | `422 entry.booking_date_in_closed_period`, sem gravar o contrato |
| Modo agendado com 2026-01 a 2026-10 fechados e o bucket vazio | Só 2026-10 era gerado | Os 10 meses, em ordem. O reinício seguinte registrou "No closed month without a report" |

A suíte passou de 527 para 553 testes.

**Revisão independente das correções.** Um segundo revisor leu a branch das correções, rodou a suíte e tentou quebrar cada correção com testes descartáveis. Ele confirmou as 10 correções e o relatório, inclusive as citações de linha. Trouxe 4 pontos de severidade Baixa:

| Ponto | O que foi feito | Teste |
|---|---|---|
| **Baixa.** Uma espera pela trava cancelada (um cliente que desistiu) limpava o pool inteiro, que o Credit divide com o Ledger. As conexões em uso eram descartadas ao fechar | A trava é liberada na própria conexão. Ela só é descartada se a liberação também falhar | `SqlLoanLockTests.Acquire_Cancelled_KeepsTheOtherPooledConnections` (falhava com a sessão encerrada) |
| **Baixa.** A conferência do período vinha antes das regras do contrato: um pedido com data fechada e outro erro recebia o erro do período, e não o do domínio, como antes | A conferência passou para depois de `LoanContract.Create` e de `StartPayment`. O pagamento iniciado em memória é desfeito, sem gravar | `GrantLoanHandlerTests.Grant_DateInClosedPeriodAndScheduleMismatch_ThrowsScheduleMismatch`, `PayInstallmentHandlerTests.Payment_DateInClosedPeriodOnPaidInstallment_ThrowsAlreadyPaid` |
| **Baixa.** O modo agendado tenta de novo, a cada ciclo, todo mês fechado que nunca passa na validação: um mês sem nenhum saldo (`report.empty`) ou com a divergência documentada depois de um estorno | Ficou como está: um mês recusado precisa de alguém, e o log de erro diário é o aviso. Antes da correção, o mesmo valia para o último mês | — |
| **Baixa.** Uma chave já lançada com outro pedido (DEBT-016) deixa a operação pendente para sempre, com log de erro a cada 30 s | Ficou como está: só acontece depois de uma mudança no código que monta o lançamento, e o log é o alerta. Resolver exige olhar o banco | — |

Também ficou como está, por ser anterior à fase 3: se a liberação da trava falhar depois de uma concessão confirmada, a resposta é `500` mesmo com o contrato efetivado.

**Também corrigido antes da publicação:** o rascunho da documentação da fase 3 tinha quatro afirmações erradas, que foram corrigidas antes de entrar no repositório: o modo agendado, o erro `xsd.invalid` "com a linha" (o documento é validado em memória e não tem linha), o `409` para o segundo pagamento simultâneo (com a trava, ele espera o primeiro e recebe o estado atual) e a falta de um aviso de que a API não tem autenticação.

---

## Linha de base

| Verificação | Resultado |
|---|---|
| `dotnet build -c Release` (warnings como erro) | 0 avisos, 0 erros |
| `dotnet format --verify-no-changes` | limpo |
| `dotnet test` (integração com Testcontainers: SQL Server, RabbitMQ e Floci) | 527/527 verdes |
| `dotnet list package --vulnerable --include-transitive` | nenhum pacote vulnerável |

**Limitações:**
- Não houve teste de carga além das medições do BUG-013.
- Não há scanner de imagem, como nas fases anteriores.

---

## SEÇÃO A — Resumo executivo

**Avaliação geral: o núcleo financeiro está correto.**
- **Nenhum lançamento em dobro encontrado.** O ledger devolve a resposta gravada antes de executar o handler, a chave vem do contrato e da data, a nova data é gravada antes da nova chamada, e a trava por contrato serializa a requisição e o reenvio.
- **O relatório de um mês fechado não muda se for gerado de novo.** O Credit só confirma datas que o ledger já aceitou. Uma resposta perdida no meio do caminho só provoca uma recusa por divergência, nunca um relatório errado.
- **O worker devolve o código de saída certo** com a API fora, com o Floci fora, com Ctrl+C e com o relatório recusado, e não deixa objeto parcial no bucket.

**Contagem:**
- Bugs: 0 Crítica, 0 Alta, 3 Média, 3 Baixa (seção B). Cinco reproduzidos e um por inspeção.
- Dívida técnica: 4 P3 (seção C).
- Vulnerabilidade de segurança confirmada: **uma**, de configuração local e anterior à fase 3 (BUG-014).

**Principais riscos:**
1. **BUG-012:** um único nome de cliente com caractere inválido em XML impedia o relatório regulatório de todos os meses, e não havia rota para corrigir o nome.
2. **BUG-014:** o banco e o broker aceitavam conexão de qualquer máquina da rede, com as senhas padrão publicadas no repositório.
3. **BUG-013:** uma requisição sem autenticação criava um contrato com 200 mil parcelas e deixava a API com quase 1 GB de memória.

**Pontos positivos:**
- A classificação entre recusa (`LedgerRejectedException`) e falha técnica é explícita no contrato do ledger, e o Credit só desfaz uma operação na recusa.
- A redatação só acontece quando a chave antiga não pode mais ser efetivada, porque o ledger devolve a resposta gravada antes de checar o período.
- O relatório só sobe depois de duas barreiras (contabilidade e XSD), com gravação condicional (`If-None-Match: *`) e o SHA-256 nos metadados.
- As mensagens de erro do relatório citam o `CustomerId`, nunca o CPF.
- SQL só com consultas interpoladas e parametrizadas, e o XSD é lido de um recurso embutido, sem DTD.

**Achados e dívidas das fases anteriores:**
- **BUG-001 a BUG-011:** os testes das correções existem e passam. Não houve regressão.
- **DEBT-001:** resolvido no início da fase 3, confirmado. Os testes HTTP de idempotência só ganharam casos novos.

---

## SEÇÃO B — Bugs, vulnerabilidades e problemas encontrados

### BUG-012 — Nome com caractere inválido em XML bloqueia o relatório de todos os meses

| Campo | Informação |
|---|---|
| Severidade | **Média** · Reproduzido |
| Problema | O cadastro só conferia se o nome estava vazio e o tamanho. O validador do relatório e o XSD não recusam U+0001 nem U+FFFF, e o `XmlWriter` lança exceção ao gravar o arquivo. |
| Arquivos | `src/Modules/Ledger/CoreBanking.Ledger.Domain/Customers/Customer.cs:20-31`; `src/Hosts/CoreBanking.RegulatoryReporting.Worker/Reporting/XsdValidator.cs:21` (valida o documento em memória); `ReportJob.cs:63-73` |
| Evidência | Cliente `Ana\u0001Teste` → `201`; concessão em 2026-11; fechamento de 2026-11. Worker com `--reference-date 2026-11-30`: código de saída 1, bucket vazio, log "Invalid --reference-date: '\u0001', hexadecimal value 0x01, is an invalid character.". O modo agendado falhava a cada ciclo. U+FFFF também era aceito (`201`). |
| Impacto | Enquanto o contrato tivesse saldo, nenhum relatório saía, e a API não tem rota para corrigir o nome. Atinge justamente a entrega que a fase promete. |
| Correção | Recusar o nome no cadastro e, no validador, recusar com erro de validação os nomes gravados antes disso. |

### BUG-013 — `POST /loans` sem limite de parcelas

| Campo | Informação |
|---|---|
| Severidade | **Média** · Reproduzido |
| Problema | `src/Modules/Credit/CoreBanking.Credit.Domain/Loans/LoanContract.cs:58-61` só recusava o cronograma vazio. |
| Evidência | 20.000 parcelas (840 KB): `201` em 2,8 s. 200.000 parcelas (8,4 MB): `201` em 30,3 s, resposta de 16,9 MB, API com ~958 MiB depois. |
| Impacto | Uma requisição sem autenticação enche a memória da API e o banco. O contrato depois pesa no `GET /loans` e no reenvio, que carregam todas as parcelas. |
| Correção | Limite de parcelas no domínio. |

### BUG-014 — Banco, broker e APIs publicados em `0.0.0.0` com senhas públicas

| Campo | Informação |
|---|---|
| Severidade | **Média** · Inspeção (anterior à fase 3) |
| Problema | `docker-compose.yml:22-23` (1433), `:41-43` (5672 e 15672), `:88-89` (8080) e `:136-137` (8082) publicavam as portas em todas as interfaces. As senhas padrão estão no repositório (`sa` / `CoreBanking_Dev_2026!`). O Floci já estava em `127.0.0.1`, corrigido na fase 3 pelo mesmo motivo. |
| Evidência | `docker ps` mostrava `0.0.0.0:1433->1433/tcp` e as demais. |
| Impacto | Qualquer máquina da mesma rede (um Wi-Fi público, por exemplo) entrava no banco como `sa`. Não dá pra saber pelo código se o firewall do Windows bloqueava a entrada. |
| Correção | Publicar todas as portas em `127.0.0.1`. |

### BUG-015 — O reenvio efetivava uma operação pedida num mês já fechado (achado da revisão independente)

| Campo | Informação |
|---|---|
| Severidade | **Baixa** · Reproduzido |
| Problema | Pedida direto, uma concessão com data num mês fechado recebe `422`. Mas, se a primeira chamada ao ledger tivesse uma falha técnica, o contrato ficava pendente, e o reenvio (`src/Modules/Credit/CoreBanking.Credit.Application/Loans/ResendPendingPostingsHandler.cs:75-81`) não distinguia "fechou enquanto esperava" de "já estava fechado no pedido": mudava a data para hoje e efetivava. |
| Evidência | Teste descartável: concessão pedida para 2026-03-10 (mês fechado), timeout na primeira chamada, `202`. O reenvio deixou o contrato `Active` com concessão em 2026-04-20. Os vencimentos não são conferidos de novo depois da mudança de data. O mesmo vale para o pagamento. |
| Impacto | Uma operação que o ledger teria recusado era efetivada em outra data, sem que o cliente da API pedisse. Exige uma falha técnica na primeira chamada. |
| Correção | Conferir o período antes de gravar o pendente. |

### BUG-016 — O worker registrava qualquer `ArgumentException` como data inválida

| Campo | Informação |
|---|---|
| Severidade | **Baixa** · Reproduzido |
| Problema | O `catch (ArgumentException)` em `src/Hosts/CoreBanking.RegulatoryReporting.Worker/Hosting/RunOnceService.cs:39` envolvia o job inteiro, não só o parse da data. |
| Evidência | A falha do BUG-012 saiu no log como "Invalid --reference-date", sem a exceção. O código de saída continuava 1. |
| Impacto | Quem opera o worker procuraria o problema no lugar errado. |
| Correção | Restringir o `try` ao parse da data. |

### BUG-017 — A trava do contrato podia voltar ao pool ainda presa (achado da revisão independente)

| Campo | Informação |
|---|---|
| Severidade | **Baixa** · Reproduzido (mecanismo) |
| Problema | A trava é de sessão. Em dois caminhos a conexão voltava ao pool sem soltá-la: uma exceção depois de a trava ser concedida (`src/Modules/Credit/CoreBanking.Credit.Infrastructure/Persistence/SqlLoanLock.cs:33-35`) e uma falha do `sp_releaseapplock` (o `finally` em `:53-55` só fechava a conexão). |
| Evidência | Teste descartável: uma conexão fechada sem `sp_releaseapplock` volta ao pool com a trava, e ela só é solta quando alguém reutiliza aquela conexão (`sp_reset_connection`). |
| Impacto | Com pouco tráfego, o contrato ficava travado por tempo indeterminado. |
| Correção | Descartar a conexão quando o resultado da trava é incerto. |

### Decisões documentadas (não são bugs)

- **Sem autenticação.** Qualquer um pode fechar um período (sem volta), estornar lançamentos e listar CPF e nome de todos os clientes pelo `GET /loans`. Não objetivo da especificação, como nas fases anteriores. Resolvido na fase 4 ([ADR 0013](../adr/0013-login-com-keycloak-e-oidc.md)).
- **Divergência depois de estornar uma concessão ou um pagamento.** O ledger não conhece contratos, e o relatório recusa o mês com `position.ledger_mismatch`. Documentado no [ADR 0012](../adr/0012-integracao-credit-ledger-por-idempotencia.md).
- **Sem conformidade com o Documento 3040.** O XML é uma versão didática.

---

## SEÇÃO C — Riscos de dívida técnica

| ID | Prioridade | Componente | Evidência | Consequência |
|---|---|---|---|---|
| DEBT-013 | **P3** · Reproduzido | `SqlLoanLock.cs:22`; `ResendPendingPostingsHandler.cs:27-29` | A espera pela trava não tinha `@LockTimeout`. Com o contrato ocupado, a espera durava até o timeout de comando de 30 s | A API respondia `500` em vez de `409`, e o reenvio abortava o ciclo inteiro por causa de um contrato |
| DEBT-014 | **P3** · Inspeção | `src/Hosts/CoreBanking.RegulatoryReporting.Worker/Reporting/ReportValidator.cs:33-48` | O validador não conferia se as faixas somam o total, nem se um contrato aparece duas vezes | O `GET /loans` é lido em páginas. Um contrato que muda de página entre duas leituras pode vir duas vezes (e outro nenhuma). A conferência com a contabilidade só pega isso quando os valores diferem |
| DEBT-015 | **P3** · Reproduzido | `src/Hosts/CoreBanking.RegulatoryReporting.Worker/Hosting/ScheduledReportService.cs:43-59` | O modo agendado só tentava o último mês fechado (o comentário admitia: "Older months are not caught up") | Com 2026-11 falhando, 2026-10 nunca recebeu arquivo, e o log dizia "No closed month without a report" |
| DEBT-016 | **P3** · Inspeção | `src/Modules/Ledger/CoreBanking.Ledger.Infrastructure/Postings/LedgerPostingService.cs:42`; `Idempotency/IdempotentExecutor.cs:78` | No caminho dos módulos, `idempotency.key_reuse_mismatch` virava recusa definitiva | Esse erro significa que a chave **já foi lançada**. Se um deploy mudasse a descrição de um lançamento, o Credit recusaria uma operação que o ledger guardou |

---

## SEÇÃO D — Testes ausentes ou insuficientes

| O que testar | Comportamento garantido | Tipo | Onde |
|---|---|---|---|
| Nome com caractere inválido (BUG-012) | Recusado no cadastro e no validador | Unitário | `CustomerTests`, `ReportValidatorTests` |
| Limite de parcelas (BUG-013) | 420 aceitas, 421 recusadas | Unitário | `LoanContractTests` |
| Data já fechada no pedido (BUG-015) | `422` sem gravar nem chamar o ledger | Unitário + integração | `GrantLoanHandlerTests`, `PayInstallmentHandlerTests`, `AccountingPeriodLookupTests` |
| Exceção dentro do job (BUG-016) | Log "Report run failed" com a exceção | Unitário | `RunOnceServiceTests` |
| Falha no meio da trava e timeout da trava (BUG-017, DEBT-013) | A trava nunca fica presa; espera longa vira `409` | Integração com SQL Server | `SqlLoanLockTests` |
| Contrato ocupado no reenvio (DEBT-013) | Os outros contratos seguem | Unitário | `ResendPendingPostingsHandlerTests` |
| Faixas e contrato repetido (DEBT-014) | Erro de validação | Unitário | `ReportValidatorTests` |
| Mês anterior sem arquivo no modo agendado (DEBT-015) | Gerado no ciclo, mesmo com outro mês falhando | Unitário | `ScheduledReportServiceTests` |
| Chave já lançada com outro pedido (DEBT-016) | Falha técnica, não recusa | Integração | `LedgerPostingServiceTests` |

Todos foram escritos na correção (ver [Status das correções](#status-das-correções)).

---

## Checklist de segurança

Um checklist de 14 falhas comuns em aplicações, adaptado a este projeto: um backend sem interface e sem autenticação por decisão. Cada item tem o resultado e a evidência no commit auditado, do mais grave para o menos grave.

| # | Falha | Resultado | Evidência |
|---|---|---|---|
| 14 | Banco aberto, SQL com texto do usuário, upload de qualquer tipo | **Sim** nas portas (BUG-014); não no SQL, no bucket e no upload | `docker-compose.yml:22-23`, `:41-43`, `:88-89`, `:136-137`. Todo SQL é interpolado e parametrizado, sem nenhum `*Raw`. O Floci fica em `127.0.0.1`. O upload do extrato é validado desde a fase 2 |
| 5 | Quantidade absurda | **Sim** (BUG-013) | `LoanContract.cs:58-61`. Os valores e o `pageSize` já eram validados |
| 12 | Texto do usuário sem tratamento | **Sim, adaptado** (BUG-012) | Ainda não há interface. O `XElement` escapa o nome, mas um caractere inválido em XML derrubava a geração do arquivo |
| 1 | Rotas administrativas sem login | Sim, decisão documentada | Não existe `AddAuthentication` em `src` |
| 2 | Dados de outro usuário trocando o ID | Sim, decisão documentada | `/accounts/{id}`, `/loans/{id}/payments` e o `GET /loans`, que lista CPF e nome |
| 3 | Segredos expostos em respostas e logs | Não | O ProblemDetails só leva a mensagem de erros de negócio. Erros não tratados caem no handler padrão. Os logs do worker usam o `CustomerId`, nunca o CPF |
| 4 | Total calculado no cliente | Não | O servidor confere se as parcelas somam o principal e se o pagamento tem o valor exato da parcela |
| 7 | Uso simultâneo do mesmo recurso | Não | Trava por contrato mais `rowversion` (teste `ConcurrentPaymentsOfSameInstallment_OnlyFirstIsSaved`) |
| 9 | Atribuição em massa | Não | `GrantLoanRequest` e `PayInstallmentRequest` só têm os campos permitidos |
| 13 | Segredos no Git, inclusive no histórico | Não | No histórico só aparecem as senhas padrão de desenvolvimento, que são documentadas. O `.env` está no `.gitignore` |
| 6 | Pagamento confirmado pelo cliente | Não se aplica | Não há provedor de pagamento. O equivalente, o pagamento só valer quando o ledger confirma, está correto |
| 8 | Recurso pago checado só no cliente | Não se aplica | Não existe |
| 10 | Login por código | Não se aplica | Não existe |
| 11 | Integração com IA | Não se aplica | Não existe |
| Extra | XXE e SSRF | Não | O XSD é um recurso embutido, lido com as configurações padrão (DTD proibido). A `BaseUrl` do worker vem só da configuração |

**O que só dá para conferir fora do código:**
- **Repositório no GitHub:** o secret scanning e o push protection estavam ligados, e o ruleset da `main` (sem exclusão, sem force push, CI obrigatório) estava ativo. Os alertas do Dependabot e as atualizações de segurança estavam desligados.
- **Firewall do Windows:** se ele bloqueava a entrada nas portas do BUG-014.

---

## SEÇÃO E — Plano de correção e evolução

A ordem começa pelo que dá acesso a dados ou a dinheiro.

| Ordem | Ação | Prioridade |
|---|---|---|
| 1 | BUG-014: portas em `127.0.0.1` | P1 |
| 2 | BUG-013: limite de parcelas | P1 |
| 3 | BUG-012: recusa no cadastro e no validador | P1 |
| 4 | BUG-015: conferir o período antes de gravar o pendente | P2 |
| 5 | BUG-017 e DEBT-013: descartar a conexão quando a trava fica incerta, `@LockTimeout` e reenvio por contrato | P2 |
| 6 | BUG-016: `try` só no parse | P3 |
| 7 | DEBT-016: chave já lançada como falha técnica | P3 |
| 8 | DEBT-014: faixas e contrato repetido no validador | P3 |
| 9 | DEBT-015: modo agendado gera todo mês sem arquivo | P3 |

---

## SEÇÃO F — Conclusão

1. **O dinheiro está protegido?** Sim. Não há caminho para lançamento em dobro nem para contrato efetivado sem lançamento. O BUG-015 efetivava uma operação numa data diferente da pedida, mas com um único lançamento.
2. **O relatório regulatório é confiável?** O que ele envia está certo. O problema era o que ele deixava de enviar: o BUG-012 e o DEBT-015 impediam meses inteiros de sair.
3. **A fase 3 pode ser marcada como concluída?** Depois das correções, sim. O BUG-012 trava justamente a entrega regulatória que a fase promete.
4. **As três primeiras correções:** BUG-014, BUG-013 e BUG-012.

---

## Apêndice — Reproduções e falhas provocadas

Os testes de reprodução foram escritos numa cópia descartável do commit auditado:

| Reprodução | Resultado em `9e53f13` | Teste na suíte |
|---|---|---|
| Nome com U+0001 passa pelos validadores e pelo XSD, e o `XmlWriter` lança | `ArgumentException` ao gravar | `ReportValidatorTests.NameWithCharacterXmlCannotHold_ReturnsInvalidNameWithCustomerId` |
| Concessão em mês fechado com timeout na primeira chamada | Efetivada hoje pelo reenvio | `GrantLoanHandlerTests.Grant_DateInClosedPeriod_ThrowsWithoutSavingOrPosting` |
| Conexão fechada sem soltar a trava de sessão | A trava fica no pool até a conexão ser reutilizada | `SqlLoanLockTests.Acquire_FailsAfterLockGranted_DoesNotLeaveItHeld`, `Release_Fails_DoesNotLeaveItHeld` |
| Espera pela trava sem `@LockTimeout` | `SqlException` aos 30 s | `SqlLoanLockTests.Acquire_WhileHeldElsewhere_ThrowsConflictBeforeCommandTimeout` |

**Falhas provocadas na stack compose isolada:**

| Falha | Resultado |
|---|---|
| API parada durante o worker | 7 tentativas em ~31 s, código de saída 1, nada no bucket |
| Floci parado durante o worker | Código de saída 1 em ~18 s, nada no bucket |
| Reinício do modo agendado com 2026-10 sem arquivo e 2026-11 falhando | Só 2026-11 foi tentado (DEBT-015) |
| Nome `Ana\u0001Teste` numa concessão com saldo | Relatório recusado em todos os modos (BUG-012) |
| `POST /loans` com 200 mil parcelas | `201` em 30,3 s, API com ~958 MiB (BUG-013) |
