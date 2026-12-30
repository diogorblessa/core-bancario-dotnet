# API

A API do ledger e do crédito roda em `http://localhost:8080`. O ledger é a contabilidade do sistema: registra cada operação como um lançamento. As rotas da conciliação estão em [Conciliação](conciliacao.md).

Toda rota pede um token, e o papel que vem nele decide o que a pessoa ou a máquina pode fazer. Ver [Login local](ambiente-local.md#login-local).

## Experimentar

O arquivo [`CoreBanking.Api.http`](../src/Hosts/CoreBanking.Api/CoreBanking.Api.http) traz um fluxo completo para a extensão REST Client do VS Code. Ele:

- cadastra dois clientes e procura um pelo nome;
- deposita, transfere e consulta o saldo numa data;
- estorna um lançamento e fecha um período;
- concede e paga um empréstimo;
- provoca os erros mais comuns.

Com o `docker compose up` rodando, execute as requisições de cima para baixo. As primeiras pegam os tokens que as outras usam.

A última seção é à parte. Ela é o passo do estorno no [roteiro do relatório regulatório](relatorio-regulatorio.md#roteiro-arquivo-no-bucket-e-relatório-recusado) e precisa de um banco com a [carteira fictícia](#carteira-fictícia).

## Rotas

### Clientes e contas

| Método e rota | O que faz | Sucesso |
|---|---|---|
| `POST /customers` | Cadastra o cliente (nome e CPF) e abre a conta de depósito dele | `201` com `customerId`, `accountId`, `accountCode` |
| `GET /customers?search=&page=1&pageSize=50` | Clientes com a conta de depósito, em ordem de nome (até 200 por página). `search` é opcional e procura uma parte do nome, sem diferenciar maiúsculas nem acentos | `200` com `totalItems` e `items`: `customerId`, `name`, `document` (CPF mascarado, `***.456.789-**`), `accountId`, `accountCode` e `accountStatus` |
| `GET /customers/{id}` | Um cliente pelo id | `200` com os mesmos campos de um item da lista |
| `GET /accounts/{id}/balance?asOf=yyyy-MM-dd` | Saldo hoje ou numa data passada | `200` com `balance` |
| `GET /accounts/{id}/entries?asOf=yyyy-MM-dd&page=1&pageSize=50` | Extrato paginado (até 200 por página), do lançamento mais antigo ao mais recente. Com `asOf`, só até a data, como o saldo; sem ela, todos | `200` com `totalItems` e `items` |
| `GET /accounts/by-code/{code}/balance?asOf=yyyy-MM-dd` | Saldo de uma conta interna, hoje ou numa data passada (por exemplo, `1.6.1`, empréstimos a receber) | `200` com `balance` |
| `GET /accounts/by-code/{code}/entries?date=yyyy-MM-dd` | Partidas de uma conta interna numa data contábil, paginadas como o extrato. É a fonte do gerador de extrato (conta `1.1.2`) | `200` |
| `POST /accounts/{id}/close` | Encerra uma conta de cliente com saldo zero | `204` |

### Lançamentos

| Método e rota | O que faz | Sucesso |
|---|---|---|
| `POST /deposits` | Depósito numa conta de cliente | `201` com `journalEntryId` |
| `POST /withdrawals` | Saque de uma conta de cliente | `201` com `journalEntryId` |
| `POST /transfers` | Transferência entre duas contas de cliente | `201` com `journalEntryId` |
| `POST /journal-entries/{id}/reversal` | Estorna um lançamento com um lançamento inverso | `201` com o `journalEntryId` do estorno |

### Períodos

| Método e rota | O que faz | Sucesso |
|---|---|---|
| `GET /periods` | Períodos contábeis, do mês atual ao primeiro do calendário, e o próximo a fechar | `200` com `nextToClose`, `nextToCloseHasEnded` e `periods`: `period` e `isClosed` |
| `GET /periods/{yyyy-MM}` | Situação de um período | `200` |
| `POST /periods/{yyyy-MM}/close` | Fecha o período contábil | `200` com `period`, `isClosed` |

### Crédito

| Método e rota | O que faz | Sucesso |
|---|---|---|
| `POST /loans` | Concede um empréstimo sem juros: principal, data opcional e parcelas que somam o principal | `201` com o contrato `Active`, ou `202` se ficou `PendingGrant` |
| `POST /loans/{id}/payments` | Paga a próxima parcela em aberto, pelo valor exato (`number`, `amount`, `paymentDate` opcional) | `200` com a parcela `Paid`, ou `202` se ficou `PendingPosting` |
| `GET /loans?asOf=yyyy-MM-dd&page=1&pageSize=50` | Contratos com saldo devedor na data, com o cliente e o saldo por faixa de vencimento (vencido, até 90 dias, mais de 90 dias) | `200` |

### Relatórios

| Método e rota | O que faz | Sucesso |
|---|---|---|
| `GET /reports` | Arquivos do [relatório regulatório](relatorio-regulatorio.md), do mês mais recente ao mais antigo. Um mês tem um arquivo por execução | `200` com `referenceMonth`, `fileName`, `generatedAt`, `size` (em bytes) e `sha256` |
| `GET /reports/{yyyy-MM}/{arquivo}` | Baixa um arquivo da lista | `200` com o XML como anexo |

## Regras de negócio

### Partidas dobradas

Todo lançamento tem ao menos duas partidas, e a soma dos débitos é igual à dos créditos. Por exemplo, um depósito debita a conta de liquidação (`1.1.2`, ativo) e credita a conta do cliente (`4.1.1.NNNNNN`, passivo).

### Saldo

Só as contas de cliente guardam saldo, e ele nunca fica negativo. O saldo numa data é sempre recalculado a partir das partidas ([ADR 0006](adr/0006-saldo-armazenado-so-em-contas-de-cliente.md)).

### Data contábil

A data contábil é o dia em que a operação conta para a contabilidade. Depósito, saque, transferência e estorno a recebem no campo `bookingDate`.

- Sem o campo, vale a data de hoje no fuso de São Paulo.
- A data pode ser retroativa, desde que o período esteja aberto ([ADR 0005](adr/0005-data-contabil-com-fechamento-mensal.md)).
- O calendário começa em `2026-01` ([ADR 0009](adr/0009-periodo-inicial-do-calendario-contabil.md)).

### Períodos

Os períodos são mensais. Eles fecham em ordem, a partir de `2026-01`, e só depois de terminados. Nenhum lançamento entra num período fechado.

### Estorno

O estorno não apaga nada. Ele gera um lançamento novo, com os lados invertidos.

- Cada lançamento pode ser estornado uma vez, e um estorno não pode ser estornado.
- A data do estorno não pode ser anterior à do original.
- O corpo da requisição é opcional.

### Segunda barreira, no banco

Um script manual ou uma migration errada pode gravar sem passar pelo domínio. Para esses casos, o banco também recusa:

- partida com valor zero ou negativo;
- partida com lado inválido;
- saldo negativo em conta de cliente;
- alteração ou exclusão de lançamentos pelo login da API (ver [Logins do banco](ambiente-local.md#logins-do-banco)).

As três primeiras são `CHECK` constraints.

## Idempotência no ledger

Se a rede cai antes da resposta, o cliente precisa reenviar sem lançar duas vezes. Por isso toda escrita do ledger exige o header `Idempotency-Key`, com até 100 caracteres.

| O que chega | O que a API faz |
|---|---|
| Chave nova | Executa a operação e grava a resposta |
| A mesma chave, com a mesma requisição | Devolve a resposta gravada, com o header `Idempotent-Replayed: true`, e não lança de novo |
| A mesma chave, com outro corpo ou outra rota | Recusa |

O motivo das escolhas está no [ADR 0007](adr/0007-idempotencia-por-chave-na-mesma-transacao.md).

## Concorrência

Duas operações na mesma conta ao mesmo tempo não sobrescrevem o saldo uma da outra. A que perde a disputa é repetida automaticamente, até 3 tentativas. Só então a API responde `409` ([ADR 0008](adr/0008-concorrencia-otimista-nas-contas-e-bloqueio-no-calendario.md)).

![Fluxo de uma escrita: o filtro confere a chave, o executor trava e busca a chave no banco, o handler grava o lançamento, e tudo é confirmado numa transação só](architecture/fluxo-escrita.png)

## Crédito

### A chamada ao ledger

A concessão e o pagamento lançam no ledger, mas os dois módulos não compartilham uma transação. O contrato é gravado como pendente, e só depois o ledger é chamado.

| Resposta | O que aconteceu |
|---|---|
| `201` ou `200` | O ledger confirmou o lançamento |
| `202` | O ledger não respondeu. Um serviço em segundo plano reenvia o lançamento, com a mesma chave, até ter resposta |
| `422` | O ledger recusou. O código é o do próprio ledger, por exemplo `account.insufficient_balance` |

Uma data num mês já fechado é recusada antes de gravar o contrato, com o mesmo código que o ledger daria.

### Requisições repetidas

As rotas de crédito também exigem o `Idempotency-Key`, mas devolvem o estado atual do contrato em vez de uma resposta gravada. Por isso não enviam `Idempotent-Replayed`.

- **`POST /loans`:** a chave e o hash da requisição ficam no próprio contrato. Reenviar a mesma requisição devolve o contrato no estado atual. Se a concessão foi recusada, devolve o mesmo `422`, com o mesmo código.
- **`POST /loans/{id}/payments`:** o pagamento é reconhecido pela parcela. Repetir o pagamento de uma parcela paga ou pendente, com o mesmo valor, não lança de novo. Isso vale mesmo com outra chave ou outra data.

## Carteira fictícia

Este comando preenche um banco vazio, só pela API:

```bash
dotnet run --project tools/CoreBanking.PortfolioSeeder -- --base-url http://localhost:8080 --seed 2026 --client-secret operations-dev-secret-2026
```

Ele cria:

- 30 clientes, com um depósito para cada;
- 50 empréstimos, concedidos desde `2026-01`;
- os pagamentos das parcelas vencidas, menos os de uns 10% dos contratos, que ficam em atraso.

Depois, fecha os períodos de `2026-01` até o penúltimo mês completo e deixa o último aberto.

**Fechar um período não tem volta.** Rode num banco que você pode recriar.

Cada escrita usa uma chave fixa. Rodar de novo no mesmo mês só repete as respostas, desde que seja dentro dos 7 dias em que o ledger guarda as chaves.

## Erros e logs

Os erros de requisição e de negócio saem no formato ProblemDetails ([RFC 9457](https://www.rfc-editor.org/rfc/rfc9457)), com um `code` estável:

```json
{
  "status": 422,
  "detail": "Insufficient balance.",
  "code": "account.insufficient_balance",
  "traceId": "00-544de755e27203dbb2b43538de619b83-8c8a641659a327f7-00"
}
```

A lista de códigos está em [Códigos de erro](#códigos-de-erro).

### Do erro ao log

Os logs saem em JSON no console:

- API: `docker compose logs api`
- Serviço de conciliação: `docker compose logs reconciliation`

O `TraceId` de cada linha de log é o trecho do meio do `traceId` da resposta (`544de755…` no exemplo). Com ele, um erro devolvido ao cliente leva direto às linhas daquela requisição.

### O que fica registrado

- **Quem fez cada requisição:** o método, o caminho, o status, o usuário (`UserId`, o `sub` do token) e o cliente (`ClientId`, o `azp`). Vale para toda requisição autenticada, inclusive as leituras e as recusas.
- **A chave das escritas:** a `IdempotencyKey`.
- **As mensagens com falha na conciliação:** uma linha `Error` para cada uma que vai para a fila de mensagens mortas (DLQ).

A query string fica de fora, porque a busca de clientes pode trazer um CPF.

Quando um token é recusado, o header `WWW-Authenticate` da resposta traz um resumo do motivo. O erro completo vai para o log.

## Documentação da API

As duas APIs publicam o próprio contrato em OpenAPI 3.1, gerado do código. Com o `docker compose up` rodando:

| API | Swagger UI | Documento |
|---|---|---|
| `CoreBanking.Api` | `http://localhost:8080/swagger` | `http://localhost:8080/openapi/v1.json` |
| `CoreBanking.Reconciliation.Service` | `http://localhost:8082/swagger` | `http://localhost:8082/openapi/v1.json` |

- **Login:** a página abre sem token. O botão *Authorize* leva ao Keycloak, e as chamadas seguintes usam o token de quem entrou. O login só funciona nas portas 8080 e 8082 do compose, e não numa API iniciada por `dotnet run`.
- **Configuração:** `OpenApi:Enabled` é `true` no compose e em Development. Sem ela, as duas rotas deixam de existir.
- **Versão no Git:** cada build grava os documentos em [`openapi/`](../openapi/), e o CI falha se o resultado for diferente do que está no Git. Quem muda uma rota ou um tipo de resposta commita o documento novo no mesmo PR.

O gerador não enxerga tudo. O código declara o tipo de resposta das escritas, o header `Idempotency-Key`, o login, o `code` do ProblemDetails e os valores com 2 casas decimais. Testes conferem cada um no documento.

## Códigos de erro

### Requisição e login

| HTTP | Código | Quando |
|---|---|---|
| 400 | `request.invalid` | JSON malformado, data inválida, número fora do intervalo do tipo, `status` desconhecido no filtro da conciliação ou campo obrigatório ausente no envio do extrato |
| 401 | `auth.unauthenticated` | Sem token, ou token vencido, de outro emissor ou para outra API. Sem token, também numa rota inexistente |
| 403 | `auth.forbidden` | Token válido, mas o papel não permite a operação |
| 404 | `request.route_not_found` | Rota inexistente |
| 405 | `request.method_not_allowed` | Método HTTP que a rota não aceita |
| 415 | `request.unsupported_media_type` | Corpo sem `Content-Type: application/json` |
| 422 | `query.invalid_page`, `query.invalid_page_size` | Página menor que 1 ou além da última possível; tamanho fora de 1 a 200 |

### Idempotência e concorrência

| HTTP | Código | Quando |
|---|---|---|
| 400 | `idempotency.key_required` | Escrita sem o header `Idempotency-Key` |
| 400 | `idempotency.invalid_key` | Header com mais de um valor, com mais de 100 caracteres ou começando com `module:` (reservado) |
| 422 | `idempotency.key_reuse_mismatch` | Chave já usada com outra requisição |
| 409 | `concurrency.conflict` | Conflito de concorrência que persistiu depois das 3 tentativas. No crédito, sem novas tentativas, ou contrato ocupado por outra operação por mais de 10 s |

### Clientes e contas

| HTTP | Código | Quando |
|---|---|---|
| 404 | `customer.not_found`, `loan.not_found` | Cliente inexistente na consulta por id ou na concessão, ou pagamento de um contrato inexistente |
| 404 | `account.not_found`, `journal_entry.not_found` | Conta ou lançamento inexistente. Nas rotas por código, também uma conta de cliente |
| 422 | `customer.name_required`, `customer.name_too_long`, `customer.invalid_name` | Nome vazio, com mais de 200 caracteres ou com caractere de controle ou que o XML não aceita |
| 422 | `customer.document_required`, `customer.invalid_document` | CPF ausente ou com dígito verificador inválido |
| 422 | `customer.document_already_registered` | CPF já cadastrado |
| 422 | `account.insufficient_balance` | Saque ou transferência maior que o saldo |
| 422 | `account.closed` | Lançamento numa conta encerrada |
| 422 | `account.not_customer_account` | Operação de cliente numa conta interna |
| 422 | `account.balance_not_zero`, `account.already_closed`, `account.cannot_close_internal` | Encerramento com saldo, repetido ou de conta interna |
| 422 | `balance.as_of_in_future` | Saldo pedido para uma data futura |

### Lançamentos

| HTTP | Código | Quando |
|---|---|---|
| 422 | `money.negative`, `money.invalid_scale` | Valor negativo ou com mais de 2 casas decimais |
| 422 | `money.out_of_range` | Valor ou saldo resultante acima do que o banco armazena |
| 422 | `posting.non_positive_amount` | Valor zero |
| 422 | `entry.description_required`, `entry.description_too_long` | Descrição vazia ou com mais de 200 caracteres |
| 422 | `entry.external_reference_required`, `entry.external_reference_too_long` | Depósito ou saque sem referência externa, ou com mais de 100 caracteres |
| 422 | `entry.booking_date_in_future` | Data contábil depois de hoje |
| 422 | `entry.booking_date_before_calendar_start` | Data contábil antes de `2026-01-01` |
| 422 | `entry.booking_date_in_closed_period` | Data contábil num período fechado |
| 422 | `entry.already_reversed`, `entry.cannot_reverse_reversal` | Estorno repetido, ou estorno de um estorno |
| 422 | `entry.reversal_before_original` | Estorno com data contábil anterior à do lançamento original |
| 422 | `transfer.same_account` | Origem igual ao destino |

### Períodos

| HTTP | Código | Quando |
|---|---|---|
| 422 | `period.invalid_format` | Período fora do formato `yyyy-MM` |
| 422 | `period.already_closed`, `period.out_of_order`, `period.not_ended` | Fechamento repetido, fora de ordem ou de um mês que não terminou |

### Crédito

| HTTP | Código | Quando |
|---|---|---|
| 422 | `loan.invalid_amount` | Principal ou parcela zero, negativo, com mais de 2 casas ou acima do limite |
| 422 | `loan.invalid_schedule`, `loan.schedule_mismatch` | Sem parcelas ou com mais de 420, vencimentos fora de ordem ou não posteriores à concessão, ou parcelas que não somam o principal |
| 422 | `loan.not_active`, `loan.installment_already_paid` | Pagamento de contrato pendente, recusado ou quitado, ou de parcela já paga com outro valor |
| 422 | `loan.installment_out_of_order`, `loan.partial_payment_not_supported` | Parcela que não é a próxima em aberto, ou valor diferente do da parcela |
| 422 | `loan.payment_pending`, `loan.payment_before_grant` | Outra parcela esperando o ledger, ou data de pagamento anterior à concessão |

### Relatórios e extrato

| HTTP | Código | Quando |
|---|---|---|
| 404 | `report.not_found` | Download de um relatório que não está no bucket |
| 404 | `statement.not_found` | Conciliação de uma data sem extrato enviado |
| 413 | `request.too_large` | Extrato com mais de 5 MB |
| 422 | `statement.missing_header` | Extrato sem o cabeçalho `external_reference,date,amount` na primeira linha |
| 422 | `statement.invalid_lines` | Extrato com linhas inválidas. Cada item de `errors` traz `invalid_field_count`, `invalid_date`, `date_mismatch`, `invalid_amount`, `missing_reference` ou `reference_too_long` |
| 422 | `statement.invalid_encoding` | Extrato que não está em UTF-8 (por exemplo, salvo em Latin-1) |
| 422 | `statement.too_many_lines` | Extrato com mais de 50.000 linhas |

### Códigos que a API não chega a devolver

`entry.unbalanced`, `entry.too_few_postings`, `posting.invalid_side`, `loan.not_pending_grant` e `loan.payment_not_pending` protegem regras internas do domínio. Os handlers sempre montam lançamentos válidos e só mudam o estado de um contrato quando a mudança é permitida.
