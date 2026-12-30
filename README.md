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
- **Conciliação:** um serviço próprio, com database própria ([ADR 0011](docs/adr/0011-extracao-da-conciliacao-para-servico-proprio.md)). Consome os eventos do ledger via RabbitMQ, com retry e fila de mensagens mortas ([ADR 0010](docs/adr/0010-mensageria-com-rabbitmq-client.md)), e concilia contra um extrato externo fictício. Ver [Conciliação](docs/conciliacao.md).
- **Crédito:** um módulo do monolito. A concessão e o pagamento de parcela lançam no ledger sem transação compartilhada com ele: o contrato fica pendente até o ledger confirmar, e o reenvio usa a mesma chave de idempotência ([ADR 0012](docs/adr/0012-integracao-credit-ledger-por-idempotencia.md)).
- **Relatório regulatório:** um Worker Service calcula a posição de crédito por cliente, valida contra a contabilidade e contra um XSD, e envia o arquivo para o S3, emulado localmente pelo Floci ([ADR 0003](docs/adr/0003-floci-como-emulador-de-aws.md)). Ver [Relatório regulatório](docs/relatorio-regulatorio.md).

## Fases

| Fase | Entrega | Status |
|---|---|---|
| 0 | Estrutura do repositório, CI, compose, ADRs iniciais | ✅ Concluída |
| 1 | Ledger: partidas dobradas, idempotência, concorrência, períodos contábeis, outbox | ✅ Concluída |
| 2 | Conciliação: RabbitMQ, outbox relay, retry, dead-letter, extração para serviço próprio | ✅ Concluída |
| 3 | Crédito e relatório regulatório: Worker Service, validação, XML, upload para S3 | ✅ Concluída |
| 4 | Login, frontend e AWS: Keycloak (OIDC), OpenAPI, telas de back office em React + TypeScript e deploy curto na AWS | 🚧 Em construção |
| 5 | Observabilidade: OpenTelemetry, com tracing entre a API, o relay e a conciliação | — |

## Documentação

- [Ambiente local](docs/ambiente-local.md): como rodar com `docker compose up`, logins, testes e imagens fixadas.
- [API](docs/api.md): rotas, regras de negócio, códigos de erro e contrato OpenAPI.
- [Arquitetura](docs/arquitetura.md): módulos, frontend e estrutura do repositório.
- [Conciliação](docs/conciliacao.md) e [relatório regulatório](docs/relatorio-regulatorio.md), com os roteiros de demonstração.
- [AWS](docs/aws/README.md): preparar a conta, ensaiar na máquina e fazer uma sessão.
- [Limitações conhecidas](docs/limitacoes-conhecidas.md).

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
