# Ambiente local

**Pré-requisitos:** [Docker Desktop](https://www.docker.com/products/docker-desktop/) e, para desenvolver, o [SDK do .NET 10](https://dotnet.microsoft.com/download) e o [Node.js 26](https://nodejs.org/) (só para o frontend).

```bash
docker compose up
```

- O frontend fica em `http://localhost:3000` e pede login. Ver [Frontend](arquitetura.md#frontend).
- A API sobe em `http://localhost:8080`. Health check em `http://localhost:8080/health`.
- O serviço de conciliação sobe em `http://localhost:8082`, com database própria ([ADR 0011](adr/0011-extracao-da-conciliacao-para-servico-proprio.md)). Health check em `http://localhost:8082/health`.
- O SQL Server fica em `localhost:1433`. O `sa` fica com o serviço `db-init`, que roda a cada subida e cria as databases e os logins, e com o healthcheck do próprio SQL Server. Cada serviço conecta com o próprio login (ver [Logins do banco](#logins-do-banco)). As senhas padrão de desenvolvimento estão em [`.env.example`](../.env.example). Para trocar, copie o arquivo para `.env`.
- O Keycloak, que emite os tokens de login, fica em `http://localhost:8180`. Ver [Login local](#login-local).
- O RabbitMQ fica em `localhost:5672`, e o painel de gestão em `http://localhost:15672`. Usuário e senha padrão também estão no [`.env.example`](../.env.example).
- O Floci, emulador do S3, fica em `http://localhost:4566`, com o bucket `regulatory-reports` já criado. Ele aceita qualquer credencial não vazia, por exemplo `test`/`test`.
- O worker do relatório regulatório roda agendado, sem porta. Ver [Relatório regulatório](relatorio-regulatorio.md).
- Todas as portas ficam só no `127.0.0.1`, porque as senhas padrão são públicas: outra máquina da rede não alcança o banco nem o broker.

## Logins do banco

Cada database do sistema tem dois logins: o do migrator, que altera o schema, e o da aplicação, que só lê e grava dados. O Keycloak tem um só, porque ele mesmo cria e migra as próprias tabelas.

| Login | Database | Permissão |
|---|---|---|
| `core_banking_migrator` | `CoreBanking` | `db_owner` da database, para as migrations do ledger e do crédito |
| `core_banking_api` | `CoreBanking` | Lê e grava nos schemas `ledger` e `credit`. Não altera nem apaga lançamentos e partidas |
| `reconciliation_migrator` | `CoreBankingReconciliation` | `db_owner` da database, para as migrations da conciliação |
| `reconciliation_service` | `CoreBankingReconciliation` | Lê e grava no schema `reconciliation` |
| `keycloak` | `keycloak` | `db_owner` da database, sem acesso às outras duas |

- As permissões ficam em papéis de banco (`ledger_writer`, `credit_writer` e `reconciliation_writer`), e o `GRANT` e o `DENY` de cada papel vêm das migrations. O `db-init` ([`db/init/init.sql`](../db/init/init.sql)) cria as databases, os logins, os usuários e os papéis que faltarem, e coloca cada usuário no seu papel. Assim as mesmas migrations valem em outro ambiente, com outros logins e senhas.
- No ledger, o `DENY UPDATE, DELETE` em `JournalEntries` e `Postings` vence a permissão do schema. Um lançamento gravado não muda: uma correção é um estorno. A API também só tem `DELETE` numa tabela dos schemas `ledger` e `credit`, a das chaves de idempotência, para apagar as vencidas.
- Nos três schemas, o login da aplicação também não grava no `__EFMigrationsHistory`, onde o migrator registra as migrations que já aplicou: apagar uma linha quebraria o próximo deploy, e inserir uma faria o migrator pular uma migration.

## Login local

O [Keycloak](https://www.keycloak.org/) é o servidor de identidade (OpenID Connect). O compose sobe com o realm `core-banking` pronto, a partir de [`keycloak/core-banking-realm.json`](../keycloak/core-banking-realm.json). As duas APIs só respondem a quem manda um access token dele, e decidem pelo papel que vem no token ([ADR 0013](adr/0013-login-com-keycloak-e-oidc.md)).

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

- Só `/health`, `/health/ready` e a [documentação da API](api.md#documentação-da-api) respondem sem token. Uma rota nova já nasce fechada: sem política declarada, ela ainda exige um dos quatro papéis.
- **As senhas e os segredos são fictícios e públicos.** Só valem neste compose, com as portas no `127.0.0.1`. Todos estão no [`.env.example`](../.env.example), inclusive o do console de administração (`http://localhost:8180/admin`, usuário `admin`).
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

Para chamar como pessoa, use o botão *Authorize* do [Swagger UI](api.md#documentação-da-api) e entre com um dos dois usuários.

## Testes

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

## Desenvolver o frontend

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

## Imagens e Actions fixadas

Uma tag de imagem (`2025-latest`, `10.0`) ou de Action (`@v4`) pode passar a apontar para outro conteúdo sem nenhuma mudança no repositório. Por isso toda imagem do compose e dos Dockerfiles leva o digest ao lado da tag (`tag@sha256:...`), e toda Action leva o SHA do commit, com a versão num comentário (`actions/checkout@<sha> # v4.4.0`).

- O [`scripts/check-pinned.sh`](../scripts/check-pinned.sh) roda no CI e falha se alguma referência não estiver fixada.
- O [Dependabot](../.github/dependabot.yml) abre toda semana PRs que atualizam a tag e o digest juntos, para os pacotes NuGet e npm, as imagens dos Dockerfiles e do compose, as Actions e o provider do Terraform.
- A exceção é a CU do SQL Server. O Dependabot lê `-CU11-GDR1-ubuntu-24.04` como sufixo e não compara CUs, então só atualiza o digest se a Microsoft republicar a mesma tag. A troca de CU é manual, no `docker-compose.yml`, no `db/Dockerfile` e nas fixtures, no mesmo PR.
- O projeto segue no .NET 10 LTS ([ADR 0004](adr/0004-dotnet-10-lts-como-plataforma.md)): as imagens `dotnet/*` e os pacotes `Microsoft.AspNetCore.*`, `Microsoft.Bcl.*`, `Microsoft.EntityFrameworkCore*`, `Microsoft.Extensions.*` e o `dotnet-ef` recebem só versões de correção e menores, nunca um major novo. Cada um desses conjuntos chega num PR só, porque as versões saem juntas.
- No frontend, duas trocas também são manuais: um major do TypeScript, que depende do suporte do `typescript-eslint`, e a linha estável do nginx (hoje a 1.30), porque o Dependabot não a distingue da linha de desenvolvimento.
- As fixtures de teste (Testcontainers) usam as mesmas imagens do compose. O Dependabot não lê C#, então quem aceita um PR que muda uma imagem do compose atualiza a fixture no mesmo PR. O script confere que cada imagem das fixtures, e a do `db/Dockerfile`, é igual à do compose.

## Como o projeto é desenvolvido

- Uma branch por tarefa e pull request com checklist de autorrevisão. A `main` é protegida e exige CI verde.
- Commits no padrão Conventional Commits, em português.
- TDD com xUnit v3 e, no frontend, Vitest.
- O CI confere que imagens e Actions estão fixadas (`scripts/check-pinned.sh`) e roda `dotnet format --verify-no-changes`, build, testes, `docker compose build` e um teste de fumaça que sobe o compose, chama o `/health/ready` da API e do serviço de conciliação e confere que as duas recusam uma chamada sem token e aceitam um token real do Keycloak. Outros dois jobs cuidam do frontend: um roda lint, testes, conferência dos tipos gerados e build; o outro sobe o compose isolado e roda os testes de tela.
- Código e identificadores em inglês; documentação em português.
