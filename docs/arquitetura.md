# Arquitetura

![Mapa da arquitetura: Keycloak, frontend, API com os módulos Credit e Ledger, conciliação, worker do relatório, SQL Server, RabbitMQ e S3](architecture/arquitetura.png)

- **Monolito modular:** um processo só, dividido em módulos. Cada módulo tem quatro projetos (`Domain`, `Application`, `Infrastructure`, `Contracts`) e um schema próprio no banco. Um módulo só enxerga o `Contracts` de outro. Ver [ADR 0001](adr/0001-monolito-modular-na-fase-1.md).
- **Ledger:** a contabilidade do sistema. Cada operação gera um lançamento cujos débitos e créditos sempre fecham em zero. Tem idempotência por chave e concorrência otimista. Os eventos a publicar são gravados na mesma transação, numa tabela chamada outbox.
- **Conciliação:** um serviço próprio, com database própria ([ADR 0011](adr/0011-extracao-da-conciliacao-para-servico-proprio.md)). Recebe os eventos do ledger pelo RabbitMQ, com retry e fila de mensagens mortas (DLQ) ([ADR 0010](adr/0010-mensageria-com-rabbitmq-client.md)). Depois os compara com um extrato externo fictício. Ver [Conciliação](conciliacao.md).
- **Crédito:** um módulo do monolito. A concessão e o pagamento de parcela lançam no ledger, sem transação compartilhada com ele. O contrato fica pendente até o ledger confirmar, e o reenvio usa a mesma chave de idempotência ([ADR 0012](adr/0012-integracao-credit-ledger-por-idempotencia.md)).
- **Relatório regulatório:** um Worker Service, que calcula a posição de crédito de cada cliente. Ele a valida contra o ledger e contra um XSD e envia o arquivo para o S3. Na máquina local, o S3 é emulado pelo Floci ([ADR 0003](adr/0003-floci-como-emulador-de-aws.md)). Ver [Relatório regulatório](relatorio-regulatorio.md).

## Frontend

Uma aplicação React + TypeScript em [`frontend/`](../frontend/), para o analista e o supervisor de back office. Ela tem o login e as telas de conciliação, de saldo e extrato, de relatórios e de períodos.

Com o `docker compose up` rodando, abra `http://localhost:3000` e entre com um dos usuários do [login local](ambiente-local.md#login-local).

### As quatro telas

**Conciliação** (`/conciliacao`)

- Mostra as divergências de uma data, com uma frase que explica cada uma. As setas ↑ e ↓ percorrem os itens.
- Abre no dia anterior, porque o extrato de um dia chega na manhã seguinte.
- O endereço guarda a data, a aba e o item, então um link reabre a mesma consulta.
- Para ver dados, execute o [roteiro dos 4 status](conciliacao.md#roteiro-os-4-status) e abra `http://localhost:3000/conciliacao?data=2026-11-20`.

**Saldo e extrato** (`/saldo-e-extrato`)

- Procura o cliente por uma parte do nome.
- Mostra o saldo da conta dele numa data (hoje, se nenhuma for escolhida) e o extrato até essa data. São páginas de 50 lançamentos, do mais antigo ao mais recente.
- O endereço guarda o cliente, a data e a página. Do cliente, só o id, nunca o nome nem o CPF.

**Relatórios** (`/relatorios`)

- Lista os arquivos do relatório regulatório, do mês mais recente ao mais antigo, com a data, o tamanho e o SHA-256 de cada um.
- O supervisor baixa o arquivo por ali. O analista vê a mesma lista, sem o botão, porque o arquivo traz o CPF completo dos clientes.

**Períodos** (`/periodos`)

- Lista os meses do calendário contábil, do atual ao primeiro, cada um aberto ou fechado.
- O supervisor fecha por ali o próximo período, depois de uma confirmação, porque o fechamento não tem volta. O analista vê a mesma lista, sem o botão.
- Se a rede cair antes da resposta, tentar de novo na mesma caixa de diálogo repete a chave de idempotência.

### Login e papéis

- **Login:** Authorization Code com PKCE, com o `oidc-client-ts`.
- **Token só na memória da página.** Ao recarregar, o Keycloak devolve a sessão sem pedir senha.
- **Renovação:** o token é renovado 1 minuto antes de vencer. A sessão dura enquanto a aba estiver aberta, até o limite de 10 horas do Keycloak.
- **Papel na tela é conveniência.** Quem decide é a API, que confere o papel no token a cada chamada.

### Como o frontend conversa com as APIs

- **Tipos gerados do contrato:** `npm run generate:api` cria os tipos TypeScript a partir de [`openapi/`](../openapi/). O CI gera de novo e falha se o resultado for diferente do que está no Git.
- **Nenhum endereço no build.** A aplicação lê `/config.json` ao abrir. No container, o arquivo é escrito na subida a partir das variáveis `OIDC_AUTHORITY`, `OIDC_CLIENT_ID`, `LEDGER_API_URL` e `RECONCILIATION_API_URL`. Se faltar uma, o container não sobe.
- **CORS.** A página e as APIs têm origens diferentes, então cada API libera as origens da lista `Cors:AllowedOrigins`. No compose, são o frontend (`http://localhost:3000`) e o servidor de desenvolvimento (`http://localhost:5173`).

Sem a lista, nenhuma outra origem lê a API pelo navegador. Isso protege quem usa o navegador. O que protege a API é o token.

### Direção visual

Cores, fontes, espaços e regras estão no [`DESIGN.md`](../DESIGN.md). Para quem é e o que a aplicação faz, no [`PRODUCT.md`](../PRODUCT.md).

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
docs/architecture/             mapas da documentação e o script que os desenha
```

Arquivos de raiz que valem para toda a solution:

- `global.json`: versão do SDK e o runner de testes (Microsoft Testing Platform).
- `Directory.Build.props`: `net10.0`, nullable e warnings como erro.
- `Directory.Packages.props`: versões de pacotes centralizadas.
- `.editorconfig`: estilo verificado pelo `dotnet format`.
- `docker-compose.e2e.yml`: a cópia isolada do compose para os testes de tela.
- `DESIGN.md` e `PRODUCT.md`: direção visual e produto, para o frontend.
