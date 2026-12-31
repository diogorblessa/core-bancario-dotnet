# Ambiente local

O sistema inteiro roda em containers, sem conta em nuvem.

**Para rodar:** [Docker Desktop](https://www.docker.com/products/docker-desktop/).

**Para desenvolver:** também o [SDK do .NET 10](https://dotnet.microsoft.com/download) e, só para o frontend, o [Node.js 26](https://nodejs.org/).

```bash
docker compose up
```

## Endereços

| Serviço | Endereço | Observação |
|---|---|---|
| Frontend | `http://localhost:3000` | Pede login. Ver [Frontend](arquitetura.md#frontend) |
| API do ledger e do crédito | `http://localhost:8080` | Health check em `http://localhost:8080/health` |
| Serviço de conciliação | `http://localhost:8082` | Health check em `http://localhost:8082/health`. Tem database própria ([ADR 0011](adr/0011-extracao-da-conciliacao-para-servico-proprio.md)) |
| Keycloak | `http://localhost:8180` | Emite os tokens de login. Ver [Login local](#login-local) |
| SQL Server | `localhost:1433` | Cada serviço tem o próprio login. Ver [Logins do banco](#logins-do-banco) |
| RabbitMQ | `localhost:5672` | Painel de gestão em `http://localhost:15672` |
| Floci, o emulador do S3 | `http://localhost:4566` | O bucket `regulatory-reports` já vem criado. Aceita qualquer credencial não vazia, por exemplo `test`/`test` |
| Grafana | `http://localhost:3001` | Abre no painel do outbox, das filas e dos alertas, com os traces e os logs da API e da conciliação. Abre sem login, já como administrador. Os dados somem quando o container é recriado |
| Worker do relatório regulatório | Sem porta | Roda agendado. Ver [Relatório regulatório](relatorio-regulatorio.md) |

As senhas padrão de desenvolvimento estão em [`.env.example`](../.env.example). Para trocar, copie o arquivo para `.env`.

Essas senhas são públicas. Por isso todas as portas ficam só no `127.0.0.1`, e outra máquina da rede não alcança o banco nem o RabbitMQ.

## Logins do banco

Cada database do sistema tem dois logins: o do migrator, que altera o schema, e o da aplicação, que só lê e grava dados. O Keycloak tem um só, porque ele mesmo cria e migra as próprias tabelas.

| Login | Database | Permissão |
|---|---|---|
| `core_banking_migrator` | `CoreBanking` | `db_owner` da database, para as migrations do ledger e do crédito |
| `core_banking_api` | `CoreBanking` | Lê e grava nos schemas `ledger` e `credit`. Não altera nem apaga lançamentos e partidas |
| `reconciliation_migrator` | `CoreBankingReconciliation` | `db_owner` da database, para as migrations da conciliação |
| `reconciliation_service` | `CoreBankingReconciliation` | Lê e grava no schema `reconciliation` |
| `keycloak` | `keycloak` | `db_owner` da database, sem acesso às outras duas |

O `sa`, administrador do SQL Server, só é usado pelo healthcheck do banco e pelo `db-init`. Nenhum outro serviço conecta com ele.

### Quem cria o quê

O serviço `db-init` roda a cada subida, com o script [`db/init/init.sql`](../db/init/init.sql). Ele cria as databases, os logins, os usuários e os papéis que faltarem, e coloca cada usuário no seu papel.

As permissões ficam nos papéis: `ledger_writer`, `credit_writer` e `reconciliation_writer`. O `GRANT` e o `DENY` de cada um vêm das migrations. Assim, as mesmas migrations valem em outro ambiente, com outros logins e senhas.

### O que a aplicação não pode fazer

- **Alterar ou apagar um lançamento.** No ledger, o `DENY UPDATE, DELETE` em `JournalEntries` e `Postings` vence a permissão do schema. Uma correção é um estorno.
- **Apagar outros dados.** Nos schemas `ledger` e `credit`, a API só tem `DELETE` na tabela das chaves de idempotência, para apagar as vencidas.
- **Mexer no histórico de migrations.** Nos três schemas, o login da aplicação não grava no `__EFMigrationsHistory`. Apagar uma linha dali quebraria o próximo deploy, e inserir uma faria o migrator pular uma migration.

## Login local

O [Keycloak](https://www.keycloak.org/) é o servidor de identidade (OpenID Connect). O compose sobe com o realm `core-banking` pronto, a partir de [`keycloak/core-banking-realm.json`](../keycloak/core-banking-realm.json). Um realm é o conjunto de usuários, clientes e papéis de um sistema.

As duas APIs só respondem a quem manda um access token do Keycloak, e decidem pelo papel que vem no token ([ADR 0013](adr/0013-login-com-keycloak-e-oidc.md)).

**Os usuários, as senhas e os segredos são fictícios e públicos.** Só valem neste compose. Todos estão no [`.env.example`](../.env.example), inclusive o do console de administração (`http://localhost:8180/admin`, usuário `admin`).

### Pessoas

| Usuário | Senha | Papel |
|---|---|---|
| `ana.lima` | `Ana_Dev_2026` | `analyst`: lê |
| `bruno.costa` | `Bruno_Dev_2026` | `supervisor`: lê, fecha períodos e baixa relatórios |

### Máquinas e aplicações

| Cliente | Tipo | Papéis possíveis no token | Audiências |
|---|---|---|---|
| `core-banking-web` | Público, Authorization Code com PKCE obrigatório | `analyst`, `supervisor` | `core-banking-api`, `reconciliation-service` |
| `core-banking-operations` | Máquina, client credentials | `operator`, `supervisor` | `core-banking-api`, `reconciliation-service` |
| `regulatory-reporting-worker` | Máquina, client credentials | `reporting` | `core-banking-api` |

### O que cada papel pode

| Rota | `analyst` | `supervisor` | `operator` | `reporting` |
|---|---|---|---|---|
| Leituras do ledger e da conciliação, e a lista de relatórios | sim | sim | sim | sim |
| `GET /loans` (CPF completo) | não | não | não | sim |
| `POST /periods/{yyyy-MM}/close` | não | sim | não | não |
| `GET /reports/{yyyy-MM}/{arquivo}` (arquivo com o CPF completo) | não | sim | não | não |
| Demais escritas do ledger e do crédito, e `POST /statements` | não | não | sim | não |

Só `/health`, `/health/ready` e a [documentação da API](api.md#documentação-da-api) respondem sem token. Uma rota nova já nasce fechada: sem política declarada, ela ainda exige um dos quatro papéis.

### Regras do login

- O access token vale 5 minutos, e a sessão ociosa, 30. Os papéis vêm no claim `roles`.
- Cinco senhas erradas seguidas bloqueiam o usuário por 1 minuto. A espera cresce se os erros continuarem, até 15 minutos.
- O emissor (`iss`) é sempre `http://localhost:8180/realms/core-banking`. Isso vale também para os containers, que pedem o token em `http://keycloak:8080`. O CI pede um token pelos dois endereços e confere `iss`, `aud`, `azp` e `roles`.

### Mudar o realm, os segredos ou as senhas

O realm só é importado quando ainda não existe. Uma mudança no arquivo dele, nos segredos ou nas senhas pede `docker compose down -v`. **O comando também apaga os dados do ledger e da conciliação.**

### Chamar a API

Como máquina, peça um token e mande-o no header `Authorization`. No bash:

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

Como pessoa, use o botão *Authorize* do [Swagger UI](api.md#documentação-da-api) e entre com um dos dois usuários.

## Testes

```bash
dotnet test
```

- **Domínio e Application:** rodam em memória, sem Docker. Os da Application usam fakes escritos à mão no lugar do banco.
- **Integração:** sobem containers reais (SQL Server, RabbitMQ e Floci) com Testcontainers, então o Docker precisa estar rodando.

Os testes de integração rodam o mesmo `init.sql` do compose, aplicam as migrations com o login do migrator e sobem a API com o dela. Assim, uma permissão que falta quebra a suíte.

Nenhum teste precisa do Keycloak: eles assinam os próprios tokens, com uma chave criada no processo.

### Cobertura de código

```bash
dotnet test --coverage --coverage-output-format cobertura
```

Cada projeto de teste grava um arquivo `.cobertura.xml` em `TestResults/`. Os testes usam o Microsoft.Testing.Platform (ver `global.json`), então a opção `--collect:"XPlat Code Coverage"` do VSTest não funciona aqui.

### Testes bloqueados no Windows 11

O `dotnet test` pode falhar com "Uma política de Controle de Aplicativo bloqueou este arquivo". É o **Controle inteligente de aplicativos** (Smart App Control), que bloqueia os executáveis de teste porque eles não têm assinatura digital.

Em máquina de desenvolvimento, desative-o em *Segurança do Windows → Controle de aplicativos e do navegador*. **Dependendo da versão do Windows, religá-lo exige reinstalar o sistema.**

## Desenvolver o frontend

Com o compose rodando, este comando abre a aplicação em `http://localhost:5173` e recarrega a cada mudança:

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

### Testes de tela

Os testes de tela usam o Playwright, com o axe para acessibilidade. Eles rodam no sistema real, inclusive no formulário do Keycloak.

Como fecham períodos e trocam extratos, só rodam numa cópia isolada do compose, com outro nome, outros volumes e outras portas. Eles param se `E2E_ISOLATED` não for `1` ou se a porta não for a 23000.

Na raiz do repositório:

```bash
docker compose -f docker-compose.yml -f docker-compose.e2e.yml up -d --build --wait
cd frontend
npx playwright install chromium
E2E_ISOLATED=1 npm run e2e
cd ..
docker compose -f docker-compose.yml -f docker-compose.e2e.yml down -v
```

No PowerShell, defina a variável antes: `$env:E2E_ISOLATED = "1"; npm run e2e`.

## Imagens e Actions fixadas

Uma tag de imagem (`2025-latest`, `10.0`) ou de Action (`@v4`) pode passar a apontar para outro conteúdo sem nenhuma mudança no repositório. Por isso cada referência leva também um hash:

- **Imagens** do compose e dos Dockerfiles levam o digest ao lado da tag (`tag@sha256:...`).
- **Actions** levam o SHA do commit, com a versão num comentário (`actions/checkout@<sha> # v4.4.0`).

O [`scripts/check-pinned.sh`](../scripts/check-pinned.sh) roda no CI e falha se alguma referência não estiver fixada.

### O que o Dependabot atualiza

O [Dependabot](../.github/dependabot.yml) abre PRs toda semana e atualiza a tag e o digest juntos. Ele cobre os pacotes NuGet e npm, as imagens dos Dockerfiles e do compose, as Actions e o provider do Terraform.

O projeto segue no .NET 10 LTS ([ADR 0004](adr/0004-dotnet-10-lts-como-plataforma.md)). Por isso estas dependências só recebem versões de correção e menores, nunca um major novo:

- as imagens `dotnet/*`;
- `Microsoft.AspNetCore.*`, `Microsoft.Bcl.*`, `Microsoft.EntityFrameworkCore*` e `Microsoft.Extensions.*`;
- o `dotnet-ef`.

Cada um desses conjuntos chega num PR só, porque as versões saem juntas.

### O que é atualizado à mão

- **A versão do SQL Server.** O Dependabot lê `-CU11-GDR1-ubuntu-24.04` como sufixo e não compara as atualizações cumulativas (CUs). Ele só atualiza o digest se a Microsoft republicar a mesma tag. A troca de CU é feita no `docker-compose.yml`, no `db/Dockerfile` e no `SqlServerContainer.cs` dos testes, no mesmo PR. Hoje a imagem às vezes [cai ao subir](https://github.com/microsoft/mssql-docker/issues/974), e o compose e os testes tentam de novo. A Microsoft prometeu a correção para a CU12: com ela, as novas tentativas podem sair.
- **As imagens das fixtures de teste (Testcontainers).** São as mesmas do compose, mas o Dependabot não lê C#. Quem aceita um PR que muda uma imagem do compose atualiza a fixture no mesmo PR. O `check-pinned.sh` confere que as imagens das fixtures e a do `db/Dockerfile` são iguais às do compose.
- **Um major do TypeScript,** que depende do suporte do `typescript-eslint`.
- **A linha estável do nginx,** hoje a 1.30. O Dependabot não a distingue da linha de desenvolvimento.

## Como o projeto é desenvolvido

- Uma branch por tarefa e pull request com checklist de autorrevisão. A `main` é protegida e exige CI verde.
- Commits no padrão Conventional Commits, em português.
- TDD com xUnit v3 e, no frontend, Vitest.
- Código e identificadores em inglês; documentação em português.

O CI tem quatro jobs:

1. **Backend:** confere as imagens e Actions fixadas (`scripts/check-pinned.sh`) e roda `dotnet format --verify-no-changes`, build, testes e `docker compose build`. Depois sobe o compose e faz um teste de fumaça, uma checagem rápida de que o sistema responde.
2. **Frontend:** roda lint, testes, conferência dos tipos gerados e build.
3. **Testes de tela:** sobe o compose isolado e roda o Playwright.
4. **Infraestrutura:** confere a formatação e a validade do Terraform e testa as funções do CloudFront. Não acessa a conta da AWS.

O teste de fumaça chama o `/health/ready` da API e do serviço de conciliação. Ele também confere que as duas recusam uma chamada sem token e aceitam um token real do Keycloak.
