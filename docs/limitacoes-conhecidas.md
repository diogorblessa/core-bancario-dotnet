# Limitações conhecidas

O que o sistema não faz, ou faz com ressalvas. Os limites do ambiente na AWS estão no [ADR 0014](adr/0014-deploy-curto-na-aws.md).

## Login e acesso

### O supervisor fecha um mês sozinho

O fechamento não tem volta, e mesmo assim não pede a aprovação de uma segunda pessoa. O login de demonstração também pede só a senha, sem um segundo fator.

Os dois limites estão registrados no [ADR 0013](adr/0013-login-com-keycloak-e-oidc.md).

### Tirar o papel de um usuário não tem efeito na hora

A mudança só vale quando o token atual dele vence.

### O refresh token pode ser reutilizado

O token que renova o login no navegador serve mais de uma vez, até a sessão acabar. Ele fica só na memória da página e deixa de valer no logout.

### As APIs não limitam o número de requisições

Quem tem um token válido pode chamá-las quantas vezes quiser. A rota mais cara é a lista de relatórios, que faz uma chamada ao S3 por arquivo.

## Contabilidade e crédito

### O saldo de uma data passada pode aparecer negativo

A conta de um cliente não pode ficar negativa, mas essa regra olha só o saldo atual. Por exemplo:

1. O cliente deposita R$ 100,00 hoje.
2. Depois, saca R$ 100,00 com data de dez dias atrás. O saque é aceito, porque o saldo atual fica em zero.
3. Quem consulta o saldo de uma data entre as duas vê R$ 100,00 negativos.

Evitar isso exigiria recalcular o histórico, com bloqueio, a cada lançamento com data passada.

### Estornar um empréstimo trava o relatório

O ledger aceita o estorno de uma concessão ou de um pagamento, mas o módulo de crédito não fica sabendo e não tem uma função de ajuste. A partir do mês do estorno, a carteira não fecha com a conta contábil `1.6.1`.

Todo relatório desse mês em diante é recusado com `position.ledger_mismatch`. O worker tenta de novo a cada dia e registra o erro.

- **Na demonstração:** para recomeçar, apague os dados com `docker compose down -v`.
- **Em produção:** o estorno passaria pelo próprio módulo de crédito ([ADR 0012](adr/0012-integracao-credit-ledger-por-idempotencia.md)).

### A tela pode errar os centavos de valores enormes

Acontece a partir de uns R$ 70 trilhões, porque o navegador guarda números com cerca de 15 algarismos. O banco e a API continuam exatos, inclusive na diferença da conciliação.

Corrigir exigiria que as duas APIs enviassem os valores como texto.

## Mensageria

### Duas instâncias da API publicariam os mesmos eventos

Cada instância tem o próprio relay, o serviço que publica os eventos. A conciliação descarta as cópias, então o resultado continua certo, mas o tráfego dobra.

### O RabbitMQ roda num nó só

As filas são do tipo `classic`, sem réplica, e os dois serviços usam o mesmo usuário.

O [ADR 0010](adr/0010-mensageria-com-rabbitmq-client.md) explica os dois pontos e o que mudaria em produção.

## Dívidas técnicas em aberto

As auditorias registraram 25 dívidas técnicas. Três continuam abertas:

| Dívida | O que falta | Situação |
|---|---|---|
| DEBT-008 | Esperar um pouco entre as tentativas quando duas operações disputam a mesma conta. Hoje a repetição é imediata, e a API pode responder `409` mesmo com saldo disponível | Mantida por decisão ([ADR 0008](adr/0008-concorrencia-otimista-nas-contas-e-bloqueio-no-calendario.md)) |
| DEBT-018 | Tirar a senha do broker do estado do Terraform. As outras dez já saíram, e a do broker muda a cada sessão na AWS | Resolvida em parte |
| DEBT-021 | Impedir que o refresh token seja reutilizado | Aceita |

O histórico das outras está nas auditorias da [fase 1](auditoria/2026-12-07-auditoria-fase-1.md), da [fase 2](auditoria/2026-12-19-auditoria-fase-2.md), da [fase 3](auditoria/2026-12-23-auditoria-fase-3.md) e da [fase 4](auditoria/2026-12-29-auditoria-fase-4.md).
