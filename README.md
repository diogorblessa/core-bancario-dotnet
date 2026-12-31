# ![Core bancário em .NET](docs/architecture/banner.png)

[![CI](https://github.com/diogorblessa/core-bancario-dotnet/actions/workflows/ci.yml/badge.svg)](https://github.com/diogorblessa/core-bancario-dotnet/actions/workflows/ci.yml)

Um mini core bancário. Ele registra depósitos, saques, transferências e empréstimos com contabilidade de partidas dobradas e compara os lançamentos com o extrato do banco. Também gera um relatório de crédito, no estilo do que um banco envia ao regulador.

É um projeto de portfólio, com backend em .NET, telas em React e deploy na AWS.

**Explicação em vídeo (8 min):** o caminho de um depósito pelo sistema, da contabilidade à AWS. O player começa sem som.

https://github.com/user-attachments/assets/9ea3aac0-236c-4dee-a6e6-1fc40d163caf

![Tela de conciliação aberta num endereço da AWS: três divergências do dia, com o detalhe de um depósito em que o extrato tem R$ 1,00 a mais que o razão](docs/aws/conciliacao.png)

*A tela de conciliação, rodando na AWS. O sistema achou três divergências entre a contabilidade e o extrato, e explica a selecionada: o extrato tem R$ 1,00 a mais.*

> Todos os dados são fictícios. O relatório é **inspirado** no Documento 3040 (SCR) do Banco Central, de forma simplificada e **sem nenhuma pretensão de conformidade real**.

| Área | Tecnologias |
|---|---|
| Backend | C#, .NET 10, ASP.NET Core, EF Core, Worker Service |
| Dados e mensageria | SQL Server, RabbitMQ |
| Frontend | React, TypeScript, Vite |
| Segurança | Keycloak, OpenID Connect, papéis por rota, menor privilégio no banco |
| Nuvem | AWS (CloudFront, ECS Fargate, RDS, Amazon MQ, S3), Terraform |
| Testes e CI | xUnit, Testcontainers, Vitest, Playwright, GitHub Actions |

## O que o sistema faz

- **Contabilidade (ledger):** Cada operação vira um lançamento em que a soma dos débitos é igual à dos créditos. Um lançamento gravado não muda: uma correção é um estorno. Um mês fechado não aceita mais lançamentos.
- **Conciliação:** Compara os lançamentos com o extrato do banco e separa o que bate, o que tem valor diferente e o que falta de um lado ou do outro.
- **Crédito e relatório:** Concede empréstimos, recebe parcelas e, com o mês fechado, gera um XML com a posição de cada cliente. Se a carteira não fecha com o ledger, o arquivo não sai.
- **Telas de back office:** O analista consulta. O supervisor também fecha períodos e baixa relatórios.

<table>
  <tr>
    <td width="50%"><img src="docs/aws/saldo-e-extrato.png" alt="Tela de saldo e extrato de uma cliente, com o CPF mascarado"></td>
    <td width="50%"><img src="docs/aws/periodos.png" alt="Tela de períodos contábeis, com o botão que fecha o próximo mês"></td>
  </tr>
  <tr>
    <td align="center"><em>Saldo e extrato em qualquer data, com o CPF mascarado</em></td>
    <td align="center"><em>Fechamento mensal, só para o supervisor</em></td>
  </tr>
</table>

## Arquitetura

![Mapa da arquitetura: Keycloak, frontend, API com os módulos Credit e Ledger, conciliação, worker do relatório, SQL Server, RabbitMQ e S3](docs/architecture/arquitetura.png)

O ledger e o crédito são módulos de um **monolito modular**. Cada um tem o próprio schema e só enxerga o contrato público do outro. Um teste de arquitetura falha se alguém furar essa regra ([ADR 0001](docs/adr/0001-monolito-modular-na-fase-1.md)).

A conciliação nasceu como módulo e depois virou um serviço com banco próprio, sem mudar o código do módulo ([ADR 0011](docs/adr/0011-extracao-da-conciliacao-para-servico-proprio.md)).

O worker do relatório é um terceiro processo, que só fala HTTP com a API.

Mais detalhes em [Arquitetura](docs/arquitetura.md).

## Os problemas difíceis

### Um depósito enviado duas vezes não pode contar em dobro

Se a rede cai antes da resposta, o cliente tenta de novo. Por isso toda escrita do ledger exige uma chave de idempotência, gravada **na mesma transação** do lançamento. A repetição recebe a resposta já gravada, e a mesma chave com outro conteúdo é recusada.

Um teste envia 10 pedidos iguais ao mesmo tempo e confere que só um lançamento foi feito. [ADR 0007](docs/adr/0007-idempotencia-por-chave-na-mesma-transacao.md)

### Duas operações na mesma conta ao mesmo tempo

O saldo tem controle de versão (`rowversion`). Se outra operação gravou antes, a perdedora relê o saldo e tenta de novo, até 3 vezes. Já o calendário contábil usa bloqueio: o fechamento do mês espera os lançamentos em andamento, e nenhum entra depois. [ADR 0008](docs/adr/0008-concorrencia-otimista-nas-contas-e-bloqueio-no-calendario.md)

![Fluxo de uma escrita: o filtro confere a chave, o executor trava e busca a chave no banco, o handler grava o lançamento, e tudo é confirmado numa transação só](docs/architecture/fluxo-escrita.png)

### Avisar a conciliação sem perder nem repetir eventos

Gravar no banco e publicar na fila são duas operações, e uma pode falhar sem a outra. Por isso o evento é gravado no banco junto com o lançamento, numa tabela chamada **outbox**. Um serviço em segundo plano o publica depois, até o RabbitMQ confirmar.

Do outro lado, a conciliação registra cada mensagem recebida em outra tabela, o **inbox**, e descarta as cópias. Uma falha temporária volta em 5 segundos. O que não tem conserto vai para uma fila separada (DLQ), à espera de uma pessoa. [ADR 0010](docs/adr/0010-mensageria-com-rabbitmq-client.md)

![Fluxo da conciliação: o ledger grava o lançamento e o outbox, o relay publica no RabbitMQ, o consumidor grava o item, e o extrato do banco é comparado com ele](docs/architecture/fluxo-conciliacao.png)

### Conceder um empréstimo quando o ledger não responde

O contrato e o lançamento são gravados por módulos diferentes, sem transação em comum. O contrato nasce **pendente** e só fica ativo quando o ledger confirma. Se a resposta se perde, um serviço em segundo plano reenvia o pedido com a mesma chave, e o ledger devolve o lançamento que já existe. [ADR 0012](docs/adr/0012-integracao-credit-ledger-por-idempotencia.md)

### Provar que o relatório está certo antes de enviar

O worker soma a carteira contrato a contrato e compara com o saldo da conta contábil de empréstimos. Se a diferença não for zero, ele para com o erro `position.ledger_mismatch`, e nada chega ao bucket. Depois, o XML ainda passa por um XSD. [Relatório regulatório](docs/relatorio-regulatorio.md)

## Segurança

- **Login:** Keycloak com OpenID Connect e PKCE. O token fica só na memória da página. [ADR 0013](docs/adr/0013-login-com-keycloak-e-oidc.md)
- **Fechado por padrão:** uma rota nova já nasce exigindo token e papel. Quem decide é a API, e não a tela.
- **Menor privilégio no banco:** cada API tem o próprio login, sem permissão para alterar tabelas. No ledger, o banco nega `UPDATE` e `DELETE` em lançamentos, até para a API.
- **Dados pessoais:** o CPF sai mascarado na busca de clientes. O log registra quem consultou o quê, sem o conteúdo da busca, que poderia trazer um CPF.
- **Dependências:** imagens e Actions fixadas por hash e conferidas no CI.

## O que as auditorias acharam

Cada fase passou por uma auditoria. As quatro acharam 19 bugs, todos corrigidos, quase sempre com um teste que falhava antes da correção. Quatro exemplos:

| O que acontecia | Por que importa | Onde |
|---|---|---|
| Referências com caracteres fora do Latin-1 viravam `?` na conciliação | Um depósito podia casar com o extrato de outro e **esconder uma divergência** | [BUG-008](docs/auditoria/2026-12-19-auditoria-fase-2.md) |
| Se a fila fosse apagada e recriada, o consumidor parava sem log e com o health check verde | A conciliação ficava parada sem ninguém saber | [BUG-009](docs/auditoria/2026-12-19-auditoria-fase-2.md) |
| O sistema mascarava o CPF, mas não registrava quem consultava os dados | Sem esse rastro, não há como investigar um vazamento | [BUG-018](docs/auditoria/2026-12-29-auditoria-fase-4.md) |
| No primeiro desenho da AWS, o load balancer era público, e as senhas de login passavam por ele sem criptografia | Alguém no caminho poderia lê-las. Corrigido antes de criar qualquer recurso na conta | [Fase 4, adendo](docs/auditoria/2026-12-29-auditoria-fase-4.md) |

Relatórios completos: [fase 1](docs/auditoria/2026-12-07-auditoria-fase-1.md), [fase 2](docs/auditoria/2026-12-19-auditoria-fase-2.md), [fase 3](docs/auditoria/2026-12-23-auditoria-fase-3.md) e [fase 4](docs/auditoria/2026-12-29-auditoria-fase-4.md).

## Na AWS

O sistema foi para a AWS em 30/12/2026, numa sessão de poucas horas. O GitHub Actions criou, testou e apagou tudo, com Terraform.

![Mapa da sessão na AWS: CloudFront na frente, load balancer interno, RDS e Amazon MQ em sub-redes privadas, e ECS Fargate em sub-redes públicas](docs/architecture/aws.png)

- **Uma entrada só:** O banco e a mensageria ficam em sub-redes sem saída para a internet, e o load balancer não tem endereço público.
- **Sem chave guardada:** O GitHub Actions entra na conta por OIDC, com aprovação manual. As senhas são geradas a cada sessão.
- **Custo sob controle:** O orçamento com alertas foi o primeiro recurso criado. Uma salvaguarda apaga tudo sozinha depois de 4 horas, e um script confere cada serviço no fim. Estimativa pelos preços de tabela: US$ 0,30 por hora.
- **Ensaio antes:** O mesmo desenho roda na máquina local, com as mesmas versões do SQL Server e do RabbitMQ.

![Console da AWS: a VPC do projeto, com duas sub-redes públicas e duas privadas, e nenhuma rota das privadas para a internet](docs/aws/vpc.png)

*O console da AWS durante a sessão: duas sub-redes públicas, duas privadas e nenhuma rota das privadas para a internet.*

**O que só a conta real mostrou:** duas permissões que faltavam, apesar do ensaio e da simulação. Uma impedia criar o load balancer. A outra impedia apagar o Amazon MQ. A salvaguarda tinha a mesma falha, então ele continuaria ligado e gerando custo. As duas foram corrigidas, e a salvaguarda terminou de apagar tudo.

Por que uma sessão curta, e os limites aceitos: [ADR 0014](docs/adr/0014-deploy-curto-na-aws.md). Como preparar uma conta e repetir: [AWS](docs/aws/README.md).

## Fases

| Fase | Entrega | Status |
|---|---|---|
| 0 | Estrutura do repositório, CI, compose, ADRs iniciais | ✅ Concluída |
| 1 | Ledger: partidas dobradas, idempotência, concorrência, períodos contábeis, outbox | ✅ Concluída |
| 2 | Conciliação: RabbitMQ, outbox relay, retry, DLQ, extração para serviço próprio | ✅ Concluída |
| 3 | Crédito e relatório regulatório: Worker Service, validação, XML, upload para S3 | ✅ Concluída |
| 4 | Login, frontend e AWS: Keycloak (OIDC), OpenAPI, telas de back office em React + TypeScript e deploy curto na AWS | ✅ Concluída |
| 5 | Observabilidade: OpenTelemetry, com tracing entre a API, o relay e a conciliação | 🚧 Em construção |

## Como o projeto é desenvolvido

- **Testes primeiro:** No CI de 30/12/2026, 757 testes no backend, 172 no frontend e 48 de tela. Os de integração sobem SQL Server, RabbitMQ e S3 emulado em containers, e os de tela usam o sistema inteiro, com conferência de acessibilidade.
- **Uma branch por tarefa:** Pull request com checklist de autorrevisão, e a `main` protegida, que só aceita CI verde.
- **Decisões escritas:** Cada escolha importante tem um registro curto com o contexto, as alternativas e as consequências:

| ADR | Decisão |
|---|---|
| [0001](docs/adr/0001-monolito-modular-na-fase-1.md) | Monolito modular na fase 1 |
| [0002](docs/adr/0002-sql-server-como-banco.md) | SQL Server como banco de dados |
| [0003](docs/adr/0003-floci-como-emulador-de-aws.md) | Floci como emulador de AWS |
| [0004](docs/adr/0004-dotnet-10-lts-como-plataforma.md) | .NET 10 LTS como plataforma |
| [0005](docs/adr/0005-data-contabil-com-fechamento-mensal.md) | Data contábil informada com fechamento mensal |
| [0006](docs/adr/0006-saldo-armazenado-so-em-contas-de-cliente.md) | Saldo armazenado só nas contas de cliente |
| [0007](docs/adr/0007-idempotencia-por-chave-na-mesma-transacao.md) | Idempotência por chave, gravada na mesma transação da operação |
| [0008](docs/adr/0008-concorrencia-otimista-nas-contas-e-bloqueio-no-calendario.md) | Concorrência otimista nas contas e bloqueio no calendário contábil |
| [0009](docs/adr/0009-periodo-inicial-do-calendario-contabil.md) | Período inicial do calendário contábil |
| [0010](docs/adr/0010-mensageria-com-rabbitmq-client.md) | Mensageria com RabbitMQ.Client e entrega pelo menos uma vez |
| [0011](docs/adr/0011-extracao-da-conciliacao-para-servico-proprio.md) | Extração da conciliação para um serviço próprio |
| [0012](docs/adr/0012-integracao-credit-ledger-por-idempotencia.md) | Integração do Credit com o Ledger por chave de idempotência, sem transação compartilhada |
| [0013](docs/adr/0013-login-com-keycloak-e-oidc.md) | Login com Keycloak e OIDC, papéis nas duas APIs e token só em memória no navegador |
| [0014](docs/adr/0014-deploy-curto-na-aws.md) | Deploy curto na AWS, com serviços gerenciados, criado e apagado pelo GitHub Actions |

## O que ficou de fora

É um projeto de estudo, e alguns limites são escolhas. Os principais: o supervisor fecha um mês sozinho, sem a aprovação de uma segunda pessoa, e o RabbitMQ roda num nó só. A lista completa, com o motivo de cada um, está em [Limitações conhecidas](docs/limitacoes-conhecidas.md).

## Documentação

| Documento | O que tem |
|---|---|
| [Arquitetura](docs/arquitetura.md) | Módulos, frontend e estrutura do repositório |
| [API](docs/api.md) | Rotas, regras de negócio, códigos de erro e contrato OpenAPI |
| [Conciliação](docs/conciliacao.md) | Regras de casamento, retry e DLQ, com dois roteiros |
| [Relatório regulatório](docs/relatorio-regulatorio.md) | Validações, exemplo do XML e comparação com o Documento 3040 |
| [AWS](docs/aws/README.md) | Preparar a conta, ensaiar na máquina e fazer uma sessão |

O sistema inteiro sobe com `docker compose up`. Passo a passo em [Ambiente local](docs/ambiente-local.md).
