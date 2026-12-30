# 0007 — Idempotência por chave, gravada na mesma transação da operação

- **Status:** Aceito
- **Data:** 2026-11-30

## Contexto

Um cliente que envia um depósito e não recebe resposta (timeout, queda de rede) não sabe se o depósito foi feito. Se ele reenviar e a API executar de novo, o dinheiro é lançado duas vezes. Num ledger, isso é um erro contábil, não um detalhe de interface.

O padrão do mercado (Stripe, APIs de pagamento, rascunho do IETF `Idempotency-Key`) é o cliente mandar uma chave única por operação. A API guarda a resposta associada à chave e, se a mesma chave voltar, devolve a resposta guardada em vez de executar de novo.

Três situações precisam de resposta clara:

- a mesma chave chega com o **mesmo** pedido: é um reenvio;
- a mesma chave chega com **outro** pedido: é um erro do cliente;
- duas cópias do mesmo pedido chegam **ao mesmo tempo**: só uma pode executar.

## Decisão

**Todo `POST` exige o header `Idempotency-Key`, e o registro da chave é gravado no SQL Server, na mesma transação da operação.**

- O filtro `IdempotencyFilter` recusa pedido sem chave (`400 idempotency.key_required`) e calcula o SHA-256 de `"{método} {caminho em minúsculas}\n{corpo}"`.
- Cada tentativa do `IdempotentExecutor`, num escopo de DI novo e numa transação explícita:
  1. trava a chave com `sp_getapplock` (vale até o commit ou o rollback). Cópias simultâneas esperam aqui, uma de cada vez;
  2. procura a chave. Se existe com o mesmo hash, devolve o status e o corpo gravados, com `Idempotent-Replayed: true`. Com outro hash, `422 idempotency.key_reuse_mismatch`;
  3. executa a operação, grava o registro com a resposta e faz o commit.
- O `IdempotentExecutor` fica no módulo Ledger (`Ledger.Infrastructure`) e recebe a chave e o hash. O host HTTP só lê o header e escreve a resposta (`HandlerRunner`).
- Chamadas de outros módulos dentro do processo usam o mesmo caminho, pelo `ILedgerPostingService` ([auditoria da fase 1](../auditoria/2026-12-07-auditoria-fase-1.md), DEBT-001). Nelas não há corpo HTTP: o hash é o do pedido serializado, com os valores em 2 casas decimais. Assim, um reenvio com o valor relido do banco (`100.00` em vez de `100`) é replay.
- Só respostas 2xx são gravadas. Um pedido que falhou com 422 pode ser corrigido e reenviado com a mesma chave.
- A chave diferencia maiúsculas de minúsculas. A coluna `Key` usa a collation binária `Latin1_General_100_BIN2`, a mesma regra de comparação da trava `sp_getapplock`.
  - A collation padrão do banco ignora a caixa. Com ela, `Key-A` encontraria o registro gravado para `key-a` e seria respondida como reenvio, sem executar ([auditoria da fase 1](../auditoria/2026-12-07-auditoria-fase-1.md), BUG-004).
- A chave é a chave primária da tabela `IdempotencyRecords`. Se, apesar da trava, um registro com a mesma chave for gravado antes, a violação da chave primária desfaz a transação inteira, lançamento incluído, e a próxima tentativa devolve a resposta gravada.

## Alternativas consideradas

- **Redis como armazenamento das chaves:** é rápido e tem expiração automática (TTL). Mas o registro da chave ficaria fora da transação do lançamento, o que abre duas janelas:
  - o lançamento é gravado e o processo cai antes de gravar a chave no Redis: o reenvio lança de novo;
  - a chave é gravada antes e o lançamento falha: o reenvio é bloqueado sem que nada tenha acontecido.

  Fechar essas janelas exige coordenar dois sistemas (estado "em andamento", expiração, reconciliação), e o banco já precisa ser consultado em toda escrita. Redis faz sentido como cache de leitura ou para limitar taxa de requisições, não como fonte da verdade de uma operação financeira.
- **Sem trava, só a chave primária:** é suficiente para não lançar duas vezes. Mas a cópia que espera é afetada pelos efeitos da primeira antes de chegar à gravação da chave (cliente já cadastrado, conta já encerrada) e devolve 422 para uma operação que deu certo. A trava no início faz toda cópia receber a mesma resposta.
- **Registro "em andamento" gravado antes da operação:** daria o mesmo efeito da trava, mas exige um estado intermediário no registro e um segundo `UPDATE` com a resposta. A trava por nome (`sp_getapplock`) não muda o modelo.
- **Responder `409` para uma cópia que chega enquanto a primeira executa** (como sugere o rascunho do IETF): obriga o cliente a tentar de novo. Esperar e devolver a resposta é mais simples para quem chama, e as operações deste ledger duram milissegundos.
- **Hash do pedido já interpretado (JSON normalizado) em vez do corpo bruto:** toleraria diferenças de espaços e ordem de campos, mas depende de como cada endpoint lê o corpo. O corpo bruto é a regra mais simples de explicar: o reenvio deve ser idêntico.
- **Gravar também as respostas de erro:** um 422 por saldo insuficiente ficaria "congelado" na chave, e o cliente precisaria de outra chave depois de depositar. Gravar só 2xx deixa o reenvio útil.

## Consequências

- Uma operação e o registro da sua chave são gravados juntos ou nenhum dos dois é. Não há janela em que o lançamento existe sem a chave, nem o contrário.
- Cópias simultâneas recebem a mesma resposta e só uma executa. Os testes cobrem depósito, cadastro de cliente e encerramento de conta em paralelo.
- A transação agora cobre a busca da chave, a operação e a gravação do registro, então os bloqueios duram mais do que um único `SaveChanges`. Deadlocks (erro 1205) não são repetidos automaticamente e viram `500`. Os testes de concorrência não mostraram nenhum ([ADR 0008](0008-concorrencia-otimista-nas-contas-e-bloqueio-no-calendario.md)).
- A trava depende do SQL Server (`sp_getapplock`). Trocar de banco exigiria outro mecanismo, por exemplo `pg_advisory_xact_lock` no PostgreSQL.
- Um registro de chave HTTP só vale enquanto está dentro da retenção (seção abaixo). Depois disso, a mesma chave executa a operação de novo.
- A chave é global, não por cliente. *Atualizado em 2026-12-24, na fase 4:* a API agora exige login ([ADR 0013](0013-login-com-keycloak-e-oidc.md)), e só um cliente de máquina grava lançamentos. Quando houver um segundo, a chave deve ser combinada com o cliente autenticado (`azp`).

## Retenção

*Acrescentado em 2026-12-17, na fase 2 ([auditoria da fase 1](../auditoria/2026-12-07-auditoria-fase-1.md), DEBT-006).*

**Um registro de idempotência é guardado por 7 dias.** Uma chave reenviada depois disso executa a operação de novo.

- A chave protege contra o reenvio do cliente depois de um timeout ou de uma queda de rede, o que acontece em segundos ou horas. Sete dias cobrem com folga um cliente que só tenta de novo no dia seguinte ou depois de um fim de semana.
- O serviço `IdempotencyCleanup` (um `BackgroundService` do módulo Ledger) roda na subida da API e depois a cada hora. Ele apaga em lotes de 1.000 (`DELETE TOP (1000)`) os registros com `CreatedAt` anterior a "agora menos 7 dias", até não sobrar nenhum. Lotes pequenos não seguram bloqueios sobre uma parte grande da tabela.
- O índice `IX_IdempotencyRecords_CreatedAt` faz a limpeza buscar só os registros vencidos, sem varrer a tabela.
- Uma falha na limpeza vai para o log e não derruba a API. A próxima rodada tenta de novo.
- Com mais de uma instância da API, cada uma roda a sua limpeza. Dois `DELETE` sobre as mesmas linhas não causam erro: o segundo apaga zero linhas.
- O registro não guarda dado contábil. O lançamento e o evento do outbox continuam no banco depois que a chave é apagada.

## Chaves de outros módulos

*Acrescentado em 2026-12-22, na fase 3.*

**As chaves que chegam por `ILedgerPostingService` são gravadas com o prefixo `module:` e não expiram.** As regras de 7 dias da seção anterior valem só para as chaves HTTP.

- **Por que não expiram:** um módulo pode reenviar um lançamento cuja resposta se perdeu depois de dias parado. Se o registro já tivesse sido apagado, o reenvio lançaria de novo. O `IdempotencyCleanup` ignora as chaves com o prefixo.
- **Por que o prefixo:** as chaves HTTP e as dos módulos ficam na mesma tabela. Sem separação, um cliente HTTP que usasse antes a chave de um pagamento faria o ledger recusar esse pagamento com `idempotency.key_reuse_mismatch`. O `IdempotencyFilter` recusa o prefixo (`400 idempotency.invalid_key`).
- **Custo:** um registro permanente por lançamento de módulo, e 7 dos 100 caracteres da chave. A limpeza também relê, a cada rodada, os registros de módulo com mais de 7 dias. Se esse volume pesar, um índice filtrado resolve.
- **Alternativas:**
  - desistir do reenvio antes de 7 dias criaria um estado de ajuste manual;
  - procurar o lançamento pela referência externa antes de reenviar seria um segundo mecanismo, sem a garantia da trava e da chave primária;
  - uma coluna de origem na chave primária teria o mesmo efeito do prefixo, com uma migration a mais.

## Exceção: upload do extrato

*Acrescentado em 2026-12-18, na fase 2.*

**O `POST /statements` da conciliação não exige `Idempotency-Key`.**

- A chave protege operações que somam: um depósito reenviado sem chave lança o dinheiro duas vezes. O extrato é gravado por data, e um novo envio da mesma data substitui o anterior. Reenviar o mesmo arquivo deixa o banco no mesmo estado, então o reenvio já é inofensivo.
- A troca (apagar as linhas antigas e gravar as novas) acontece numa transação só. Um envio que falha no meio mantém o extrato anterior.
- Uma chave aqui exigiria guardar o hash de um arquivo de até 5 MB e recusar o envio corrigido de um extrato com a mesma chave, sem proteger nada a mais.
