# 0011 — Extração da conciliação para um serviço próprio

- **Status:** Aceito
- **Data:** 2026-12-19

## Contexto

Desde a fase 2, a conciliação é um módulo do monolito ([ADR 0001](0001-monolito-modular-na-fase-1.md)): 4 projetos `CoreBanking.Reconciliation.*`, schema `reconciliation` na database `CoreBanking` e hospedagem na `CoreBanking.Api`, junto do ledger. Três regras já valiam antes da extração:

- **Código:** os projetos da conciliação só referenciam o `CoreBanking.Ledger.Contracts`. O teste de arquitetura (`ModuleBoundaryTests`, com NetArchTest) falha se algum deles enxergar o domínio, a aplicação ou a infraestrutura do ledger.
- **Dados:** nenhuma consulta cruza os schemas. O que a conciliação sabe do ledger chega pelo evento `JournalEntryPosted` e vira um `LedgerItem` no schema dela.
- **Comunicação:** só pelo RabbitMQ, mesmo dentro do mesmo processo ([ADR 0010](0010-mensageria-com-rabbitmq-client.md)). A conciliação lê `ConnectionStrings:Reconciliation` desde o início.

Com os dois módulos no mesmo processo, não dá para publicar uma versão de um sem republicar o outro, nem escalar um sem multiplicar o outro. Uma falha que derrube o processo (memória, um bug no consumidor que escape do tratamento) também para os lançamentos.

## Decisão

**A conciliação passa a rodar num host próprio, `CoreBanking.Reconciliation.Service`, com database própria, `CoreBankingReconciliation`. O código dos módulos não muda: muda só a composição.**

- **Host:** um `Program.cs` que só compõe: health (`/health` e `/health/ready` com o check do `ReconciliationDbContext`), ProblemDetails, `UseStatusCodePages`, `AddReconciliationModule` e os endpoints `POST /statements` e `GET /reconciliations`. Os endpoints e o `ReconciliationExceptionHandler` saíram da API para esse host. O conversor de valores com 2 casas foi copiado, porque um host não referencia o outro.
- **Erros de leitura do pedido:** na API, o handler do ledger respondia `BadHttpRequestException` (campo do formulário ausente ou ilegível) por toda a aplicação. No serviço, o handler da conciliação passou a responder esses casos com `400 request.invalid`, o mesmo contrato de antes.
- **Database:** `CoreBankingReconciliation`, no mesmo container de SQL Server. O passo de inicialização do banco (`db-init`) a cria se ela não existe; até a fase 3, quem a criava era o migrator da conciliação. Em produção, a string de conexão apontaria para outro servidor, sem mudança de código.
- **Compose:** `reconciliation-migrator` e `reconciliation` (porta `8082`) a partir do `Dockerfile` do serviço, que só copia o `Ledger.Contracts` do ledger. A `api` não tem mais a string `Reconciliation` nem o migrator da conciliação. Nenhum dos dois hosts depende do outro nem do `rabbitmq` no `depends_on`.
- **CI:** o smoke test chama também o `/health/ready` da porta `8082`.

## Alternativas consideradas

- **Manter o monolito modular:** é a escolha certa para um time pequeno, sem necessidade de escala própria, e com a fronteira ainda mudando. Aqui a fronteira já estava estável e protegida por teste, e mostrar que a extração é barata é um dos objetivos do projeto.
- **Serviço novo apontando para o schema antigo, na mesma database:** evitaria perder os dados de desenvolvimento, mas deixaria os dois serviços acoplados pelo banco: um backup, uma migração ou um pico de carga de um afetaria o outro. Database por serviço é a regra.
- **Migrar os dados do schema `reconciliation` para a database nova:** só há dados de desenvolvimento, e o estado da conciliação é reconstruível (os eventos do ledger e os extratos podem ser reenviados). Um script de migração seria código sem uso depois de uma execução.

## Consequências

- **Mais fácil:** deploy e escala da conciliação independentes do ledger. Uma queda do serviço não para os lançamentos: o outbox publica e os eventos esperam na fila `reconciliation.journal-entries` até o serviço voltar.
- **Mais caro:** mais um processo, uma database, um migrator e um smoke test para manter. A consistência eventual fica explícita: um depósito aparece na conciliação depois, e esse atraso pode ser longo se o serviço estiver fora. Seguir uma operação entre os dois processos fica mais difícil. Hoje o `MessageId` (o `Id` do outbox) é o elo; em produção entraria tracing distribuído (OpenTelemetry).
- **Contrato versionado:** com deploys separados, o evento precisa evoluir de forma compatível. O `Type` já carrega a versão (`ledger.journal_entry_posted.v1`).
- **Dados antigos:** o que a conciliação tinha no schema `reconciliation` da database `CoreBanking` não migra. Em desenvolvimento, o serviço começa vazio, e o schema antigo fica sem uso. Quem quiser pode apagá-lo à mão.
- **O que provou que estava pronto:** os testes de domínio, de aplicação e de arquitetura passaram sem nenhuma mudança, e `src/Modules` ficou intocado. Mudaram só os hosts, o compose, o CI e os testes de integração, que agora sobem os dois hosts (a API publica, o serviço consome).
