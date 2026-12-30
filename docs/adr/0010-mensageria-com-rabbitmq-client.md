# 0010 — Mensageria com RabbitMQ.Client e entrega pelo menos uma vez

- **Status:** Aceito
- **Data:** 2026-12-09

## Contexto

Na fase 2, a conciliação passa a receber os lançamentos do ledger por mensagens no RabbitMQ. Isso vale mesmo enquanto ela roda no mesmo processo, para que a extração para um serviço próprio mude só a configuração.

Desde a fase 1, o ledger grava o evento `JournalEntryPosted` na tabela `ledger.OutboxMessages`, na mesma transação do lançamento. Falta levar esse evento até o broker.

Gravar no banco e publicar no broker são operações em dois sistemas sem transação comum:

- publicar antes do commit e o commit falhar gera evento de um lançamento que não existe;
- publicar depois do commit e o processo cair no meio deixa o lançamento sem evento.

Num ledger, os dois casos viram diferença na conciliação. A decisão precisa dizer como o evento sai do banco, que garantia de entrega o consumidor pode esperar e o que acontece quando o broker está fora do ar.

Este ADR cobre o lado de quem publica, o consumo idempotente da conciliação e o tratamento das falhas no consumo (retry e dead-letter).

## Decisão

**Um relay lê o outbox e publica no RabbitMQ com publisher confirms, usando o `RabbitMQ.Client` 7 diretamente. A entrega é pelo menos uma vez, e o consumidor descarta duplicatas pelo `MessageId`.**

### Publicação

- **Relay:** `OutboxRelay`, um `BackgroundService` no processo da API. A cada 1 s, lê até 100 mensagens com `ProcessedAt IS NULL`, em ordem de `Sequence`, e publica uma por vez.
- **Sem marca d'água:** o `IDENTITY` é atribuído no `INSERT`, antes do commit. Uma transação lenta pode fazer commit com uma sequência menor que a de uma mensagem já publicada. Ler "tudo o que está pendente" não pula ninguém.
- **Topologia:** exchange `ledger.events`, do tipo `topic` e durável, com routing key `journal-entry.posted`. O relay declara só a exchange. Cada consumidor declara e liga a sua fila.
- **Mensagem:** `MessageId` = `Id` do outbox (o mesmo em toda republicação), `Type` = `ledger.journal_entry_posted.v1`, `ContentType` = `application/json` e `DeliveryMode` = persistente.
- **Confirmação antes de marcar:** o canal usa publisher confirms. `ProcessedAt` só é gravado depois do `basic.ack` do broker.
- **`mandatory: true`:** mensagem sem fila de destino volta para o relay (`basic.return`) e conta como falha. Ela não é descartada.
- **Falha:** na primeira mensagem que falha, o relay:
  1. registra `Attempts` e `LastError` (até 2.000 caracteres) nela;
  2. para o lote e salva o que já foi confirmado;
  3. descarta a conexão. O próximo ciclo reconecta.

  Nenhuma exceção sai do ciclo, porque uma exceção que escapa de um `BackgroundService` derruba o host.
- **A API não depende do broker:** no compose, a `api` não tem `depends_on` do `rabbitmq`, e o `/health/ready` não verifica o broker. Com o RabbitMQ fora, os lançamentos continuam e o outbox acumula.

### Consumo (2026-12-18)

**O consumidor confirma (`ack`) só depois do commit, e um inbox com chave primária no `MessageId` torna a segunda cópia de uma mensagem inofensiva.**

- **Consumidor:** `JournalEntryPostedConsumer`, um `BackgroundService` com `autoAck: false` e prefetch 10 (`BasicQos`). Ele declara a exchange, a fila durável `reconciliation.journal-entries` e o binding pela routing key. Se o broker estiver fora na subida, tenta de novo a cada 5 s.
- **Reconexão num laço só** (desde a auditoria da fase 2, 2026-12-19): a recuperação automática do cliente fica desligada. Qualquer conexão, canal ou assinatura perdida encerra o ciclo, e o mesmo laço de 5 s conecta, declara a fila e assina de novo.
  - A recuperação do cliente cobria só a conexão caída, não a assinatura que o broker cancela quando a fila é apagada, e o consumidor parava em silêncio.
- **Inbox na mesma transação:** cada mensagem abre um escopo e uma transação. A linha de `reconciliation.ProcessedMessages` é inserida primeiro, num comando próprio, e o efeito (o `LedgerItem`) vem depois. Todo evento consumido é registrado, inclusive os ignorados, como as transferências, que não passam pela conta de liquidação.
- **A chave primária é a única checagem:** não há `SELECT` antes. Uma cópia repetida viola `PK_ProcessedMessages` (erro 2627), a transação volta e o consumidor confirma a mensagem. Duas cópias simultâneas se resolvem no banco: a segunda espera a trava da chave e falha nela.
- **Falha no processamento:** ver "Retry e dead-letter".
- **Retenção:** `ProcessedMessagesCleanup` apaga as linhas com mais de 30 dias, em lotes de 1.000, na subida e depois a cada hora. Usa o índice em `ProcessedAt`, no mesmo formato da limpeza da idempotência (ADR 0007).

### Retry e dead-letter (2026-12-18)

**O consumidor classifica cada falha. Só a transitória é tentada de novo, depois de 5 s numa fila de espera, até 3 tentativas no total; o resto vai para uma fila de mensagens mortas (DLQ), que é operada por pessoas.**

#### Filas

- **`reconciliation.journal-entries.retry`** é a fila de espera e não tem consumidor. Quando o prazo vence, o broker devolve a mensagem à fila principal. Os argumentos são `x-message-ttl` de 5.000 ms, `x-dead-letter-exchange` `""` (a exchange padrão) e `x-dead-letter-routing-key` igual à fila principal.
- **`reconciliation.journal-entries.dlq`** é uma fila durável comum.
- **A fila principal** não mudou de argumentos, então quem já a tinha declarado não recebe `PRECONDITION_FAILED`.

#### Classificação das falhas

- **Venenosa:** vai para a DLQ na hora, sem chamar o processador. São os casos de `MessageId` que não é um `Guid`, `Type` diferente de `ledger.journal_entry_posted.v1`, corpo que não desserializa ou evento incompleto.
  - Desde a auditoria da fase 2, a desserialização exige os campos obrigatórios do contrato e recusa `null` onde ele não cabe. O consumidor também confere o conteúdo: `JournalEntryId` vazio, sem linhas, lado diferente de `Debit`/`Credit` ou valor menor ou igual a zero.
  - Antes, `{}` virava um evento com `bookingDate` `0001-01-01` e caía como falha transitória.
- **Permanente** (`ReconciliationException`, uma regra de negócio): DLQ na hora. Um estorno antigo, gravado sem referência externa, cai aqui.
- **Transitória** (qualquer outra exceção, como o banco fora do ar): fila de retry enquanto `x-retry-count + 1 < 3`, e DLQ na terceira falha.

#### Contagem e republicação

- **Contagem própria:** o header `x-retry-count` conta os retries já feitos. O `x-death` do broker não serve de contador, porque o broker o ignora numa mensagem republicada por cliente, e ele recomeçaria a cada volta. Ele fica como histórico.
- **Republicar antes do ack:** o consumidor publica uma cópia pela exchange padrão, com publisher confirm, e só depois confirma a original.
  - **O que a cópia leva:** o mesmo corpo, `MessageId`, `Type` e headers, com `x-retry-count` atualizado e, na DLQ, `x-last-error` com até 500 caracteres.
  - **Se a cópia não sair,** a original volta para a fila (`nack` com `requeue`).
  - **Se o processo cair** entre o confirm da cópia e o ack da original, ficam duas cópias com o mesmo `MessageId`, e o inbox absorve a segunda.

#### Reprocessar a DLQ

Depois de corrigir a causa, as mensagens são movidas para a fila principal pelo painel ("Move messages", plugin `rabbitmq_shovel_management`). O inbox torna isso seguro, e as venenosas voltam para a DLQ. Uma mensagem movida mantém o `x-retry-count`, então tem uma tentativa só antes de voltar.

## Alternativas consideradas

- **Publicar direto no handler, sem outbox:** é a escrita dupla descrita no contexto. Também faria cada requisição depender do broker.
- **MassTransit (ou outra abstração):** traz outbox, retry e topologia prontos. Foi recusado por dois motivos:
  - a partir da versão 9, a licença é comercial;
  - ele esconde justamente o que este projeto quer mostrar e defender: confirms, ack, argumentos de fila e dead-letter. O cliente oficial deixa cada peça explícita no código.
- **CDC (Debezium, ou o CDC do próprio SQL Server):** lê o log de transações, com latência menor e sem polling. Exige mais infraestrutura (conectores, e no caso do Debezium, Kafka Connect) para um volume que um polling de 1 s atende.
- **Marca d'água por `Sequence` ou por `OccurredAt`:** consultas menores, mas pularia mensagens que fazem commit fora de ordem, o problema descrito na decisão.
- **`mandatory: false`:** o outbox nunca trava, mas uma mensagem sem fila é confirmada e descartada pelo broker. Um consumidor que ainda não existe ou um binding com erro de digitação perderiam eventos sem nenhum sinal.
- **Alternate exchange:** as mensagens sem rota iriam para uma fila de sobra, sem travar o relay. É mais topologia para operar e, mais tarde, mensagens para redistribuir. Faz sentido se houver vários consumidores com ciclos de vida independentes.
- **`autoAck` ou ack antes do commit:** a mensagem sai do broker antes de o efeito estar salvo. Uma queda nesse intervalo perde o evento sem nenhum sinal. Com o ack depois do commit, a mesma queda gera uma reentrega, que o inbox absorve.
- **Consultar o inbox antes de processar:** duas cópias simultâneas passariam as duas pela consulta. Só a restrição do banco é atômica.
- **Deduplicar pela chave do `LedgerItem` (`JournalEntryId`):** funcionaria para esse efeito, mas não registra os eventos ignorados, e cada efeito novo precisaria da sua própria regra. O inbox é uma regra só, por mensagem.
- **`nack` com `requeue` em toda falha:** a mensagem volta à frente da fila e é reentregue na hora. Uma falha que persiste vira um laço quente, que gasta CPU, enche o log e ocupa as vagas do prefetch.
- **`nack` sem `requeue` com DLX na fila principal:** o broker levaria a mensagem à DLQ sozinho, mas não permite mudar os headers, então não haveria `x-retry-count` nem `x-last-error`. E acrescentar argumentos a uma fila que já existe dá `PRECONDITION_FAILED`.
- **Esperar no consumidor (`Task.Delay`) antes de tentar de novo:** segura uma vaga do prefetch e a mensagem na memória durante a espera, e perde a contagem se o processo cair.
- **Plugin `delayed-message-exchange` ou várias filas de espera (5 s, 30 s, 5 min):** atraso por mensagem ou backoff exponencial. O plugin é mais uma peça para instalar no broker, e o backoff é mais topologia. Uma espera fixa de 5 s cobre as falhas transitórias deste volume.
- **Policies no broker em vez de argumentos na declaração:** mudam TTL e DLX sem redeploy, mas tiram a topologia do código. Entram na lista do que mudaria em produção.
- **Travar as linhas lidas (`UPDLOCK, READPAST`) ou eleger um relay só:** evitaria publicação duplicada com várias instâncias da API. Hoje há uma instância, e o consumidor já precisa tratar duplicatas de qualquer forma.

## Consequências

- Nenhum lançamento fica sem evento e nenhum evento sai sem lançamento. O preço é a duplicata: se o processo cair entre o confirm e a gravação de `ProcessedAt`, a mensagem sai de novo. Todo consumidor precisa ser idempotente pelo `MessageId`.
- O evento chega com até cerca de 1 s de atraso. Publicar uma mensagem por vez, esperando cada confirm, limita a vazão a centenas de mensagens por segundo. Se isso virar gargalo, o próximo passo é confirmar em lote.
- A ordem por `Sequence` vale dentro de um relay, mas não entre transações concorrentes nem entre instâncias. Por isso o evento é autocontido: o estorno carrega a referência externa do original.
- Uma mensagem que não pode ser publicada bloqueia as seguintes. O bloqueio aparece em `Attempts`, em `LastError` e num log `Warning` por ciclo. A fila de um consumidor precisa existir antes do primeiro evento. Até isso acontecer, o outbox acumula.
- Duas instâncias da API publicariam as mesmas mensagens em duplicidade. O consumidor absorve, mas o tráfego dobra.
- O relay consulta o banco a cada segundo. Para essa consulta não encher o log, o log de comandos do EF Core (`Microsoft.EntityFrameworkCore.Database.Command`) passou a `Warning` na API. Comandos que falham continuam no log.
- As linhas já processadas do outbox não são apagadas. Uma limpeza por idade entra quando o volume pedir.
- Uma cópia que chegue mais de 30 dias depois da original seria processada de novo. O relay e o broker reentregam em segundos ou minutos, então a janela cobre qualquer reentrega real.
- Uma falha transitória que dura mais que as 3 tentativas (cerca de 10 s mais o tempo de cada tentativa) leva a mensagem para a DLQ. Ela não se perde, mas exige alguém para reprocessar. Cada mensagem na DLQ gera um log `Error`.
- O plugin de shovel, usado para mover mensagens da DLQ, não vem ativo na imagem do compose. Ele é ativado à mão no container (`rabbitmq-plugins enable rabbitmq_shovel rabbitmq_shovel_management`).
- A conciliação lê o mesmo `CoreBanking` do ledger, no schema `reconciliation`, com migrations e migrator próprios. A connection string já é dela (`ConnectionStrings:Reconciliation`), então a separação dos bancos muda só a configuração.
  - Na extração para serviço próprio, a conciliação passou a ter a database `CoreBankingReconciliation` ([ADR 0011](0011-extracao-da-conciliacao-para-servico-proprio.md)).

## O que mudaria em produção (2026-12-19)

O compose roda um nó só, com um usuário e a topologia declarada pelo código. Em produção, mudaria:

- **Quorum queues num cluster de 3 nós:** as filas `classic` vivem num nó só. A quorum queue é replicada por Raft e só confirma a mensagem depois que a maioria dos nós a gravou.
  - **Troca:** é na declaração (`x-queue-type: quorum`), e uma fila existente não muda de tipo: é preciso criar outra e migrar.
  - **Segunda proteção contra mensagem venenosa:** o `x-delivery-limit` da quorum queue também manda para a DLQ uma mensagem que volta à fila vezes demais.
- **Policies em vez de argumentos:** TTL, DLX e tipo de fila definidos por policies, aplicadas pelo padrão do nome da fila. Mudam sem redeclarar a fila e sem `PRECONDITION_FAILED`.
  - A topologia vai para o repositório como o JSON de `rabbitmqctl export_definitions`, carregado na subida com `load_definitions`. Vão só exchanges, filas, bindings e policies: a seção de usuários traz o hash das senhas.
- **Segurança:** TLS (`amqps://`, porta 5671). Um usuário por serviço, com permissão mínima no vhost: o ledger só publica em `ledger.events`, a conciliação só lê e escreve nas próprias filas. Senhas no AWS Secrets Manager, e o painel fora da internet.
- **Monitoramento:** plugin `rabbitmq_prometheus` com Grafana. As primeiras métricas são a profundidade de cada fila, as mensagens sem ack, a taxa de publish contra a de ack e os consumidores conectados.
  - Os alarmes de memória e de disco bloqueiam todos os produtores: o relay para e o outbox acumula. O limite de disco padrão (50 MB livres) é baixo demais para produção.
- **Alertas:** DLQ com qualquer mensagem, fila crescendo sem parar, fila sem consumidor e alarme de memória ou disco ativo.
- **Plugin de shovel na imagem:** ativado no build ou na configuração do broker, não à mão no container.
- **Broker gerenciado:** Amazon MQ for RabbitMQ (ou CloudAMQP) entrega o cluster, as atualizações e os backups. Em troca, alguns plugins e ajustes finos ficam fora do alcance.
