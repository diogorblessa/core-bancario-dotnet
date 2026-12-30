# 0008 — Concorrência otimista nas contas e bloqueio no calendário contábil

- **Status:** Aceito
- **Data:** 2026-12-07

## Contexto

Duas regras do ledger dependem de dados que outra requisição pode mudar ao mesmo tempo:

- **Saldo:** um saque só pode ser feito se a conta tiver saldo. Dois saques simultâneos leem o mesmo saldo. Sem controle, os dois passam e a conta fica negativa.
- **Período fechado:** um lançamento não pode cair num período fechado ([ADR 0005](0005-data-contabil-com-fechamento-mensal.md)). O lançamento lê o calendário e só grava depois. Se o período for fechado entre a leitura e a gravação, o lançamento entra num mês já fechado. Um teste de integração reproduziu esse caso.

Os dois dados têm usos diferentes. O saldo é um por conta e muda a cada lançamento nela. O calendário é uma linha só, lida por todo lançamento e gravada uma vez por mês.

## Decisão

**As contas de cliente usam concorrência otimista; o calendário contábil usa bloqueio na leitura.**

- **Conta:** coluna `rowversion`. O `UPDATE` do saldo confere a versão que foi lida. Se outra transação gravou antes:
  - nenhuma linha é alterada, e o EF lança `DbUpdateConcurrencyException`, que vira `ConcurrencyConflictException`;
  - o `IdempotentExecutor` repete a operação num escopo novo, relendo o saldo;
  - depois de 3 tentativas, a resposta é `409 concurrency.conflict`.
- **Calendário:** o lançamento lê a linha com `HOLDLOCK` (bloqueio compartilhado até o commit). O fechamento lê com `UPDLOCK, HOLDLOCK`. Com isso:
  - lançamentos não bloqueiam uns aos outros, porque bloqueios compartilhados são compatíveis;
  - o fechamento espera os lançamentos que já leram o calendário terminarem, e só então grava. Os lançamentos que chegam depois esperam o fechamento e, se a data cair no período fechado, recebem `422 entry.booking_date_in_closed_period`;
  - dois fechamentos entram em fila: o segundo encontra o período fechado (`422 period.already_closed`).

Os bloqueios duram até o commit porque o `IdempotentExecutor` abre uma transação em toda escrita ([ADR 0007](0007-idempotencia-por-chave-na-mesma-transacao.md)).

## Alternativas consideradas

- **Bloqueio pessimista também na conta (`UPDLOCK` na leitura do saldo):** saques na mesma conta entrariam em fila e o 409 sumiria. Foi recusado por dois motivos:
  - toda leitura de conta que antecede uma gravação precisaria lembrar da dica de bloqueio, enquanto o `rowversion` é conferido pelo EF em todo `UPDATE`, por qualquer caminho de código;
  - o caso comum, requisições em contas diferentes, já não espera nada com a concorrência otimista. O caso raro, uma rajada na mesma conta, devolve 409, que o cliente reenvia com a mesma `Idempotency-Key`.
- **`rowversion` no calendário:** o EF só confere a versão de uma linha que ele atualiza. O lançamento não grava o calendário, então precisaria passar a gravar a linha toda vez para que a versão fosse conferida. Todos os lançamentos do banco disputariam uma única linha: um gargalo global, com 409 em massa sob carga.
- **Só `HOLDLOCK` também no fechamento:** dois fechamentos simultâneos seguram, cada um, um bloqueio compartilhado e esperam o outro soltar o seu para gravar. É um deadlock (erro 1205), que vira `500`. O teste `ParallelCloseSamePeriod_SecondWaitsAndFindsItClosed` falha com esse deadlock se o fechamento usar só `HOLDLOCK`.
- **Isolamento `SERIALIZABLE` na transação inteira:** resolveria o calendário, mas aplicaria bloqueios de intervalo a todas as leituras da operação (contas, chave de idempotência), com mais espera e mais deadlocks em leituras que não precisam disso. A dica na leitura do calendário limita o efeito a uma linha.
- **`sp_getapplock` com o nome do calendário, compartilhado no lançamento e exclusivo no fechamento:** funcionaria igual, mas seria um mecanismo paralelo à linha que já existe. A dica na própria leitura deixa a regra junto do dado.

## Consequências

- O saldo nunca fica negativo, mesmo em rajadas. Vinte saques de 10,00 sobre 100,00 em paralelo terminam com saldo = 100 − 10 × sucessos, nunca abaixo de zero.
- O número de sucessos não é garantido. Um saque que perde a disputa 3 vezes recebe 409 mesmo com saldo disponível, e o cliente deve reenviá-lo com a mesma chave.
- Depósitos em contas diferentes não disputam nada. A conta de liquidação não guarda saldo ([ADR 0006](0006-saldo-armazenado-so-em-contas-de-cliente.md)) e não é atualizada pelos lançamentos. Um teste com 20 depósitos paralelos em 20 clientes cobre isso.
- Nenhum lançamento é gravado num período fechado. O fechamento espera os lançamentos em andamento (milissegundos) e, enquanto espera, os lançamentos novos esperam por ele.
- As dicas de bloqueio são do SQL Server. No PostgreSQL, os equivalentes seriam `SELECT ... FOR SHARE` e `SELECT ... FOR UPDATE`.
- O banco roda com `READ_COMMITTED_SNAPSHOT` ligado. Com essa opção, leituras sem dica não esperam por bloqueios: leem a última versão confirmada da linha.
  - **Quem liga:** o script de inicialização (`db/init/init.sql`), que cria a database nos testes e no compose. Até a fase 3 o banco era criado pelo migrator, e o EF Core liga a mesma opção quando ele mesmo cria o banco (fora do Azure SQL).
  - **O que depende dela:** nenhuma garantia desta decisão. A `rowversion` é conferida no `UPDATE`, e as dicas `HOLDLOCK` e `UPDLOCK` pedem bloqueio explicitamente mesmo com o snapshot ligado. Num banco com a opção desligada, muda quanto as leituras esperam, não o resultado.
- As dicas só seguram o bloqueio até o commit dentro de uma transação. Um caminho de escrita novo que não passe pelo `IdempotentExecutor` precisa abrir a sua.
- O deadlock (1205) continua sem repetição automática ([ADR 0007](0007-idempotencia-por-chave-na-mesma-transacao.md)). Os testes paralelos não mostraram nenhum. Se aparecer, o caminho é mapear o 1205 para `ConcurrencyConflictException` e deixar o retry repetir.
