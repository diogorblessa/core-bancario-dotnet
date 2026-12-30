# Core bancário em .NET

Um mini core bancário de portfólio. O núcleo é um **ledger contábil por partidas dobradas**. Os eventos do ledger alimentam uma **conciliação** contra um extrato externo, e um **relatório regulatório de crédito** é gerado a partir de contratos cujos saldos vivem no ledger.

> Todos os dados são fictícios. O relatório regulatório é **inspirado** no layout do Documento 3040 (SCR) do Banco Central, de forma simplificada e **sem nenhuma pretensão de conformidade real**.

## Arquitetura

Arquitetura ao fim da fase 3 (o frontend entra na fase 4):

```mermaid
flowchart LR
    subgraph Monolito["CoreBanking.Api (monolito modular)"]
        L[Módulo Ledger]
        C[Módulo Credit<br/>fase 3]
    end
    R[Reconciliation.Service<br/>fase 2]
    W[RegulatoryReporting.Worker<br/>fase 3]
    DB[(SQL Server<br/>schemas por módulo)]
    DBR[(SQL Server<br/>database da conciliação)]
    MQ[[RabbitMQ]]
    S3[(Floci / S3)]
    UI[Frontend React<br/>fase 4]
    KC[Keycloak<br/>fase 4]

    L -- outbox --> DB
    L -- relay publica eventos --> MQ
    MQ -- consome --> R
    C -- gera lançamentos --> L
    W -- HTTP: contratos e saldos --> Monolito
    W -- upload do arquivo --> S3
    Monolito -- lê os arquivos --> S3
    UI -- HTTP --> Monolito
    UI -- HTTP --> R
    UI -- login --> KC
    W -- pede token --> KC
    L --- DB
    C --- DB
    R --- DBR
```

- **Monolito modular:** cada módulo tem quatro projetos (`Domain`, `Application`, `Infrastructure`, `Contracts`) e um schema próprio no banco. Um módulo só enxerga o `Contracts` de outro. Ver [ADR 0001](docs/adr/0001-monolito-modular-na-fase-1.md).
- **Ledger:** cada operação gera uma transação contábil cujos débitos e créditos sempre fecham em zero. Tem idempotência por chave, concorrência otimista e outbox gravado na mesma transação.
- **Conciliação:** um serviço próprio, com database própria ([ADR 0011](docs/adr/0011-extracao-da-conciliacao-para-servico-proprio.md)). Consome os eventos do ledger via RabbitMQ, com retry e fila de mensagens mortas ([ADR 0010](docs/adr/0010-mensageria-com-rabbitmq-client.md)), e concilia contra um extrato externo fictício. Ver [Conciliação](#conciliação).
- **Crédito:** um módulo do monolito. A concessão e o pagamento de parcela lançam no ledger sem transação compartilhada com ele: o contrato fica pendente até o ledger confirmar, e o reenvio usa a mesma chave de idempotência ([ADR 0012](docs/adr/0012-integracao-credit-ledger-por-idempotencia.md)).
- **Relatório regulatório:** um Worker Service calcula a posição de crédito por cliente, valida contra a contabilidade e contra um XSD, e envia o arquivo para o S3, emulado localmente pelo Floci ([ADR 0003](docs/adr/0003-floci-como-emulador-de-aws.md)). Ver [Relatório regulatório](#relatório-regulatório).

## Fases

| Fase | Entrega | Status |
|---|---|---|
| 0 | Estrutura do repositório, CI, compose, ADRs iniciais | ✅ Concluída |
| 1 | Ledger: partidas dobradas, idempotência, concorrência, períodos contábeis, outbox | ✅ Concluída |
| 2 | Conciliação: RabbitMQ, outbox relay, retry, dead-letter, extração para serviço próprio | ✅ Concluída |
| 3 | Crédito e relatório regulatório: Worker Service, validação, XML, upload para S3 | ✅ Concluída |
| 4 | Login, frontend e AWS: Keycloak (OIDC), OpenAPI, telas de back office em React + TypeScript e deploy curto na AWS | 🚧 Em construção |
| 5 | Observabilidade: OpenTelemetry, com tracing entre a API, o relay e a conciliação | — |

## Como rodar

**Pré-requisitos:** [Docker Desktop](https://www.docker.com/products/docker-desktop/) e, para desenvolver, o [SDK do .NET 10](https://dotnet.microsoft.com/download) e o [Node.js 26](https://nodejs.org/) (só para o frontend).

```bash
docker compose up
```

- O frontend fica em `http://localhost:3000` e pede login. Ver [Frontend](#frontend).
- A API sobe em `http://localhost:8080`. Health check em `http://localhost:8080/health`.
- O serviço de conciliação sobe em `http://localhost:8082`, com database própria ([ADR 0011](docs/adr/0011-extracao-da-conciliacao-para-servico-proprio.md)). Health check em `http://localhost:8082/health`.
- O SQL Server fica em `localhost:1433`. O `sa` fica com o serviço `db-init`, que roda a cada subida e cria as databases e os logins, e com o healthcheck do próprio SQL Server. Cada serviço conecta com o próprio login (ver [Logins do banco](#logins-do-banco)). As senhas padrão de desenvolvimento estão em [`.env.example`](.env.example). Para trocar, copie o arquivo para `.env`.
- O Keycloak, que emite os tokens de login, fica em `http://localhost:8180`. Ver [Login local](#login-local).
- O RabbitMQ fica em `localhost:5672`, e o painel de gestão em `http://localhost:15672`. Usuário e senha padrão também estão no [`.env.example`](.env.example).
- O Floci, emulador do S3, fica em `http://localhost:4566`, com o bucket `regulatory-reports` já criado. Ele aceita qualquer credencial não vazia, por exemplo `test`/`test`.
- O worker do relatório regulatório roda agendado, sem porta. Ver [Relatório regulatório](#relatório-regulatório).
- Todas as portas ficam só no `127.0.0.1`, porque as senhas padrão são públicas: outra máquina da rede não alcança o banco nem o broker.

### Logins do banco

Cada database do sistema tem dois logins: o do migrator, que altera o schema, e o da aplicação, que só lê e grava dados. O Keycloak tem um só, porque ele mesmo cria e migra as próprias tabelas.

| Login | Database | Permissão |
|---|---|---|
| `core_banking_migrator` | `CoreBanking` | `db_owner` da database, para as migrations do ledger e do crédito |
| `core_banking_api` | `CoreBanking` | Lê e grava nos schemas `ledger` e `credit`. Não altera nem apaga lançamentos e partidas |
| `reconciliation_migrator` | `CoreBankingReconciliation` | `db_owner` da database, para as migrations da conciliação |
| `reconciliation_service` | `CoreBankingReconciliation` | Lê e grava no schema `reconciliation` |
| `keycloak` | `keycloak` | `db_owner` da database, sem acesso às outras duas |

- As permissões ficam em papéis de banco (`ledger_writer`, `credit_writer` e `reconciliation_writer`), e o `GRANT` e o `DENY` de cada papel vêm das migrations. O `db-init` ([`db/init/init.sql`](db/init/init.sql)) cria as databases, os logins, os usuários e os papéis que faltarem, e coloca cada usuário no seu papel. Assim as mesmas migrations valem em outro ambiente, com outros logins e senhas.
- No ledger, o `DENY UPDATE, DELETE` em `JournalEntries` e `Postings` vence a permissão do schema. Um lançamento gravado não muda: uma correção é um estorno. A API também só tem `DELETE` numa tabela dos schemas `ledger` e `credit`, a das chaves de idempotência, para apagar as vencidas.
- Nos três schemas, o login da aplicação também não grava no `__EFMigrationsHistory`, onde o migrator registra as migrations que já aplicou: apagar uma linha quebraria o próximo deploy, e inserir uma faria o migrator pular uma migration.

### Login local

O [Keycloak](https://www.keycloak.org/) é o servidor de identidade (OpenID Connect). O compose sobe com o realm `core-banking` pronto, a partir de [`keycloak/core-banking-realm.json`](keycloak/core-banking-realm.json). As duas APIs só respondem a quem manda um access token dele, e decidem pelo papel que vem no token ([ADR 0013](docs/adr/0013-login-com-keycloak-e-oidc.md)).

| Usuário | Senha | Papel |
|---|---|---|
| `ana.lima` | `Ana_Dev_2026` | `analyst`: lê |
| `bruno.costa` | `Bruno_Dev_2026` | `supervisor`: lê, fecha períodos e baixa relatórios |

| Cliente | Tipo | Papéis possíveis no token | Audiências |
|---|---|---|---|
| `core-banking-web` | Público, Authorization Code com PKCE obrigatório | `analyst`, `supervisor` | `core-banking-api`, `reconciliation-service` |
| `core-banking-operations` | Máquina, client credentials | `operator`, `supervisor` | `core-banking-api`, `reconciliation-service` |
| `regulatory-reporting-worker` | Máquina, client credentials | `reporting` | `core-banking-api` |

O que cada papel pode:

| Rota | `analyst` | `supervisor` | `operator` | `reporting` |
|---|---|---|---|---|
| Leituras do ledger e da conciliação, e a lista de relatórios | sim | sim | sim | sim |
| `GET /loans` (CPF completo) | não | não | não | sim |
| `POST /periods/{yyyy-MM}/close` | não | sim | não | não |
| `GET /reports/{yyyy-MM}/{arquivo}` (arquivo com o CPF completo) | não | sim | não | não |
| Demais escritas do ledger e do crédito, e `POST /statements` | não | não | sim | não |

- Só `/health`, `/health/ready` e a [documentação da API](#documentação-da-api) respondem sem token. Uma rota nova já nasce fechada: sem política declarada, ela ainda exige um dos quatro papéis.
- **As senhas e os segredos são fictícios e públicos.** Só valem neste compose, com as portas no `127.0.0.1`. Todos estão no [`.env.example`](.env.example), inclusive o do console de administração (`http://localhost:8180/admin`, usuário `admin`).
- **O realm só é importado quando ainda não existe.** Uma mudança no arquivo do realm, nos segredos ou nas senhas pede `docker compose down -v`, que apaga também os dados do ledger e da conciliação.
- O access token vale 5 minutos, e a sessão ociosa, 30. Os papéis vêm no claim `roles`.
- Cinco senhas erradas seguidas bloqueiam o usuário por 1 minuto. A espera cresce se os erros continuarem, até 15 minutos.
- O emissor (`iss`) é sempre `http://localhost:8180/realms/core-banking`, inclusive para os containers, que pedem o token em `http://keycloak:8080`. O CI pede um token pelos dois endereços e confere `iss`, `aud`, `azp` e `roles`.

Para chamar a API como máquina, peça um token e mande-o no header `Authorization`. No bash:

```bash
curl -d grant_type=client_credentials -d client_id=core-banking-operations -d client_secret=operations-dev-secret-2026 http://localhost:8180/realms/core-banking/protocol/openid-connect/token
TOKEN=cole-aqui-o-access_token
curl -H "Authorization: Bearer $TOKEN" http://localhost:8080/periods/2026-01
```

No PowerShell:

```powershell
$body = @{ grant_type = "client_credentials"; client_id = "core-banking-operations"; client_secret = "operations-dev-secret-2026" }
$token = (Invoke-RestMethod -Method Post -Body $body http://localhost:8180/realms/core-banking/protocol/openid-connect/token).access_token
Invoke-RestMethod -Headers @{ Authorization = "Bearer $token" } http://localhost:8080/periods/2026-01
```

Para chamar como pessoa, use o botão *Authorize* do [Swagger UI](#documentação-da-api) e entre com um dos dois usuários.

### Imagens e Actions fixadas

Uma tag de imagem (`2025-latest`, `10.0`) ou de Action (`@v4`) pode passar a apontar para outro conteúdo sem nenhuma mudança no repositório. Por isso toda imagem do compose e dos Dockerfiles leva o digest ao lado da tag (`tag@sha256:...`), e toda Action leva o SHA do commit, com a versão num comentário (`actions/checkout@<sha> # v4.4.0`).

- O [`scripts/check-pinned.sh`](scripts/check-pinned.sh) roda no CI e falha se alguma referência não estiver fixada.
- O [Dependabot](.github/dependabot.yml) abre toda semana PRs que atualizam a tag e o digest juntos, para os pacotes NuGet e npm, as imagens dos Dockerfiles e do compose, as Actions e o provider do Terraform.
- A exceção é a CU do SQL Server. O Dependabot lê `-CU11-GDR1-ubuntu-24.04` como sufixo e não compara CUs, então só atualiza o digest se a Microsoft republicar a mesma tag. A troca de CU é manual, no `docker-compose.yml`, no `db/Dockerfile` e nas fixtures, no mesmo PR.
- O projeto segue no .NET 10 LTS ([ADR 0004](docs/adr/0004-dotnet-10-lts-como-plataforma.md)): as imagens `dotnet/*` e os pacotes `Microsoft.AspNetCore.*`, `Microsoft.Bcl.*`, `Microsoft.EntityFrameworkCore*`, `Microsoft.Extensions.*` e o `dotnet-ef` recebem só versões de correção e menores, nunca um major novo. Cada um desses conjuntos chega num PR só, porque as versões saem juntas.
- No frontend, duas trocas também são manuais: um major do TypeScript, que depende do suporte do `typescript-eslint`, e a linha estável do nginx (hoje a 1.30), porque o Dependabot não a distingue da linha de desenvolvimento.
- As fixtures de teste (Testcontainers) usam as mesmas imagens do compose. O Dependabot não lê C#, então quem aceita um PR que muda uma imagem do compose atualiza a fixture no mesmo PR. O script confere que cada imagem das fixtures, e a do `db/Dockerfile`, é igual à do compose.

Testes:

```bash
dotnet test
```

Os testes de domínio e da Application rodam em memória, sem Docker (a Application usa fakes escritos à mão no lugar do banco). Os testes de integração sobem containers reais (SQL Server, RabbitMQ e Floci) com Testcontainers, então o Docker precisa estar rodando. Eles rodam o mesmo `init.sql` do compose, aplicam as migrations com o login do migrator e sobem a API com o login dela, então uma permissão faltando quebra a suíte. Nenhum teste precisa do Keycloak: eles assinam os próprios tokens, com uma chave criada no processo.

Cobertura de código:

```bash
dotnet test --coverage --coverage-output-format cobertura
```

Cada projeto de teste grava um arquivo `.cobertura.xml` em `TestResults/`. Os testes usam o Microsoft.Testing.Platform (ver `global.json`), então a opção `--collect:"XPlat Code Coverage"` do VSTest não funciona aqui.

> **Windows 11:** se o `dotnet test` falhar com "Uma política de Controle de Aplicativo bloqueou este arquivo", é o **Controle inteligente de aplicativos** (Smart App Control) bloqueando os executáveis de teste, que não têm assinatura digital. Em máquina de desenvolvimento, desative-o em *Segurança do Windows → Controle de aplicativos e do navegador*. Dependendo da versão do Windows, religá-lo exige reinstalar o sistema.

## Usando a API

O arquivo [`CoreBanking.Api.http`](src/Hosts/CoreBanking.Api/CoreBanking.Api.http) traz um fluxo completo para a extensão REST Client do VS Code: cadastra dois clientes, procura um pelo nome, deposita, transfere, consulta o saldo numa data, estorna, fecha um período, concede e paga um empréstimo e provoca os erros mais comuns. As primeiras requisições pegam os tokens que as outras usam. Execute as requisições de cima para baixo, com o `docker compose up` rodando. A última seção é à parte: é o passo do estorno no [roteiro do relatório regulatório](#roteiro-arquivo-no-bucket-e-relatório-recusado), num banco com a carteira fictícia.

| Método e rota | O que faz | Sucesso |
|---|---|---|
| `POST /customers` | Cadastra o cliente (nome e CPF) e abre a conta de depósito dele | `201` com `customerId`, `accountId`, `accountCode` |
| `GET /customers?search=&page=1&pageSize=50` | Clientes com a conta de depósito, em ordem de nome (até 200 por página). `search` é opcional e procura uma parte do nome, sem diferenciar maiúsculas nem acentos | `200` com `totalItems` e `items`: `customerId`, `name`, `document` (CPF mascarado, `***.456.789-**`), `accountId`, `accountCode` e `accountStatus` |
| `GET /customers/{id}` | Um cliente pelo id | `200` com os mesmos campos de um item da lista |
| `POST /deposits` | Depósito numa conta de cliente | `201` com `journalEntryId` |
| `POST /withdrawals` | Saque de uma conta de cliente | `201` com `journalEntryId` |
| `POST /transfers` | Transferência entre duas contas de cliente | `201` com `journalEntryId` |
| `POST /journal-entries/{id}/reversal` | Estorna um lançamento com um lançamento inverso | `201` com o `journalEntryId` do estorno |
| `POST /accounts/{id}/close` | Encerra uma conta de cliente com saldo zero | `204` |
| `POST /periods/{yyyy-MM}/close` | Fecha o período contábil | `200` com `period`, `isClosed` |
| `GET /periods` | Períodos contábeis, do mês atual ao primeiro do calendário, e o próximo a fechar | `200` com `nextToClose`, `nextToCloseHasEnded` e `periods`: `period` e `isClosed` |
| `GET /periods/{yyyy-MM}` | Situação de um período | `200` |
| `GET /accounts/{id}/balance?asOf=yyyy-MM-dd` | Saldo hoje ou numa data passada | `200` com `balance` |
| `GET /accounts/{id}/entries?asOf=yyyy-MM-dd&page=1&pageSize=50` | Extrato paginado (até 200 por página), do lançamento mais antigo ao mais recente. Com `asOf`, só até a data, como o saldo; sem ela, todos | `200` com `totalItems` e `items` |
| `GET /accounts/by-code/{code}/entries?date=yyyy-MM-dd` | Partidas de uma conta interna numa data contábil, paginadas como o extrato. É a fonte do gerador de extrato (conta `1.1.2`) | `200` |
| `GET /accounts/by-code/{code}/balance?asOf=yyyy-MM-dd` | Saldo de uma conta interna, hoje ou numa data passada (por exemplo, `1.6.1`, empréstimos a receber) | `200` com `balance` |
| `POST /loans` | Concede um empréstimo sem juros: principal, data opcional e parcelas que somam o principal | `201` com o contrato `Active`, ou `202` se ficou `PendingGrant` |
| `POST /loans/{id}/payments` | Paga a próxima parcela em aberto, pelo valor exato (`number`, `amount`, `paymentDate` opcional) | `200` com a parcela `Paid`, ou `202` se ficou `PendingPosting` |
| `GET /loans?asOf=yyyy-MM-dd&page=1&pageSize=50` | Contratos com saldo devedor na data, com o cliente e o saldo por faixa de vencimento (vencido, até 90 dias, mais de 90 dias) | `200` |
| `GET /reports` | Arquivos do [relatório regulatório](#relatório-regulatório), do mês mais recente ao mais antigo. Um mês tem um arquivo por execução | `200` com `referenceMonth`, `fileName`, `generatedAt`, `size` (em bytes) e `sha256` |
| `GET /reports/{yyyy-MM}/{arquivo}` | Baixa um arquivo da lista | `200` com o XML como anexo |

- **Login:** toda rota pede um token, e o papel decide o que ele pode ([Login local](#login-local)).
- **Data contábil:** depósito, saque, transferência e estorno aceitam `bookingDate`. Sem ele, vale a data de hoje no fuso de São Paulo. No estorno, o corpo inteiro é opcional. A data pode ser retroativa desde que o período esteja aberto ([ADR 0005](docs/adr/0005-data-contabil-com-fechamento-mensal.md)). O calendário começa em `2026-01` ([ADR 0009](docs/adr/0009-periodo-inicial-do-calendario-contabil.md)).
- **Idempotência:** toda escrita do ledger exige o header `Idempotency-Key` (até 100 caracteres). Reenviar a mesma requisição com a mesma chave devolve a resposta gravada, com o header `Idempotent-Replayed: true`, e não lança de novo. A mesma chave com outro corpo ou outra rota é recusada. ([ADR 0007](docs/adr/0007-idempotencia-por-chave-na-mesma-transacao.md)).
- **Crédito:** a concessão e o pagamento lançam no ledger sem transação compartilhada com ele. O contrato é gravado pendente antes da chamada; `202` quer dizer que o ledger não respondeu, e um serviço em segundo plano reenvia o lançamento com a mesma chave até ter resposta. Uma recusa do ledger chega como `422` com o código do próprio ledger (por exemplo, `account.insufficient_balance`). Uma data num mês já fechado é recusada antes de gravar o contrato, com o mesmo código que o ledger daria.
- **Idempotência no crédito:** `POST /loans` grava a chave e o hash no próprio contrato. Reenviar a mesma requisição devolve o contrato no estado atual, e uma concessão recusada devolve de novo o mesmo `422`, com o mesmo código. `POST /loans/{id}/payments` também exige o header, mas o pagamento é reconhecido pela parcela: repetir o pagamento de uma parcela paga ou pendente, com o mesmo valor, devolve o estado atual sem lançar de novo, mesmo com outra chave ou outra data. As rotas do crédito não enviam `Idempotent-Replayed`.
- **Carteira fictícia:** `dotnet run --project tools/CoreBanking.PortfolioSeeder -- --base-url http://localhost:8080 --seed 2026 --client-secret operations-dev-secret-2026` preenche um banco vazio, só pela API, com 30 clientes, um depósito para cada, 50 empréstimos concedidos desde `2026-01` e as parcelas vencidas pagas, menos as de uns 10% dos contratos, que ficam em atraso. Depois fecha os períodos de `2026-01` até o penúltimo mês completo e deixa o último aberto. Cada escrita usa uma chave fixa, então rodar de novo no mesmo mês, dentro dos 7 dias em que o ledger guarda as chaves, só repete as respostas. Fechar um período não tem volta: rode num banco que você pode recriar.
- **Concorrência:** duas operações na mesma conta ao mesmo tempo não sobrescrevem o saldo uma da outra. A perdedora é repetida automaticamente, até 3 tentativas, e só então a API responde `409` ([ADR 0008](docs/adr/0008-concorrencia-otimista-nas-contas-e-bloqueio-no-calendario.md)).

Como uma escrita é processada:

```mermaid
sequenceDiagram
    participant C as Cliente
    participant F as IdempotencyFilter
    participant R as IdempotentExecutor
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

Os logs da API saem em JSON no console (`docker compose logs api`). O `TraceId` de cada linha de log é o trecho do meio do `traceId` da resposta (`544de755…` no exemplo), então um erro devolvido ao cliente leva direto às linhas de log daquela requisição. As escritas também registram a `IdempotencyKey`. Toda requisição autenticada gera uma linha com o método, o caminho, o status, o usuário (`UserId`, o `sub` do token) e o cliente (`ClientId`, o `azp`), inclusive as leituras e as recusas. A query string fica de fora, porque a busca de clientes pode trazer um CPF. Quando um token é recusado, o header `WWW-Authenticate` da resposta traz um resumo do motivo, e o log, o erro completo. O serviço de conciliação loga no mesmo formato (`docker compose logs reconciliation`), e cada mensagem que vai para a DLQ gera uma linha `Error`.

### Documentação da API

As duas APIs publicam o próprio contrato em OpenAPI 3.1, gerado do código. Com o `docker compose up` rodando:

| API | Swagger UI | Documento |
|---|---|---|
| `CoreBanking.Api` | `http://localhost:8080/swagger` | `http://localhost:8080/openapi/v1.json` |
| `CoreBanking.Reconciliation.Service` | `http://localhost:8082/swagger` | `http://localhost:8082/openapi/v1.json` |

- **Com login:** a página abre sem token. O botão *Authorize* leva ao Keycloak, e as chamadas feitas dali em diante usam o token de quem entrou. O realm só conhece os endereços do compose (portas 8080 e 8082), então o login não funciona numa API iniciada por `dotnet run`.
- **Ligada por configuração:** `OpenApi:Enabled` é `true` no compose e em Development. Sem ela, as duas rotas deixam de existir.
- **Versionada:** cada build grava os documentos em [`openapi/`](openapi/). O CI compila e falha se o resultado for diferente do que está no Git. Quem muda uma rota ou um tipo de resposta commita o documento novo no mesmo PR.
- **O que o gerador não vê é declarado no código:** o tipo de resposta das escritas, o header `Idempotency-Key`, o login, o `code` do ProblemDetails e os valores com 2 casas decimais. Testes conferem cada um no documento.

## Frontend

Uma aplicação React + TypeScript em [`frontend/`](frontend/), para o analista e o supervisor de back office. Ela tem o login e as telas de conciliação, de saldo e extrato, de relatórios e de períodos.

Com o `docker compose up` rodando, abra `http://localhost:3000` e entre com um dos usuários do [login local](#login-local).

- **Conciliação** (`/conciliacao`): as divergências de uma data, com uma frase que explica cada uma. Abre no dia anterior, porque o extrato de um dia chega na manhã seguinte. As setas ↑ e ↓ percorrem os itens, e o endereço guarda a data, a aba e o item, então um link reabre a mesma tela. Para ver dados, execute o [roteiro dos 4 status](#roteiro-os-4-status) e abra `http://localhost:3000/conciliacao?data=2026-11-20`.
- **Saldo e extrato** (`/saldo-e-extrato`): procura o cliente por uma parte do nome e mostra o saldo da conta dele numa data (hoje, se nenhuma for escolhida) e o extrato até essa data, em páginas de 50 lançamentos, do mais antigo ao mais recente. O endereço guarda o cliente (só o id, nunca o nome nem o CPF), a data e a página.
- **Relatórios** (`/relatorios`): os arquivos do relatório regulatório, do mês mais recente ao mais antigo, com a data, o tamanho e o SHA-256 de cada um. O supervisor baixa o arquivo por ali. O analista vê a mesma lista, sem o botão, porque o arquivo traz o CPF completo dos clientes.
- **Períodos** (`/periodos`): os meses do calendário contábil, do atual ao primeiro, cada um aberto ou fechado. O supervisor fecha por ali o próximo período, depois de uma confirmação, porque o fechamento não tem volta. O analista vê a mesma lista, sem o botão. Se a rede cair antes da resposta, tentar de novo na mesma caixa de diálogo repete a chave de idempotência.
- **Login:** Authorization Code com PKCE, com o `oidc-client-ts`. O token fica só na memória da página: ao recarregar, o Keycloak devolve a sessão sem pedir senha. O token é renovado 1 minuto antes de vencer, então a sessão dura enquanto a aba estiver aberta, até o limite de 10 horas do Keycloak.
- **Papel na tela é conveniência.** Quem decide é a API, que confere o papel no token a cada chamada.
- **Tipos gerados do contrato:** `npm run generate:api` cria os tipos TypeScript a partir de [`openapi/`](openapi/). O CI gera de novo e falha se o resultado for diferente do que está no Git.
- **Nenhum endereço no build:** a aplicação lê `/config.json` ao abrir. No container, o arquivo é escrito na subida a partir das variáveis `OIDC_AUTHORITY`, `OIDC_CLIENT_ID`, `LEDGER_API_URL` e `RECONCILIATION_API_URL`; se faltar uma, o container não sobe.
- **CORS:** a página e as APIs têm origens diferentes, então cada API libera as origens da lista `Cors:AllowedOrigins`. No compose, são o frontend (`http://localhost:3000`) e o servidor de desenvolvimento (`http://localhost:5173`). Sem a lista, nenhuma outra origem lê a API pelo navegador. Isso protege quem usa o navegador, não a API: o que protege a API é o token.
- **Direção visual:** cores, fontes, espaços e regras estão no [`DESIGN.md`](DESIGN.md); para quem é e o que a aplicação faz, no [`PRODUCT.md`](PRODUCT.md).

Para desenvolver, com o compose rodando e recarga a cada mudança em `http://localhost:5173`:

```bash
cd frontend
npm ci
npm run dev
```

Lint, testes de unidade e de componente (Vitest) e build:

```bash
npm run lint
npm test
npm run build
```

Os testes de tela (Playwright, com o axe para acessibilidade) usam o sistema real, inclusive o formulário do Keycloak. Eles vão fechar períodos e trocar extratos, então só rodam numa cópia isolada do compose, com outro nome, outros volumes e outras portas, e param se `E2E_ISOLATED` não for `1` ou se a porta não for a 23000. Na raiz do repositório:

```bash
docker compose -f docker-compose.yml -f docker-compose.e2e.yml up -d --build --wait
cd frontend
npx playwright install chromium
E2E_ISOLATED=1 npm run e2e
cd ..
docker compose -f docker-compose.yml -f docker-compose.e2e.yml down -v
```

No PowerShell, defina a variável antes: `$env:E2E_ISOLATED = "1"; npm run e2e`.

## Conciliação

O ledger publica cada lançamento no RabbitMQ, e o serviço de conciliação guarda os que passam pela conta de liquidação (`1.1.2`): depósitos, saques e os estornos deles. O banco envia o extrato de uma data em CSV, e o serviço casa cada linha com um lançamento pela referência externa e pelo valor.

```mermaid
flowchart LR
    subgraph API["CoreBanking.Api :8080"]
        H[Handlers do ledger]
        RL[OutboxRelay]
    end
    DBL[(CoreBanking<br/>schema ledger)]
    subgraph MQ["RabbitMQ :5672, painel :15672"]
        X{{ledger.events<br/>exchange topic}}
        Q[[reconciliation.journal-entries]]
        QR[[reconciliation.journal-entries.retry<br/>TTL 5 s, sem consumidor]]
        QD[[reconciliation.journal-entries.dlq]]
    end
    subgraph SVC["Reconciliation.Service :8082"]
        CO[JournalEntryPostedConsumer]
        EP[POST /statements<br/>GET /reconciliations]
    end
    DBR[(CoreBankingReconciliation)]

    H -- lançamento e outbox<br/>no mesmo commit --> DBL
    RL -- lê as pendentes --> DBL
    RL -- publisher confirms --> X
    X -- journal-entry.posted --> Q
    Q --> CO
    CO -- falha transitória --> QR
    QR -- prazo vencido --> Q
    CO -- venenosa, permanente<br/>ou 3ª falha --> QD
    CO -- inbox e LedgerItem<br/>no mesmo commit, depois ack --> DBR
    EP --> DBR
```

- **Do ledger ao broker:** o lançamento e a mensagem do outbox são gravados no mesmo commit. O `OutboxRelay` publica as pendentes a cada segundo e só marca cada uma depois da confirmação do broker. A entrega é pelo menos uma vez.
- **Do broker à conciliação:** o consumidor grava o `MessageId` no inbox (`ProcessedMessages`) e o item do ledger no mesmo commit, e só então confirma a mensagem. Uma cópia repetida bate na chave primária do inbox e é descartada, então cada evento tem efeito uma vez só.
- **Falhas:** uma falha transitória (o banco fora do ar, por exemplo) volta depois de 5 s pela fila de retry, até 3 tentativas. Uma mensagem ilegível, incompleta (sem `bookingDate`, sem linhas, com valor zero) ou recusada por regra de negócio vai direto para a DLQ, onde espera por uma pessoa. Se o broker encerrar a assinatura (a fila foi apagada, por exemplo), o consumidor se conecta de novo em 5 s e declara a fila outra vez.
- **Casamento:** dentro de cada par (referência, data), as linhas do extrato e os itens do ledger são pareados pelo valor exato. O que sobra vira divergência. A referência é comparada caractere a caractere (`PIX-1` e `pix-1` são diferentes), depois de tirar os espaços das pontas dos dois lados. Um extrato enviado recalcula a data inteira; um item novo do ledger recalcula só a referência dele.

| Status | Quando |
|---|---|
| `Matched` | Mesma referência, data e valor nos dois lados |
| `AmountMismatch` | Mesma referência e data, valores diferentes |
| `MissingInStatement` | Está no ledger e não está no extrato |
| `MissingInLedger` | Está no extrato e não está no ledger |

| Método e rota (porta 8082) | O que faz | Sucesso |
|---|---|---|
| `POST /statements` | Recebe o extrato de uma data (multipart com `date` e `file`, CSV de até 5 MB e 50.000 linhas) e concilia a data. Reenviar a mesma data substitui o extrato | `200` com a conciliação da data (primeira página) |
| `GET /reconciliations?date=yyyy-MM-dd&status=AmountMismatch&page=1&pageSize=50` | Conciliação de uma data. `status` é opcional e pode se repetir. `summary` conta cada status na data inteira; `totalItems` e `items` seguem o filtro, e `items` traz só a página pedida (até 200 por página) | `200` |

- **Extrato:** CSV em UTF-8 com o cabeçalho `external_reference,date,amount`, a data de todas as linhas igual à do envio e o valor com ponto decimal e até 2 casas (`-40.50`). Uma linha inválida recusa o arquivo inteiro, e o extrato anterior da data continua valendo. Um arquivo só com o cabeçalho é um extrato vazio: substitui o anterior, e todo item do ledger da data vira `MissingInStatement`. O CSV não tem aspas, então uma referência com vírgula não cabe no extrato e o item dela fica sempre `MissingInStatement`. A resposta traz as 100 primeiras linhas inválidas em `errors` (`[{ "line": 3, "code": "invalid_amount" }]`, contando o cabeçalho como linha 1) e o total em `invalidLineCount`.
- **Item:** `difference` é o extrato menos o razão, com o lado ausente valendo zero. A mesma referência pode se repetir numa data, então o que identifica um item é a data, a referência e a `position`.
- **Sem `Idempotency-Key`:** reenviar o extrato de uma data substitui o anterior, então repetir o envio já é seguro.

### Roteiro: os 4 status

Com o `docker compose up` rodando, abra o [`CoreBanking.Reconciliation.Service.http`](src/Hosts/CoreBanking.Reconciliation.Service/CoreBanking.Reconciliation.Service.http) e execute as requisições de cima para baixo. Ele cadastra uma cliente, faz 3 depósitos com data contábil `2026-11-20` na API, envia um extrato com uma divergência de cada tipo e consulta o resultado:

```json
"summary": { "Matched": 1, "MissingInLedger": 1, "MissingInStatement": 1, "AmountMismatch": 1 }
```

O extrato também pode vir do gerador, que lê da API os lançamentos da conta de liquidação numa data e escreve o CSV com as divergências pedidas: `--drop` tira lançamentos do extrato, `--mismatch` soma 1,00 ao valor e `--extra` acrescenta linhas que não existem no ledger.

```bash
dotnet run --project tools/CoreBanking.StatementGenerator -- --date 2026-11-20 --drop 1 --mismatch 1 --extra 1 --output extrato.csv --client-secret operations-dev-secret-2026
curl -H "Authorization: Bearer $TOKEN" -F date=2026-11-20 -F file=@extrato.csv http://localhost:8082/statements
```

O `$TOKEN` vem do [Login local](#login-local). As duas ferramentas pedem o próprio token com o cliente `core-banking-operations`. Para não deixar o segredo no histórico do terminal, ponha-o na variável `COREBANKING_CLIENT_SECRET` e tire o `--client-secret`.

No PowerShell do Windows 5.1, `curl` é um apelido de outro comando: use `curl.exe`.

### Roteiro: uma mensagem na DLQ

1. Abra o painel em `http://localhost:15672` (usuário e senha no [`.env.example`](.env.example)) e vá em *Queues and Streams* → `reconciliation.journal-entries`.
2. Em *Publish message*, escreva `{}` no *Payload*, sem nenhuma propriedade, e clique em *Publish message*. Sem `message_id`, a mensagem é venenosa.
3. O consumidor a recusa na hora, sem tentar de novo: a fila `reconciliation.journal-entries.dlq` passa a ter 1 mensagem em *Ready*. Em *Get messages* (com *Ack mode* em *Nack message requeue true*), o header `x-last-error` traz o motivo, e `docker compose logs reconciliation` mostra a linha `Error`.
4. Para limpar, use *Purge Messages* na DLQ. Depois de corrigir a causa de uma falha real, as mensagens podem voltar para a fila principal com *Move messages*, que depende do plugin de shovel ([ADR 0010](docs/adr/0010-mensageria-com-rabbitmq-client.md), seção "Reprocessar a DLQ").

Também vão para a DLQ, sem retry, os eventos recusados por regra de negócio: `ledger_item.external_reference_required` (um estorno antigo, gravado sem referência externa), `ledger_item.external_reference_too_long` e `ledger_item.invalid_amount`. Esses códigos ficam no header `x-last-error` e no log, porque não há uma requisição HTTP para recebê-los.

## Relatório regulatório

> O arquivo é **inspirado** no Documento 3040 do SCR, de forma simplificada e **sem nenhuma pretensão de conformidade**. Ele não segue o leiaute, os códigos nem as regras de envio do Banco Central.

O `RegulatoryReporting.Worker` é um processo separado, que não referencia nenhum módulo e só fala HTTP com a API. O token dele tem um papel só, `reporting`: lê tudo, inclusive o CPF completo no `GET /loans`, e não grava nada. Para uma data-base, o último dia de um mês fechado, ele:

1. confere se o período está fechado (`GET /periods/{yyyy-MM}`);
2. lê os contratos com saldo devedor na data (`GET /loans?asOf=`, todas as páginas) e o saldo da conta `1.6.1` (`GET /accounts/by-code/1.6.1/balance?asOf=`);
3. calcula a posição de cada cliente: o saldo devedor dos contratos dele, dividido em vencido, a vencer em até 90 dias e a vencer em mais de 90 dias;
4. valida a posição contra a contabilidade e gera o XML;
5. valida o XML contra o XSD [`credit-position-v1.xsd`](src/Hosts/CoreBanking.RegulatoryReporting.Worker/Schemas/credit-position-v1.xsd);
6. envia o arquivo para o bucket `regulatory-reports`, na chave `credit-position/{yyyy-MM}/{yyyyMMddHHmmss}.xml`, com os metadados `reference-date` e `sha256` (o hash dos bytes enviados).

Qualquer erro de validação para o processo antes do envio, e nada chega ao bucket.

- **Execução única:** `docker compose run --rm regulatory-worker --reference-date 2026-10-31` sai com `0` quando o arquivo foi enviado e `1` em qualquer falha, que é o que um agendador externo (cron, Kubernetes CronJob) espera. Numa falha de validação, os erros também saem em JSON na saída padrão.
- **Agendado:** o serviço `regulatory-worker` do compose roda sem argumento. Faz um ciclo na subida e depois um por dia (`Reporting:Interval`). Cada ciclo gera o relatório de todo mês fechado que ainda não tem arquivo no bucket, do mais antigo para o mais novo. Um mês que falha não impede os outros e é tentado de novo no ciclo seguinte.
- **Nunca sobrescreve:** gerar de novo a mesma data-base cria outro objeto, com outro horário na chave, e o anterior fica. A gravação é condicional (`If-None-Match: *`), então nem duas execuções no mesmo segundo substituem um arquivo. Com o período fechado, os números saem iguais.
- **Só o que o ledger confirmou:** um contrato pendente, recusado, concedido depois da data-base ou quitado até ela não entra. Uma parcela que vence na própria data-base ainda conta como a vencer.
- **Resiliência e logs:** o cliente HTTP repete com espera crescente as falhas temporárias da API e do Keycloak. Os logs saem em JSON, como os da API (`docker compose logs regulatory-worker`), com uma linha `Error` por erro de validação.

| Código | Quando |
|---|---|
| `period.not_closed` | O mês da data-base está aberto e ainda aceita lançamentos |
| `report.empty` | Nenhum cliente com saldo devedor na data |
| `position.ledger_mismatch` | A soma das posições (razão auxiliar, contrato a contrato) é diferente do saldo da `1.6.1` (razão geral) |
| `customer.invalid_document` | CPF com dígito verificador inválido |
| `customer.invalid_name` | Nome com caractere que o XML não aceita, gravado antes de o cadastro recusá-lo |
| `position.negative_amount` | Valor negativo numa posição |
| `position.total_mismatch` | Faixas que não somam o total do cliente |
| `position.duplicate_contract` | O mesmo contrato duas vezes na leitura paginada do `GET /loans` |
| `xsd.invalid` | XML que não passa no XSD, com o motivo. O documento é validado em memória, antes de virar texto, então a mensagem não tem número de linha |

O XSD confere a forma: elementos obrigatórios, datas, valores com ponto decimal e até 2 casas, CPF com 11 dígitos. As somas, o dígito verificador do CPF e o confronto com a contabilidade ficam no código, porque um XSD não os expressa. O começo de um arquivo gerado:

```xml
<CreditPositionReport xmlns="urn:corebanking:credit-position:v1">
  <Header>
    <ReferenceDate>2026-10-31</ReferenceDate>
    <InstitutionCode>99999999</InstitutionCode>
    <GeneratedAt>2026-12-23T19:35:10-03:00</GeneratedAt>
    <CustomerCount>18</CustomerCount>
    <TotalOutstanding>452626.98</TotalOutstanding>
  </Header>
  <Customer>
    <Document>16671205817</Document>
    <Name>Carla Santos</Name>
    <Total>77316.20</Total>
    <DueUpTo90Days>42393.03</DueUpTo90Days>
    <DueOver90Days>34923.17</DueOver90Days>
    <Overdue>0.00</Overdue>
    <Contract>
      <ContractId>25ff6056-9df0-40c9-aefd-01202771952b</ContractId>
      <GrantDate>2026-05-09</GrantDate>
      <Outstanding>20170.95</Outstanding>
      <DueUpTo90Days>10085.43</DueUpTo90Days>
      <DueOver90Days>10085.52</DueOver90Days>
      <Overdue>0.00</Overdue>
    </Contract>
```

### Correspondência com o Documento 3040

Mapa feito a partir do [leiaute e das instruções de preenchimento](https://www.bcb.gov.br/estabilidadefinanceira/scrdoc3040) publicados pelo Banco Central:

| Conceito | Documento 3040 | Este projeto |
|---|---|---|
| Data-base | `Doc3040/@DtBase` (`AAAA-MM`) | `Header/ReferenceDate` (último dia do mês) |
| Total de clientes | `Doc3040/@TotalCli` | `Header/CustomerCount` |
| Cliente | `Cli/@Cd` (CPF com 11 dígitos) e `@Tp` = 1 (pessoa física) | `Customer/Document` |
| Operação | `Op/@Contrt` (código interno); `@IPOC` é o identificador padronizado | `Contract/ContractId` |
| Data de contratação | `Op/@DtContr` | `Contract/GrantDate` |
| A vencer até 90 dias | `Venc/@v110` + `@v120` + `@v130` | `DueUpTo90Days` |
| A vencer acima de 90 dias | `Venc/@v140` a `@v190` | `DueOver90Days` |
| Vencido | `Venc/@v205` a `@v290` | `Overdue` |

O valor contratado (`Op/@VlrContr`), o vencimento da operação (`Op/@DtVencOp`) e a conta COSIF (`Op/@Cosif`) existem no modelo (`principal`, última parcela, conta `1.6.1`), mas não vão no arquivo.

Diferenças em relação ao 3040:

- O 3040 tem faixas de vencimento mais finas e informa o valor presente. Aqui são 3 faixas, e não há juros.
- O 3040 só individualiza clientes com responsabilidade de R$ 200,00 ou mais. Aqui todo cliente com saldo entra.
- O nome do cliente (`NomeCli`) só é informado para cliente no exterior. Aqui o arquivo leva o nome de todos.
- Uma operação quitada é informada uma vez, no mês da saída. Aqui ela simplesmente não aparece.
- Não há taxa, garantias, provisão nem modalidade da operação.

Um ponto coincide com o oficial: a parcela que vence no último dia do mês e não foi paga conta como a vencer (`v110`), e não como vencida.

### Roteiro: arquivo no bucket e relatório recusado

Os comandos abaixo usam datas de dezembro de 2026: `2026-10` é o penúltimo mês completo, que o seeder fecha, e `2026-11` é o último, que ele deixa aberto. Em outro mês, troque as datas. Fechar um período não tem volta: comece com um volume novo (`docker compose down -v` apaga o atual).

1. Suba o ambiente e preencha a carteira:

   ```bash
   docker compose up -d --wait
   dotnet run --project tools/CoreBanking.PortfolioSeeder -- --base-url http://localhost:8080 --seed 2026 --client-secret operations-dev-secret-2026
   ```

2. Gere o relatório do mês fechado. O processo sai com `0`, e o log mostra `Report for 2026-10-31 uploaded as credit-position/2026-10/….xml`:

   ```bash
   docker compose run --rm regulatory-worker --reference-date 2026-10-31
   ```

3. Liste o bucket. O comando usa o AWS CLI do container `floci-init`, então não precisa instalá-lo. Com o AWS CLI instalado, o equivalente é `aws --endpoint-url http://localhost:4566 s3 ls s3://regulatory-reports --recursive`, com as credenciais `test`/`test`.

   ```bash
   docker compose run --rm -T --entrypoint aws floci-init s3 ls s3://regulatory-reports --recursive
   ```

   O arquivo também aparece em `http://localhost:3000/relatorios`, e o `bruno.costa`, que é supervisor, pode baixá-lo.

4. Estorne uma concessão com data contábil no mês aberto e feche o mês. A última seção do [`CoreBanking.Api.http`](src/Hosts/CoreBanking.Api/CoreBanking.Api.http) faz isso: acha um contrato, mostra o lançamento da concessão dele na conta `1.6.1` e o estorna com `bookingDate` em `2026-11-20`. O ledger aceita o estorno, mas o contrato continua com o saldo devedor no Credit ([ADR 0012](docs/adr/0012-integracao-credit-ledger-por-idempotencia.md)).

5. Gere o relatório desse mês. O processo sai com `1`, e a diferença é o principal do contrato estornado:

   ```bash
   docker compose run --rm regulatory-worker --reference-date 2026-11-30
   ```

   ```json
   {"referenceDate":"2026-11-30","errors":[{"code":"position.ledger_mismatch","message":"Positions total 469721.35, but the ledger balance of account 1.6.1 is 431738.35."}]}
   ```

6. Liste o bucket de novo: nenhum objeto em `credit-position/2026-11/`. Se o serviço agendado tiver feito um ciclo depois do seeder (por exemplo, depois de um `docker compose up` de novo), aparecem também os arquivos de `2026-01` a `2026-09`, porque ele gera todo mês fechado sem arquivo.

No PowerShell, o código de saída do último comando fica em `$LASTEXITCODE`; no bash, em `$?`.

## AWS: preparação

O projeto roda inteiro na máquina local, sem conta na AWS. Esta seção prepara uma conta para um deploy curto, criado e apagado pelo GitHub Actions. Tudo fica em `us-east-1`, com a tag `Project=core-bancario`.

O Terraform de [`infra/bootstrap`](infra/bootstrap) é aplicado uma vez, da máquina do desenvolvedor, e cria:

- **o orçamento, antes de qualquer outro recurso:** US$ 10 por mês, com alertas por e-mail em US$ 5, 8 e 10 sobre o custo real, sem descontar créditos nem reembolsos. O orçamento avisa, mas não bloqueia o gasto;
- **o bucket do estado do Terraform,** com versionamento, criptografia e bloqueio de acesso público;
- **os repositórios de imagens (ECR),** com tags imutáveis e busca de vulnerabilidades em cada imagem enviada. Vazios, não têm custo;
- **o acesso do GitHub Actions,** por OIDC, sem chave de acesso guardada. Cada environment deste repositório assume uma role:
  - `aws`, que exige aprovação, assume a `core-bancario-deploy`, que cria e apaga;
  - `aws-teardown`, a salvaguarda que apaga tudo sozinha, sem aprovação, assume a `core-bancario-teardown`, que só lê e apaga. Só a `main` pode usá-lo.

As permissões das duas se limitam aos recursos com o prefixo `core-bancario` ou, onde a AWS não aceita nome, com a tag do projeto. Além das leituras, três permissões de escrita valem para a conta inteira: sobre as definições de task do ECS, os controles de acesso à origem do CloudFront e as interfaces de rede e os endpoints, que o broker cria. Por isso a conta deve ser só deste projeto. As roles que o deploy cria para os containers precisam levar o limite `core-bancario-task-boundary`; sem ele, quem cria roles poderia dar a si mesmo acesso de administrador.

### Aplicar numa conta

**Pré-requisitos:** [Terraform](https://developer.hashicorp.com/terraform/install) 1.17, [AWS CLI](https://docs.aws.amazon.com/cli/latest/userguide/getting-started-install.html) 2.32 ou mais novo e uma conta com MFA no root e um usuário IAM administrador, também com MFA. O `aws login` abre o navegador e guarda só credenciais temporárias.

1. Entre na conta e informe o e-mail dos alertas no `terraform.tfvars`, que o Git ignora:

   ```bash
   aws login --profile core-bancario-admin
   export AWS_PROFILE=core-bancario-admin
   cd infra/bootstrap
   cp terraform.tfvars.example terraform.tfvars
   ```

2. Aplique com o estado local, porque o bucket ainda não existe. O arquivo `backend_override.tf`, também ignorado pelo Git, troca o backend só nesta vez:

   ```bash
   printf 'terraform {\n  backend "local" {}\n}\n' > backend_override.tf
   terraform init
   terraform plan -out=bootstrap.tfplan
   terraform apply bootstrap.tfplan
   ```

3. Mova o estado para o bucket. Só apague a cópia local depois que o `state list` mostrar os recursos:

   ```bash
   bucket=$(terraform output -raw state_bucket)
   rm backend_override.tf
   terraform init -migrate-state -backend-config="bucket=$bucket"
   terraform state list
   rm terraform.tfstate*
   ```

4. No GitHub, crie os environments `aws` (com aprovação obrigatória) e `aws-teardown` (com espera de 240 minutos), os dois só para a `main`, que recebe código apenas por PR, e grave os segredos com as saídas do Terraform: `TF_STATE_BUCKET` (`state_bucket`) nos dois, `AWS_DEPLOY_ROLE_ARN` (`deploy_role_arn`) e `AWS_DEPLOY_ROLE_ID` (`deploy_role_id`) no `aws` e `AWS_TEARDOWN_ROLE_ARN` (`teardown_role_arn`) e `AWS_TEARDOWN_ROLE_ID` (`teardown_role_id`) no `aws-teardown`. No repositório, fora dos environments, grave `SCREENS_KEY` com um valor aleatório (`openssl rand -hex 32`): ele cifra a senha de demonstração que passa do deploy para o teste das telas.

5. Em outro repositório, troque o `github_subject` do [`github-oidc.tf`](infra/bootstrap/github-oidc.tf) antes de aplicar. O valor vem de `gh api repos/<dono>/<repositório>/actions/oidc/customization/sub`.

### Ensaio local do deploy

O [`docker-compose.aws-rehearsal.yml`](docker-compose.aws-rehearsal.yml) roda o sistema na máquina como ele vai rodar na AWS, sem conta e sem custo: SQL Server 2025 Express e RabbitMQ 4.3, as versões oferecidas lá, e um endereço só, `http://localhost:24000`. O nginx faz o papel do CloudFront: a página na raiz, as APIs em `/api/ledger` e `/api/reconciliation` e o Keycloak em `/auth`, só com o que o login usa. O console de administração e o realm `master` respondem `403`.

É outro projeto do compose, com volumes próprios, então não toca nos dados do dia a dia:

```bash
docker compose -f docker-compose.yml -f docker-compose.aws-rehearsal.yml up -d --build --wait

export COREBANKING_CLIENT_SECRET=operations-dev-secret-2026
url=http://localhost:24000
token_url=$url/auth/realms/core-banking/protocol/openid-connect/token
dotnet run --project tools/CoreBanking.PortfolioSeeder -- --base-url $url/api/ledger --token-url $token_url
dotnet run --project tools/CoreBanking.StatementGenerator -- --api $url/api/ledger --token-url $token_url --date 2026-01-01 --drop 1 --mismatch 1 --extra 1 --output extrato.csv
token=$(curl -s -d grant_type=client_credentials -d client_id=core-banking-operations -d client_secret=$COREBANKING_CLIENT_SECRET $token_url | jq -r .access_token)
curl -H "Authorization: Bearer $token" -F date=2026-01-01 -F file=@extrato.csv $url/api/reconciliation/statements
docker compose -f docker-compose.yml -f docker-compose.aws-rehearsal.yml run --rm regulatory-worker --reference-date 2026-10-31

cd frontend && npm run aws-smoke
```

O `aws-smoke` só lê: abre as quatro telas com o login do supervisor, grava as imagens em `frontend/test-results/aws-smoke-screens` e confere os prefixos, os cabeçalhos de segurança e o que o Keycloak deixa público. Para apagar tudo, use os mesmos dois arquivos com `down -v`.

### Sessão na AWS

O Terraform de [`infra/aws`](infra/aws) cria o sistema inteiro para uma sessão de poucas horas, e o workflow [`aws-deploy.yml`](.github/workflows/aws-deploy.yml), disparado à mão, faz o resto:

| Parte | Na AWS |
|---|---|
| Endereço público, com HTTPS | CloudFront: a página na raiz, as APIs em `/api` e o login em `/auth` |
| Página | S3, que só o CloudFront lê |
| APIs, conciliação e Keycloak | ECS Fargate, atrás de um load balancer sem endereço público, que só o CloudFront alcança |
| Criação dos bancos, migrations e relatório | Tarefas do ECS que rodam uma vez e terminam |
| Banco | RDS SQL Server 2025 Express, numa sub-rede sem saída para a internet |
| Mensageria | Amazon MQ com RabbitMQ 4.3, na mesma situação |
| Relatórios | S3 |
| Senhas | Secrets Manager, geradas a cada sessão |

1. **`deploy`** espera uma aprovação, constrói as imagens, cria a infraestrutura, prepara os bancos, carrega os mesmos dados do ensaio, publica a página e abre as quatro telas com o `aws-smoke`. As imagens das telas ficam como artefato do run.
2. **`teardown-safety`** roda sozinho quatro horas depois, mesmo que o `deploy` tenha falhado, e apaga tudo.
3. **`destroy`** faz o mesmo antes disso. Os dois usam o [`destroy.sh`](infra/aws/destroy.sh), que no fim consulta cada serviço e falha se sobrar algo que gera custo.

Antes de um segundo `deploy`, cancele o run do primeiro, senão a salvaguarda dele apaga a sessão nova. Um run cancelado perde a salvaguarda: se ele já tinha criado algo, dispare o `destroy`.

**Se o `deploy` for interrompido enquanto o Terraform roda**, a trava do estado pode ficar presa, e o `destroy` falha com `Error acquiring the state lock`. Para recuperar:

1. Confira que nenhum run está em andamento e copie o `ID` que aparece no erro.
2. Em `infra/aws`, com a credencial de administrador, rode `terraform init -backend-config="bucket=<state_bucket>"` e `terraform force-unlock <ID>`.
3. Dispare o `destroy` de novo.
4. O que estava sendo criado na hora da interrupção pode não estar no estado, e o `destroy` não o apaga. Se o script listar o banco ou o broker, espere a criação terminar, apague-os com os comandos abaixo e repita o `destroy`. Para qualquer outro item da lista, use o console.

```bash
aws rds delete-db-instance --db-instance-identifier core-bancario-db --skip-final-snapshot
aws mq list-brokers --query 'BrokerSummaries[].[BrokerName,BrokerId]' --output text
aws mq delete-broker --broker-id <BrokerId>
```

Pelos preços de tabela, a sessão custa cerca de US$ 0,30 por hora. O broker é quase metade disso.

**Segurança**
- As senhas vão direto para o Secrets Manager, sem passar pelo estado nem pelo plano do Terraform. A exceção é a do broker, que o provider não aceita de outra forma. Ela muda a cada sessão, e as versões antigas do estado expiram em 7 dias.
- As conexões com o banco conferem o certificado do RDS. As CAs estão em [`certs/`](certs) e entram nas imagens.
- Do Keycloak, só o realm `core-banking` é público. O console de administração e o realm `master` respondem `403`, e nenhum administrador é criado.
- O log do workflow é público, porque o repositório é. O ID da conta, os IDs das roles e as senhas são mascarados, e o plano do Terraform não é mostrado.

**Limites conhecidos**
- Entre o CloudFront e o load balancer, o tráfego vai em HTTP, mas por uma conexão privada da AWS (VPC origin). HTTPS nesse trecho exigiria um domínio próprio.
- Por causa desse trecho, o Keycloak grava os cookies de login sem o atributo `Secure`. O CloudFront redireciona todo acesso para HTTPS, e a página envia HSTS.

O ambiente só recebe dados fictícios e senhas descartáveis.

## Regras de negócio e códigos de erro

- **Partidas dobradas:** todo lançamento tem ao menos duas partidas e a soma dos débitos é igual à dos créditos. Um depósito debita a conta de liquidação (`1.1.2`, ativo) e credita a conta do cliente (`4.1.1.NNNNNN`, passivo).
- **Saldo:** só as contas de cliente guardam saldo, e ele nunca fica negativo. O saldo numa data é sempre recalculado a partir das partidas ([ADR 0006](docs/adr/0006-saldo-armazenado-so-em-contas-de-cliente.md)).
- **Estorno:** não apaga nada. Gera um lançamento novo, com os lados invertidos. Cada lançamento pode ser estornado uma vez, e um estorno não pode ser estornado. A data do estorno não pode ser anterior à do original.
- **Períodos:** fecham em ordem, a partir de `2026-01`, e só depois de terminados. Nenhum lançamento entra num período fechado.
- **No banco:** uma segunda barreira para o que grava sem passar pelo domínio, como um script manual ou uma migration errada. `CHECK` constraints recusam partida com valor zero ou negativo, partida com lado inválido e saldo negativo em conta de cliente, e o login da API não altera nem apaga lançamentos (ver [Logins do banco](#logins-do-banco)).

| HTTP | Código | Quando |
|---|---|---|
| 400 | `idempotency.key_required` | Escrita sem o header `Idempotency-Key` |
| 400 | `idempotency.invalid_key` | Header com mais de um valor, com mais de 100 caracteres ou começando com `module:` (reservado) |
| 400 | `request.invalid` | JSON malformado, data inválida, número fora do intervalo do tipo, `status` desconhecido no filtro da conciliação ou campo obrigatório ausente no envio do extrato |
| 401 | `auth.unauthenticated` | Sem token, ou token vencido, de outro emissor ou para outra API. Sem token, também numa rota inexistente |
| 403 | `auth.forbidden` | Token válido, mas o papel não permite a operação |
| 404 | `request.route_not_found` | Rota inexistente |
| 404 | `account.not_found`, `journal_entry.not_found` | Conta ou lançamento inexistente. Nas rotas por código, também uma conta de cliente |
| 404 | `customer.not_found`, `loan.not_found` | Cliente inexistente na consulta por id ou na concessão, ou pagamento de um contrato inexistente |
| 404 | `report.not_found` | Download de um relatório que não está no bucket |
| 404 | `statement.not_found` | Conciliação de uma data sem extrato enviado |
| 405 | `request.method_not_allowed` | Método HTTP que a rota não aceita |
| 413 | `request.too_large` | Extrato com mais de 5 MB |
| 415 | `request.unsupported_media_type` | Corpo sem `Content-Type: application/json` |
| 409 | `concurrency.conflict` | Conflito de concorrência que persistiu depois das 3 tentativas. No crédito, sem novas tentativas, ou contrato ocupado por outra operação por mais de 10 s |
| 422 | `idempotency.key_reuse_mismatch` | Chave já usada com outra requisição |
| 422 | `customer.name_required`, `customer.name_too_long`, `customer.invalid_name` | Nome vazio, com mais de 200 caracteres ou com caractere de controle ou que o XML não aceita |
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
| 422 | `entry.reversal_before_original` | Estorno com data contábil anterior à do lançamento original |
| 422 | `account.insufficient_balance` | Saque ou transferência maior que o saldo |
| 422 | `account.closed` | Lançamento numa conta encerrada |
| 422 | `account.not_customer_account` | Operação de cliente numa conta interna |
| 422 | `account.balance_not_zero`, `account.already_closed`, `account.cannot_close_internal` | Encerramento com saldo, repetido ou de conta interna |
| 422 | `transfer.same_account` | Origem igual ao destino |
| 422 | `period.invalid_format` | Período fora do formato `yyyy-MM` |
| 422 | `period.already_closed`, `period.out_of_order`, `period.not_ended` | Fechamento repetido, fora de ordem ou de um mês que não terminou |
| 422 | `balance.as_of_in_future` | Saldo pedido para uma data futura |
| 422 | `loan.invalid_amount` | Principal ou parcela zero, negativo, com mais de 2 casas ou acima do limite |
| 422 | `loan.invalid_schedule`, `loan.schedule_mismatch` | Sem parcelas ou com mais de 420, vencimentos fora de ordem ou não posteriores à concessão, ou parcelas que não somam o principal |
| 422 | `loan.not_active`, `loan.installment_already_paid` | Pagamento de contrato pendente, recusado ou quitado, ou de parcela já paga com outro valor |
| 422 | `loan.installment_out_of_order`, `loan.partial_payment_not_supported` | Parcela que não é a próxima em aberto, ou valor diferente do da parcela |
| 422 | `loan.payment_pending`, `loan.payment_before_grant` | Outra parcela esperando o ledger, ou data de pagamento anterior à concessão |
| 422 | `query.invalid_page`, `query.invalid_page_size` | Página menor que 1 ou além da última possível; tamanho fora de 1 a 200 |
| 422 | `statement.missing_header` | Extrato sem o cabeçalho `external_reference,date,amount` na primeira linha |
| 422 | `statement.invalid_lines` | Extrato com linhas inválidas. Cada item de `errors` traz `invalid_field_count`, `invalid_date`, `date_mismatch`, `invalid_amount`, `missing_reference` ou `reference_too_long` |
| 422 | `statement.invalid_encoding` | Extrato que não está em UTF-8 (por exemplo, salvo em Latin-1) |
| 422 | `statement.too_many_lines` | Extrato com mais de 50.000 linhas |

Os códigos `entry.unbalanced`, `entry.too_few_postings`, `posting.invalid_side`, `loan.not_pending_grant` e `loan.payment_not_pending` protegem invariantes do domínio. Os handlers sempre montam lançamentos válidos e só mudam o estado de um contrato quando a mudança é permitida, então a API não chega a devolvê-los.

### Limitações conhecidas

- **Login sem quatro olhos e sem MFA:** o supervisor fecha um período sozinho, embora o fechamento não tenha volta, e o realm de demonstração pede só a senha. Tirar o papel de um usuário só tem efeito quando o token dele vence. Os limites estão no [ADR 0013](docs/adr/0013-login-com-keycloak-e-oidc.md).
- **Saldo histórico com lançamento retroativo:** a regra "a conta de cliente não fica negativa" é conferida contra o saldo atual, não em cada data desde a data contábil. Exemplo: um depósito de 100,00 hoje seguido de um saque de 100,00 com data de dez dias atrás é aceito. O saldo atual fica zero, mas o saldo consultado com `asOf` entre as duas datas aparece negativo. Conferir cada data exigiria recalcular o histórico com bloqueio a cada lançamento retroativo.
- **Centavos em valores enormes, só na tela:** o navegador guarda números com cerca de 15 algarismos, então a partir de uns R$ 70 trilhões a tela pode mostrar centavos errados. O banco e a API usam `decimal` e continuam exatos, inclusive na diferença da conciliação. Corrigir exigiria mandar os valores como texto no contrato das duas APIs.
- **Um relay por instância da API:** duas instâncias publicariam as mesmas mensagens. O inbox da conciliação absorve as cópias, mas o tráfego dobra ([ADR 0010](docs/adr/0010-mensageria-com-rabbitmq-client.md)).
- **RabbitMQ de um nó só, com filas `classic` e um usuário para os dois serviços.** O que mudaria em produção está no ADR 0010.
- **Divergência depois de estornar uma concessão ou um pagamento:** o ledger aceita o estorno, mas o Credit não fica sabendo, e não há no Credit uma função de ajuste. Do mês do estorno em diante, a carteira não fecha com a conta `1.6.1`, e todo relatório é recusado com `position.ledger_mismatch`. O worker agendado tenta de novo a cada dia e registra o erro. Para recomeçar a demonstração, apague o volume (`docker compose down -v`). Em produção, o estorno de uma operação de crédito passaria pelo próprio Credit ([ADR 0012](docs/adr/0012-integracao-credit-ledger-por-idempotencia.md)).
- **Sem limite de requisições nas APIs:** um token válido pode chamá-las quantas vezes quiser. A lista de relatórios é a mais cara, com uma chamada ao S3 por arquivo.
- **O refresh token do frontend pode ser reutilizado** até a sessão acabar (DEBT-021). Ele fica só na memória da página e deixa de valer no logout.
- As dívidas técnicas estão listadas nas auditorias da [fase 1](docs/auditoria/2026-12-07-auditoria-fase-1.md), da [fase 2](docs/auditoria/2026-12-19-auditoria-fase-2.md), da [fase 3](docs/auditoria/2026-12-23-auditoria-fase-3.md) e da [fase 4](docs/auditoria/2026-12-29-auditoria-fase-4.md). A fase 2 resolveu o DEBT-003 (outbox pronto para o relay), o DEBT-004 (índices de leitura) e o DEBT-006 (retenção da idempotência), e a correção da auditoria dela resolveu o DEBT-011 (custo da conciliação por volume) e o DEBT-012 (testes de arquitetura dos hosts). A fase 3 resolveu o DEBT-001 (idempotência fora do host HTTP), e a correção da auditoria dela resolveu do DEBT-013 ao DEBT-016 (espera da trava do contrato, conferências do relatório, meses sem arquivo no modo agendado e chave já lançada com outro pedido). A fase 4 resolveu o DEBT-005 (`CHECK` constraints), o DEBT-007 (logins separados no banco) e o DEBT-010 (imagens e Actions fixadas), e a correção da auditoria dela resolveu do DEBT-022 ao DEBT-025. O DEBT-017, o DEBT-018, o DEBT-019 e o resto do DEBT-020 são requisitos do deploy na AWS.

## Estrutura

```
src/
├─ Modules/                    um módulo = 4 projetos (ver ADR 0001)
│  ├─ Ledger/
│  │  ├─ CoreBanking.Ledger.Domain
│  │  ├─ CoreBanking.Ledger.Application
│  │  ├─ CoreBanking.Ledger.Infrastructure      inclui o OutboxRelay
│  │  └─ CoreBanking.Ledger.Contracts           inclui o evento publicado e o serviço de lançamento
│  ├─ Credit/
│  │  ├─ CoreBanking.Credit.Domain
│  │  ├─ CoreBanking.Credit.Application
│  │  ├─ CoreBanking.Credit.Infrastructure      inclui o reenvio dos lançamentos pendentes
│  │  └─ CoreBanking.Credit.Contracts
│  └─ Reconciliation/
│     ├─ CoreBanking.Reconciliation.Domain
│     ├─ CoreBanking.Reconciliation.Application
│     ├─ CoreBanking.Reconciliation.Infrastructure  consumidor, retry e DLQ
│     └─ CoreBanking.Reconciliation.Contracts
├─ Shared/
│  ├─ CoreBanking.Hosting       login, políticas e OpenAPI das duas APIs
│  └─ CoreBanking.Auth.Client   token de máquina do worker e das ferramentas
└─ Hosts/                      processos executáveis
   ├─ CoreBanking.Api          monolito modular (ledger e crédito)
   ├─ CoreBanking.Reconciliation.Service   serviço de conciliação (ADR 0011)
   └─ CoreBanking.RegulatoryReporting.Worker  relatório regulatório, só por HTTP
tools/
├─ CoreBanking.PortfolioSeeder     gera a carteira de crédito fictícia pela API
└─ CoreBanking.StatementGenerator  gera o extrato fictício a partir do ledger
tests/
├─ CoreBanking.ArchitectureTests             nenhum módulo enxerga outro além do Contracts
├─ CoreBanking.Ledger.Domain.Tests           testes unitários do domínio
├─ CoreBanking.Ledger.Application.Tests      testes dos handlers, com fakes
├─ CoreBanking.Ledger.IntegrationTests       testes de integração (API, banco e broker)
├─ CoreBanking.Credit.Domain.Tests
├─ CoreBanking.Credit.Application.Tests
├─ CoreBanking.Credit.IntegrationTests       inclui o reenvio depois de uma resposta perdida
├─ CoreBanking.Reconciliation.Domain.Tests
├─ CoreBanking.Reconciliation.Application.Tests
├─ CoreBanking.Reconciliation.IntegrationTests  inclui o teste de ponta a ponta
├─ CoreBanking.RegulatoryReporting.Tests     inclui o ponta a ponta com a API, o SQL Server e o Floci
├─ CoreBanking.PortfolioSeeder.Tests
├─ CoreBanking.StatementGenerator.Tests
├─ CoreBanking.Auth.Client.Tests
└─ CoreBanking.Testing                       o init.sql do banco, os logins e os tokens de teste, para as fixtures
frontend/                      aplicação React: login, conciliação, saldo e extrato, relatórios, períodos, e testes de tela
db/                            imagem do db-init e o script que cria databases e logins
keycloak/                      imagem do Keycloak e o realm de demonstração
scripts/                       verificação do CI: imagens e Actions fixadas
openapi/                       contrato das duas APIs, gerado no build e conferido no CI
infra/bootstrap/               Terraform da conta AWS: orçamento, estado, ECR e acesso do GitHub Actions
infra/aws/                     Terraform de uma sessão na AWS, e os scripts que o workflow usa
certs/                         CAs do Amazon RDS, incluídas nas imagens que acessam o banco
docs/adr/                      decisões de arquitetura
docs/auditoria/                auditorias técnicas
```

Arquivos de raiz que valem para toda a solution:

- `global.json`: versão do SDK e o runner de testes (Microsoft Testing Platform).
- `Directory.Build.props`: `net10.0`, nullable e warnings como erro.
- `Directory.Packages.props`: versões de pacotes centralizadas.
- `.editorconfig`: estilo verificado pelo `dotnet format`.
- `docker-compose.e2e.yml`: a cópia isolada do compose para os testes de tela.
- `DESIGN.md` e `PRODUCT.md`: direção visual e produto, para o frontend.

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
- [0012 — Integração do Credit com o Ledger por chave de idempotência, sem transação compartilhada](docs/adr/0012-integracao-credit-ledger-por-idempotencia.md)
- [0013 — Login com Keycloak e OIDC, papéis nas duas APIs e token só em memória no navegador](docs/adr/0013-login-com-keycloak-e-oidc.md)

## Auditoria técnica

- [Auditoria da fase 1](docs/auditoria/2026-12-07-auditoria-fase-1.md): integridade financeira, concorrência, idempotência, segurança e dívida técnica. Cada achado tem evidência reproduzida ou citação de código. Os 7 bugs foram corrigidos, cada um com um teste que falhava antes da correção.
- [Auditoria da fase 2](docs/auditoria/2026-12-19-auditoria-fase-2.md): garantias de entrega entre o ledger e a conciliação, extração do serviço, regras de casamento e upload do extrato. Os 4 bugs e as 2 dívidas foram corrigidos, e os cenários de falha que não tinham teste ganharam um, menos o de dois relays, que é decisão documentada.
- [Auditoria da fase 3](docs/auditoria/2026-12-23-auditoria-fase-3.md): integração do crédito com o ledger, trava por contrato, relatório regulatório e um checklist de segurança de 14 itens. Os 6 bugs e as 4 dívidas foram corrigidos, cada um com um teste que falhava antes da correção, menos as portas do compose, que são configuração.
- [Auditoria da fase 4](docs/auditoria/2026-12-29-auditoria-fase-4.md): login, papéis, dados pessoais, permissões do banco, CI e preparação da AWS, com o mesmo checklist de segurança. Os 2 bugs foram corrigidos. Das 9 dívidas, 4 foram resolvidas, 1 foi aceita, e as outras 4 se fecham com o deploy.

## Como o projeto é desenvolvido

- Uma branch por tarefa e pull request com checklist de autorrevisão. A `main` é protegida e exige CI verde.
- Commits no padrão Conventional Commits, em português.
- TDD com xUnit v3 e, no frontend, Vitest.
- O CI confere que imagens e Actions estão fixadas (`scripts/check-pinned.sh`) e roda `dotnet format --verify-no-changes`, build, testes, `docker compose build` e um teste de fumaça que sobe o compose, chama o `/health/ready` da API e do serviço de conciliação e confere que as duas recusam uma chamada sem token e aceitam um token real do Keycloak. Outros dois jobs cuidam do frontend: um roda lint, testes, conferência dos tipos gerados e build; o outro sobe o compose isolado e roda os testes de tela.
- Código e identificadores em inglês; documentação em português.
