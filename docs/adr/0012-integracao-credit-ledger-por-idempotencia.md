# 0012 — Integração do Credit com o Ledger por chave de idempotência, sem transação compartilhada

- **Status:** Aceito
- **Data:** 2026-12-23

## Contexto

Na fase 3, o módulo `Credit` entra no monolito, na mesma `CoreBanking.Api` do ledger. A concessão de um empréstimo e o pagamento de uma parcela precisam gerar lançamentos no ledger: a concessão debita a conta `1.6.1` (empréstimos a receber) e credita a conta do cliente, e o pagamento faz o inverso.

Os dois módulos têm um `DbContext` cada (`CreditDbContext` no schema `credit`, `LedgerDbContext` no schema `ledger`), na mesma database. O Credit só enxerga o `CoreBanking.Ledger.Contracts`, regra que o teste de arquitetura `CreditAssemblies_DependOnlyOnLedgerContracts` verifica ([ADR 0001](0001-monolito-modular-na-fase-1.md)).

Sem uma transação que cubra os dois módulos, cada operação tem duas gravações separadas: o contrato no Credit e o lançamento no ledger. Entre elas, o processo pode cair, o banco pode ficar indisponível, ou a resposta do ledger pode se perder depois do commit. Nenhum desses casos pode deixar um lançamento em dobro nem um contrato ativo sem lançamento.

Até a fase 2, a idempotência do ledger morava no host HTTP ([auditoria da fase 1](../auditoria/2026-12-07-auditoria-fase-1.md), DEBT-001). Uma chamada dentro do processo não teria a trava, o registro da chave nem o retry.

## Decisão

**O Credit chama o ledger por um serviço público, `ILedgerPostingService`, com uma chave de idempotência determinística. O contrato é gravado pendente antes da chamada e só vira efetivado com a confirmação do ledger. Um serviço em segundo plano reenvia os pendentes com a mesma chave.**

### Executor no módulo (DEBT-001)

O `IdempotentExecutor` saiu do host para o `Ledger.Infrastructure`. O HTTP e o `ILedgerPostingService` passam pelo mesmo caminho: trava da chave, replay, operação e registro da chave no mesmo commit, com até 3 tentativas em conflito de concorrência ([ADR 0007](0007-idempotencia-por-chave-na-mesma-transacao.md)).

O teste `ApiErrorHandling_DoesNotUseLedgerPersistence` impede que o tratamento de erros da API volte a usar o `LedgerDbContext`.

### Contrato público

O pedido (`LedgerPostingRequest`) leva data, descrição, referência externa e linhas com **código de conta**, nunca entidades ou ids internos. Quando o ledger não confirma, há dois casos:

- **Erro de regra:** chega como `LedgerRejectedException`, com o código do ledger (por exemplo, `account.insufficient_balance`).
- **Falha técnica:** qualquer outra exceção. Uma chave já lançada com outro pedido também é falha técnica, e não recusa: o ledger guardou aquele lançamento, e o Credit não pode desfazer o lado dele.

### Chave determinística

As chaves são `loan-grant:{contrato}:{data}` e `loan-payment:{contrato}:{parcela}:{data}`, com a data do lançamento. Um reenvio minutos ou dias depois gera a mesma chave, e o ledger responde com o lançamento já feito em vez de lançar de novo.

O ledger grava essas chaves com o prefixo `module:` e não as apaga, então o reenvio é seguro em qualquer prazo ([ADR 0007](0007-idempotencia-por-chave-na-mesma-transacao.md), "Chaves de outros módulos").

### Pendente → efetivado

O contrato é gravado `PendingGrant` (a parcela, `PendingPosting`) num commit do Credit, e só então o ledger é chamado. Com a confirmação, o contrato vira `Active` (a parcela, `Paid`). A data efetiva da concessão e do pagamento é a data que o ledger confirmou.

### Erro de regra e falha técnica

**Uma recusa do ledger é definitiva.** A concessão vira `Rejected`, com o código guardado no contrato, e o pagamento volta a `Open`. A API responde `422` com o código do ledger.

**Uma falha técnica (banco fora do ar, timeout) deixa o contrato pendente,** e a API responde `202`. O `PendingPostingsResender` (`BackgroundService`) reenvia os pendentes a cada 30 s (`Credit:ResendInterval`), com a mesma requisição e a mesma chave, até ter uma resposta.

**Um `500` não garante que nada aconteceu.** Se o `SaveChanges` do Credit falhar depois de o ledger confirmar, o contrato fica pendente, e o reenvio o efetiva por replay.

### Data já fechada no pedido

Antes de gravar o pendente, o Credit consulta o calendário do ledger (`IAccountingPeriodLookup`, no `Ledger.Contracts`). Uma data num mês já fechado recebe o mesmo `422 entry.booking_date_in_closed_period` que o ledger daria, sem gravar nada.

Sem essa consulta, uma falha técnica na primeira chamada deixaria a operação para o reenvio, que a efetivaria hoje.

### Redatação após o fechamento

O mês do lançamento pode fechar enquanto ele está pendente. Nesse caso, o reenvio recebe `entry.booking_date_in_closed_period`. O Credit troca a data do lançamento para hoje, grava a troca e reenvia com a chave da nova data.

- **Por que não há risco de lançar duas vezes:** a chave antiga nunca foi efetivada. Se tivesse sido, o executor faria replay antes de conferir a data. E não pode mais ser, porque o período fechado a barra.
- **Por que a troca é gravada antes da chamada:** se essa resposta também se perder, o próximo reenvio usa a data nova, e não a antiga.

Os vencimentos não mudam.

### Trava por contrato

A requisição e o reenvio podem tratar o mesmo contrato ao mesmo tempo. Cada um pega uma trava por contrato (`sp_getapplock` de sessão, `ILoanLock`) antes de chamar o ledger e relê o contrato depois de obtê-la.

- **Sem a trava,** uma chamada podia ser recusada e a outra aceita logo depois, e o pagamento voltaria a `Open` com o cliente já debitado.
- **Com a trava,** dois pagamentos da mesma parcela são feitos um depois do outro, mesmo com datas e chaves diferentes. O segundo encontra a parcela paga e recebe o estado atual (mesmo valor) ou `422 loan.installment_already_paid`.
- **Segunda barreira:** o `rowversion` dos contratos e das parcelas, caso algum caminho grave sem a trava.
- **Espera:** no máximo 10 s. Depois disso, a API responde `409 concurrency.conflict`, e o reenvio deixa aquele contrato para o ciclo seguinte.
- **Falha ao pegar ou soltar a trava:** a conexão é descartada em vez de voltar ao pool com a trava presa.

### Idempotência HTTP do crédito

**Concessão:** o `POST /loans` grava a chave e o hash da requisição no próprio contrato (índice único no schema `credit`), sem usar a tabela do ledger. Repetir a requisição devolve o contrato no estado atual. Uma concessão recusada devolve de novo o mesmo `422`, com o mesmo código, porque o código fica no contrato (`RejectionCode`).

**Pagamento:** é reconhecido pela parcela. Repetir o pagamento de uma parcela paga ou pendente, com o mesmo valor, devolve o estado atual sem chamar o ledger, mesmo com outra chave ou outra data.

Essas rotas não enviam `Idempotent-Replayed`, porque devolvem o estado atual, e não uma resposta gravada.

## Alternativas consideradas

- **Transação compartilhada entre `CreditDbContext` e `LedgerDbContext`:** com a mesma database, uma `DbConnection` e uma transação comuns dariam atomicidade sem estado pendente. Mas o Credit precisaria enxergar a infraestrutura do ledger, e os dois módulos ficariam presos à mesma database.
  - A extração de um deles, como a da conciliação ([ADR 0011](0011-extracao-da-conciliacao-para-servico-proprio.md)), deixaria de ser só uma mudança de composição.
- **Two-phase commit (transação distribuída):** coordenaria duas databases ou dois serviços com um coordenador (MSDTC, XA). Foi recusado por três motivos:
  - o .NET só tem transação distribuída no Windows, e não no contêiner Linux deste projeto;
  - a operação fica bloqueada enquanto um participante não responde;
  - o coordenador vira um ponto de falha.

  O estado pendente com reenvio idempotente dá o mesmo resultado final sem bloquear ninguém.
- **O Credit chamar a API HTTP do ledger:** dispensaria a refatoração do DEBT-001. Mas seria uma chamada de rede dentro do mesmo processo, com serialização, porta e autenticação a manter, para o mesmo efeito.
  - Se o ledger virar um serviço próprio, essa passa a ser a implementação do `ILedgerPostingService`, e o Credit não muda: as chaves continuam as mesmas, e o código do ProblemDetails vira o `LedgerRejectedException`.
- **Mensagem do Credit para o ledger por RabbitMQ:** reaproveitaria o outbox e o retry da fase 2 ([ADR 0010](0010-mensageria-com-rabbitmq-client.md)). Mas a resposta do ledger (recusa por saldo, por exemplo) precisaria de uma fila de volta, e a API não teria como responder `201` ou `422` na mesma requisição.
  - Para um chamador que espera a resposta, a chamada direta com reenvio é mais simples.
- **Chave nova (GUID) a cada tentativa:** um reenvio depois de uma resposta perdida lançaria em dobro. A chave precisa vir do negócio, para que toda tentativa da mesma operação gere a mesma chave.

## Consequências

- **Sem lançamento em dobro.** Três testes cobrem os casos:
  - uma resposta perdida depois do commit é resolvida por replay (`Resend_AfterLostResponse_DoesNotDuplicateEntry`);
  - o ledger fora do ar deixa o contrato pendente até o reenvio (`LedgerUnavailable_LeavesPendingThenResenderCompletes`);
  - a redatação usa uma chave nova só quando a antiga não pode mais ser efetivada (`Resend_ClosedPeriod_RedatesToTodayWithNewKey`).
- **O cliente vê o estado intermediário:** um `202` quer dizer "gravado, esperando o ledger". O contrato pendente não entra no saldo devedor: a posição só conta o que o ledger confirmou.
- **Custo da trava:** cada concessão ou pagamento segura uma conexão do Credit enquanto espera o ledger. Com o ledger lento, as conexões se esgotam antes no Credit.
- **Registros permanentes:** cada lançamento do Credit deixa um registro de chave que não expira no ledger.
- **Chave já lançada com outro pedido:** só acontece se uma mudança no código alterar o que o Credit envia para uma operação pendente (a descrição, por exemplo). A operação fica pendente, com um log de erro a cada reenvio, até alguém resolver no banco.
- **Divergência depois de um estorno manual (limite documentado):** o ledger permite estornar qualquer lançamento, inclusive o de uma concessão (`POST /journal-entries/{id}/reversal`). O Credit não fica sabendo: o contrato continua com o saldo devedor, e a conta `1.6.1` não.
  - **Efeito:** desse mês em diante, a carteira por contrato (razão auxiliar) não fecha com a `1.6.1` (razão geral). O relatório regulatório é recusado com `position.ledger_mismatch`, sem enviar nada. Não há no Credit uma função de ajuste.
  - **A recusa é o comportamento desejado:** um relatório que não bate com a contabilidade não deve chegar ao regulador.
  - **Em produção,** o estorno de uma operação de crédito passaria pelo próprio Credit, que lançaria e ajustaria o contrato juntos.
- **Extração futura:** o Credit pode virar um serviço próprio trocando a implementação do `ILedgerPostingService` por um cliente HTTP, sem mudar o fluxo pendente → efetivado.
