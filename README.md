# Core bancário em .NET

Um mini core bancário de portfólio. O núcleo é um **ledger contábil por partidas dobradas**. Os eventos do ledger alimentam uma **conciliação** contra um extrato externo, e um **relatório regulatório de crédito** é gerado a partir de contratos cujos saldos vivem no ledger.

> Todos os dados são fictícios. O relatório regulatório é **inspirado** no layout do Documento 3040 (SCR) do Banco Central, de forma simplificada e **sem nenhuma pretensão de conformidade real**.

## Arquitetura

Arquitetura-alvo, ao fim da fase 3:

```mermaid
flowchart LR
    subgraph Monolito["CoreBanking.Api (monolito modular)"]
        L[Módulo Ledger]
        C[Módulo Credit<br/>fase 3]
    end
    R[Reconciliation.Service<br/>fase 2]
    W[RegulatoryReporting.Worker<br/>fase 3]
    DB[(SQL Server<br/>schemas por módulo)]
    MQ[[RabbitMQ]]
    S3[(Floci / S3)]
    UI[Frontend React<br/>fase 4]

    L -- outbox --> DB
    L -- relay publica eventos --> MQ
    MQ -- consome --> R
    C -- gera lançamentos --> L
    W -- HTTP: contratos e saldos --> Monolito
    W -- upload do arquivo --> S3
    UI -- HTTP --> Monolito
    UI -- HTTP --> R
    L --- DB
    C --- DB
    R --- DB
```

- **Monolito modular:** cada módulo tem quatro projetos (`Domain`, `Application`, `Infrastructure`, `Contracts`) e um schema próprio no banco. Um módulo só enxerga o `Contracts` de outro. Ver [ADR 0001](docs/adr/0001-monolito-modular-na-fase-1.md).
- **Ledger:** cada operação gera uma transação contábil cujos débitos e créditos sempre fecham em zero. Tem idempotência por chave, concorrência otimista e outbox gravado na mesma transação.
- **Conciliação:** consome os eventos do ledger via RabbitMQ, com retry e fila de mensagens mortas, e concilia contra um extrato externo fictício.
- **Relatório regulatório:** um Worker Service calcula a posição de crédito por cliente, valida contra a contabilidade e contra um XSD, e envia o arquivo para o S3, emulado localmente pelo Floci ([ADR 0003](docs/adr/0003-floci-como-emulador-de-aws.md)).

## Fases

| Fase | Entrega | Status |
|---|---|---|
| 0 | Estrutura do repositório, CI, compose, ADRs iniciais | ✅ Concluída |
| 1 | Ledger: partidas dobradas, idempotência, concorrência, períodos contábeis, outbox | ✅ Concluída |
| 2 | Conciliação: RabbitMQ, outbox relay, retry, dead-letter, extração para serviço próprio | 🚧 Em construção |
| 3 | Crédito e relatório regulatório: Worker Service, validação, XML, upload para S3 | — |
| 4 | Frontend React + TypeScript e deploy curto na AWS | — |

## Como rodar

**Pré-requisitos:** [Docker Desktop](https://www.docker.com/products/docker-desktop/) e, para desenvolver, o [SDK do .NET 10](https://dotnet.microsoft.com/download).

```bash
docker compose up
```

- A API sobe em `http://localhost:8080`. Health check em `http://localhost:8080/health`.
- O serviço de conciliação sobe em `http://localhost:8082`, com database própria ([ADR 0011](docs/adr/0011-extracao-da-conciliacao-para-servico-proprio.md)). Health check em `http://localhost:8082/health`.
- O SQL Server fica em `localhost:1433` (usuário `sa`). A senha padrão de desenvolvimento está em [`.env.example`](.env.example). Para trocar, copie o arquivo para `.env`.
- O RabbitMQ fica em `localhost:5672`, e o painel de gestão em `http://localhost:15672`. Usuário e senha padrão também estão no [`.env.example`](.env.example).

Testes:

```bash
dotnet test
```

Os testes de domínio e da Application rodam em memória, sem Docker (a Application usa fakes escritos à mão no lugar do banco). Os testes de integração sobem containers reais (SQL Server e RabbitMQ) com Testcontainers, então o Docker precisa estar rodando.

Cobertura de código:

```bash
dotnet test --coverage --coverage-output-format cobertura
```

Cada projeto de teste grava um arquivo `.cobertura.xml` em `TestResults/`. Os testes usam o Microsoft.Testing.Platform (ver `global.json`), então a opção `--collect:"XPlat Code Coverage"` do VSTest não funciona aqui.

> **Windows 11:** se o `dotnet test` falhar com "Uma política de Controle de Aplicativo bloqueou este arquivo", é o **Controle inteligente de aplicativos** (Smart App Control) bloqueando os executáveis de teste, que não têm assinatura digital. Em máquina de desenvolvimento, desative-o em *Segurança do Windows → Controle de aplicativos e do navegador*. Dependendo da versão do Windows, religá-lo exige reinstalar o sistema.

## Usando a API

O arquivo [`CoreBanking.Api.http`](src/Hosts/CoreBanking.Api/CoreBanking.Api.http) traz um fluxo completo para a extensão REST Client do VS Code: cadastra dois clientes, deposita, transfere, consulta o saldo numa data, estorna, fecha um período e provoca os erros mais comuns. Execute as requisições de cima para baixo, com o `docker compose up` rodando.

| Método e rota | O que faz | Sucesso |
|---|---|---|
| `POST /customers` | Cadastra o cliente (nome e CPF) e abre a conta de depósito dele | `201` com `customerId`, `accountId`, `accountCode` |
| `POST /deposits` | Depósito numa conta de cliente | `201` com `journalEntryId` |
| `POST /withdrawals` | Saque de uma conta de cliente | `201` com `journalEntryId` |
| `POST /transfers` | Transferência entre duas contas de cliente | `201` com `journalEntryId` |
| `POST /journal-entries/{id}/reversal` | Estorna um lançamento com um lançamento inverso | `201` com o `journalEntryId` do estorno |
| `POST /accounts/{id}/close` | Encerra uma conta de cliente com saldo zero | `204` |
| `POST /periods/{yyyy-MM}/close` | Fecha o período contábil | `200` com `period`, `isClosed` |
| `GET /periods/{yyyy-MM}` | Situação de um período | `200` |
| `GET /accounts/{id}/balance?asOf=yyyy-MM-dd` | Saldo hoje ou numa data passada | `200` com `balance` |
| `GET /accounts/{id}/entries?page=1&pageSize=50` | Extrato paginado (até 200 por página) | `200` |
| `POST /statements` (porta 8082) | Recebe o extrato do banco de uma data (multipart com `date` e `file`, CSV de até 5 MB) e concilia a data. Reenviar a mesma data substitui o extrato | `200` com a conciliação da data |
| `GET /reconciliations?date=yyyy-MM-dd` (porta 8082) | Conciliação de uma data: `summary` com a contagem dos 4 status (`Matched`, `AmountMismatch`, `MissingInStatement`, `MissingInLedger`) e `items` com cada par | `200` |

- **Data contábil:** depósito, saque e transferência aceitam `bookingDate`. Sem ele, vale a data de hoje no fuso de São Paulo. A data pode ser retroativa desde que o período esteja aberto ([ADR 0005](docs/adr/0005-data-contabil-com-fechamento-mensal.md)). O calendário começa em `2026-01` ([ADR 0009](docs/adr/0009-periodo-inicial-do-calendario-contabil.md)).
- **Idempotência:** toda escrita do ledger exige o header `Idempotency-Key` (até 100 caracteres). Reenviar a mesma requisição com a mesma chave devolve a resposta gravada, com o header `Idempotent-Replayed: true`, e não lança de novo. A mesma chave com outro corpo ou outra rota é recusada. O upload do extrato não usa chave, porque reenviar substitui o extrato da data ([ADR 0007](docs/adr/0007-idempotencia-por-chave-na-mesma-transacao.md)).
- **Extrato:** CSV em UTF-8 com o cabeçalho `external_reference,date,amount`, a data de todas as linhas igual à do envio e o valor com ponto decimal e até 2 casas (`-40.50`). Uma linha inválida recusa o arquivo inteiro. A resposta traz as 100 primeiras linhas inválidas em `errors` (`[{ "line": 3, "code": "invalid_amount" }]`, contando o cabeçalho como linha 1) e o total em `invalidLineCount`.
- **Concorrência:** duas operações na mesma conta ao mesmo tempo não sobrescrevem o saldo uma da outra. A perdedora é repetida automaticamente, até 3 tentativas, e só então a API responde `409` ([ADR 0008](docs/adr/0008-concorrencia-otimista-nas-contas-e-bloqueio-no-calendario.md)).

Como uma escrita é processada:

```mermaid
sequenceDiagram
    participant C as Cliente
    participant F as IdempotencyFilter
    participant R as HandlerRunner
    participant H as Handler + domínio
    participant DB as SQL Server (schema ledger)

    C->>F: POST /deposits + Idempotency-Key
    F->>F: valida a chave e calcula o hash da requisição
    F->>R: segue (até 3 tentativas, escopo novo em cada uma)
    R->>DB: BEGIN TRAN e trava a chave (sp_getapplock)
    R->>DB: a chave já existe?
    alt mesma chave e mesmo hash
        DB-->>R: resposta gravada
        R-->>C: replay (Idempotent-Replayed: true)
    else chave nova
        R->>H: executa a operação
        H->>H: regras de negócio, lançamento com débitos = créditos
        R->>DB: lançamento, partidas, saldo (rowversion), outbox e chave, no mesmo COMMIT
        R-->>C: 201 + journalEntryId
    end
```

### Erros e logs

Os erros de requisição e de negócio saem como ProblemDetails ([RFC 9457](https://www.rfc-editor.org/rfc/rfc9457)) com um `code` estável:

```json
{
  "status": 422,
  "detail": "Insufficient balance.",
  "code": "account.insufficient_balance",
  "traceId": "00-544de755e27203dbb2b43538de619b83-8c8a641659a327f7-00"
}
```

Os logs da API saem em JSON no console (`docker compose logs api`). O `TraceId` de cada linha de log é o trecho do meio do `traceId` da resposta (`544de755…` no exemplo), então um erro devolvido ao cliente leva direto às linhas de log daquela requisição. As escritas também registram a `IdempotencyKey`.

## Regras de negócio e códigos de erro

- **Partidas dobradas:** todo lançamento tem ao menos duas partidas e a soma dos débitos é igual à dos créditos. Um depósito debita a conta de liquidação (`1.1.2`, ativo) e credita a conta do cliente (`4.1.1.NNNNNN`, passivo).
- **Saldo:** só as contas de cliente guardam saldo, e ele nunca fica negativo. O saldo numa data é sempre recalculado a partir das partidas ([ADR 0006](docs/adr/0006-saldo-armazenado-so-em-contas-de-cliente.md)).
- **Estorno:** não apaga nada. Gera um lançamento novo, com os lados invertidos. Cada lançamento pode ser estornado uma vez, e um estorno não pode ser estornado.
- **Períodos:** fecham em ordem, a partir de `2026-01`, e só depois de terminados. Nenhum lançamento entra num período fechado.

| HTTP | Código | Quando |
|---|---|---|
| 400 | `idempotency.key_required` | Escrita sem o header `Idempotency-Key` |
| 400 | `idempotency.invalid_key` | Header com mais de um valor ou com mais de 100 caracteres |
| 400 | `request.invalid` | JSON malformado, data inválida ou número fora do intervalo do tipo |
| 404 | `request.route_not_found` | Rota inexistente |
| 404 | `account.not_found`, `journal_entry.not_found` | Conta ou lançamento inexistente |
| 404 | `statement.not_found` | Conciliação de uma data sem extrato enviado |
| 405 | `request.method_not_allowed` | Método HTTP que a rota não aceita |
| 413 | `request.too_large` | Extrato com mais de 5 MB |
| 415 | `request.unsupported_media_type` | Corpo sem `Content-Type: application/json` |
| 409 | `concurrency.conflict` | Conflito de concorrência que persistiu depois das 3 tentativas |
| 422 | `idempotency.key_reuse_mismatch` | Chave já usada com outra requisição |
| 422 | `customer.name_required`, `customer.name_too_long` | Nome vazio ou com mais de 200 caracteres |
| 422 | `customer.document_required`, `customer.invalid_document` | CPF ausente ou com dígito verificador inválido |
| 422 | `customer.document_already_registered` | CPF já cadastrado |
| 422 | `money.negative`, `money.invalid_scale` | Valor negativo ou com mais de 2 casas decimais |
| 422 | `money.out_of_range` | Valor ou saldo resultante acima do que o banco armazena |
| 422 | `posting.non_positive_amount` | Valor zero |
| 422 | `entry.description_required`, `entry.description_too_long` | Descrição vazia ou com mais de 200 caracteres |
| 422 | `entry.external_reference_required`, `entry.external_reference_too_long` | Depósito ou saque sem referência externa, ou com mais de 100 caracteres |
| 422 | `entry.booking_date_in_future` | Data contábil depois de hoje |
| 422 | `entry.booking_date_before_calendar_start` | Data contábil antes de `2026-01-01` |
| 422 | `entry.booking_date_in_closed_period` | Data contábil num período fechado |
| 422 | `entry.already_reversed`, `entry.cannot_reverse_reversal` | Estorno repetido, ou estorno de um estorno |
| 422 | `account.insufficient_balance` | Saque ou transferência maior que o saldo |
| 422 | `account.closed` | Lançamento numa conta encerrada |
| 422 | `account.not_customer_account` | Operação de cliente numa conta interna |
| 422 | `account.balance_not_zero`, `account.already_closed`, `account.cannot_close_internal` | Encerramento com saldo, repetido ou de conta interna |
| 422 | `transfer.same_account` | Origem igual ao destino |
| 422 | `period.invalid_format` | Período fora do formato `yyyy-MM` |
| 422 | `period.already_closed`, `period.out_of_order`, `period.not_ended` | Fechamento repetido, fora de ordem ou de um mês que não terminou |
| 422 | `balance.as_of_in_future` | Saldo pedido para uma data futura |
| 422 | `query.invalid_page`, `query.invalid_page_size` | Página menor que 1 ou além da última possível; tamanho fora de 1 a 200 |
| 422 | `statement.missing_header` | Extrato sem o cabeçalho `external_reference,date,amount` na primeira linha |
| 422 | `statement.invalid_lines` | Extrato com linhas inválidas. Cada item de `errors` traz `invalid_field_count`, `invalid_date`, `date_mismatch`, `invalid_amount`, `missing_reference` ou `reference_too_long` |
| 422 | `statement.invalid_encoding` | Extrato que não está em UTF-8 (por exemplo, salvo em Latin-1) |

Os códigos `entry.unbalanced`, `entry.too_few_postings` e `posting.invalid_side` protegem invariantes do domínio. Os handlers sempre montam lançamentos válidos, então a API não chega a devolvê-los.

### Limitações conhecidas

- **Saldo histórico com lançamento retroativo:** a regra "a conta de cliente não fica negativa" é conferida contra o saldo atual, não em cada data desde a data contábil. Exemplo: um depósito de 100,00 hoje seguido de um saque de 100,00 com data de dez dias atrás é aceito. O saldo atual fica zero, mas o saldo consultado com `asOf` entre as duas datas aparece negativo. Conferir cada data exigiria recalcular o histórico com bloqueio a cada lançamento retroativo.
- As dívidas técnicas que ficaram para as próximas fases estão listadas na [auditoria da fase 1](docs/auditoria/2026-12-07-auditoria-fase-1.md).

## Estrutura

```
src/
├─ Modules/                    um módulo = 4 projetos (ver ADR 0001)
│  └─ Ledger/
│     ├─ CoreBanking.Ledger.Domain
│     ├─ CoreBanking.Ledger.Application
│     ├─ CoreBanking.Ledger.Infrastructure
│     └─ CoreBanking.Ledger.Contracts
└─ Hosts/                      processos executáveis
   └─ CoreBanking.Api          monolito modular
tests/
├─ CoreBanking.Ledger.Domain.Tests       testes unitários do domínio
├─ CoreBanking.Ledger.Application.Tests  testes dos handlers, com fakes
└─ CoreBanking.Ledger.IntegrationTests   testes de integração (API e banco)
docs/adr/                      decisões de arquitetura
docs/auditoria/                auditorias técnicas
```

Os módulos `Credit` e `Reconciliation`, os hosts `Reconciliation.Service` e `RegulatoryReporting.Worker` e a pasta `tools/` (geradores de dados fictícios) entram nas fases 2 e 3.

Arquivos de raiz que valem para toda a solution:

- `global.json`: versão do SDK e o runner de testes (Microsoft Testing Platform).
- `Directory.Build.props`: `net10.0`, nullable e warnings como erro.
- `Directory.Packages.props`: versões de pacotes centralizadas.
- `.editorconfig`: estilo verificado pelo `dotnet format`.

## Decisões de arquitetura

- [0001 — Monolito modular na fase 1](docs/adr/0001-monolito-modular-na-fase-1.md)
- [0002 — SQL Server como banco de dados](docs/adr/0002-sql-server-como-banco.md)
- [0003 — Floci como emulador de AWS](docs/adr/0003-floci-como-emulador-de-aws.md)
- [0004 — .NET 10 LTS como plataforma](docs/adr/0004-dotnet-10-lts-como-plataforma.md)
- [0005 — Data contábil informada com fechamento mensal](docs/adr/0005-data-contabil-com-fechamento-mensal.md)
- [0006 — Saldo armazenado só nas contas de cliente](docs/adr/0006-saldo-armazenado-so-em-contas-de-cliente.md)
- [0007 — Idempotência por chave, gravada na mesma transação da operação](docs/adr/0007-idempotencia-por-chave-na-mesma-transacao.md)
- [0008 — Concorrência otimista nas contas e bloqueio no calendário contábil](docs/adr/0008-concorrencia-otimista-nas-contas-e-bloqueio-no-calendario.md)
- [0009 — Período inicial do calendário contábil](docs/adr/0009-periodo-inicial-do-calendario-contabil.md)
- [0010 — Mensageria com RabbitMQ.Client e entrega pelo menos uma vez](docs/adr/0010-mensageria-com-rabbitmq-client.md)
- [0011 — Extração da conciliação para um serviço próprio](docs/adr/0011-extracao-da-conciliacao-para-servico-proprio.md)

## Auditoria técnica

- [Auditoria da fase 1](docs/auditoria/2026-12-07-auditoria-fase-1.md): integridade financeira, concorrência, idempotência, segurança e dívida técnica. Cada achado tem evidência reproduzida ou citação de código. Os 7 bugs foram corrigidos, cada um com um teste que falhava antes da correção.

## Como o projeto é desenvolvido

- Uma branch por tarefa e pull request com checklist de autorrevisão. A `main` é protegida e exige CI verde.
- Commits no padrão Conventional Commits, em português.
- TDD com xUnit v3.
- O CI roda `dotnet format --verify-no-changes`, build, testes e `docker compose build`.
- Código e identificadores em inglês; documentação em português.
