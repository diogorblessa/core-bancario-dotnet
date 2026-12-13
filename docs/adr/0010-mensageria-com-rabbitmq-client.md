# 0010 — Mensageria com RabbitMQ.Client e entrega pelo menos uma vez

- **Status:** Aceito
- **Data:** 2026-12-09

## Contexto

Na fase 2, a conciliação passa a receber os lançamentos do ledger por mensagens no RabbitMQ, mesmo enquanto roda no mesmo processo, para que a extração para um serviço próprio mude só a configuração. Desde a fase 1, o ledger grava o evento `JournalEntryPosted` na tabela `ledger.OutboxMessages`, na mesma transação do lançamento. Falta levar esse evento até o broker.

Gravar no banco e publicar no broker são operações em dois sistemas sem transação comum:

- publicar antes do commit e o commit falhar gera evento de um lançamento que não existe;
- publicar depois do commit e o processo cair no meio deixa o lançamento sem evento.

Num ledger, os dois casos viram diferença na conciliação. A decisão precisa dizer como o evento sai do banco, que garantia de entrega o consumidor pode esperar e o que acontece quando o broker está fora do ar.

Este ADR cobre o lado de quem publica. O lado de quem consome (inbox, retry e dead-letter) entra aqui quando o consumidor for construído.

## Decisão

**Um relay lê o outbox e publica no RabbitMQ com publisher confirms, usando o `RabbitMQ.Client` 7 diretamente. A entrega é pelo menos uma vez, e o consumidor descarta duplicatas pelo `MessageId`.**

- **Relay:** `OutboxRelay`, um `BackgroundService` no processo da API. A cada 1 s, lê até 100 mensagens com `ProcessedAt IS NULL`, em ordem de `Sequence`, e publica uma por vez. Não há marca d'água: o `IDENTITY` é atribuído no `INSERT`, antes do commit, então uma transação lenta pode fazer commit com uma sequência menor que a de uma mensagem já publicada. Ler "tudo o que está pendente" não pula ninguém.
- **Topologia:** exchange `ledger.events`, do tipo `topic` e durável, com routing key `journal-entry.posted`. O relay declara só a exchange. Cada consumidor declara e liga a sua fila.
- **Mensagem:** `MessageId` = `Id` do outbox (o mesmo em toda republicação), `Type` = `ledger.journal_entry_posted.v1`, `ContentType` = `application/json` e `DeliveryMode` = persistente.
- **Confirmação antes de marcar:** o canal usa publisher confirms. `ProcessedAt` só é gravado depois do `basic.ack` do broker.
- **`mandatory: true`:** mensagem sem fila de destino volta para o relay (`basic.return`) e conta como falha. Ela não é descartada.
- **Falha:** na primeira mensagem que falha, o relay registra `Attempts` e `LastError` (até 2.000 caracteres) nela, para o lote, salva o que já foi confirmado e descarta a conexão. O próximo ciclo reconecta. Nenhuma exceção sai do ciclo, porque uma exceção que escapa de um `BackgroundService` derruba o host.
- **A API não depende do broker:** no compose, a `api` não tem `depends_on` do `rabbitmq`, e o `/health/ready` não verifica o broker. Com o RabbitMQ fora, os lançamentos continuam e o outbox acumula.

## Alternativas consideradas

- **Publicar direto no handler, sem outbox:** é a escrita dupla descrita no contexto. Também faria cada requisição depender do broker.
- **MassTransit (ou outra abstração):** traz outbox, retry e topologia prontos. A partir da versão 9, a licença é comercial. E ele esconde justamente o que este projeto quer mostrar e defender: confirms, ack, argumentos de fila e dead-letter. O cliente oficial deixa cada peça explícita no código.
- **CDC (Debezium, ou o CDC do próprio SQL Server):** lê o log de transações, com latência menor e sem polling. Exige mais infraestrutura (conectores, e no caso do Debezium, Kafka Connect) para um volume que um polling de 1 s atende.
- **Marca d'água por `Sequence` ou por `OccurredAt`:** consultas menores, mas pularia mensagens que fazem commit fora de ordem, o problema descrito na decisão.
- **`mandatory: false`:** o outbox nunca trava, mas uma mensagem sem fila é confirmada e descartada pelo broker. Um consumidor que ainda não existe ou um binding com erro de digitação perderiam eventos sem nenhum sinal.
- **Alternate exchange:** as mensagens sem rota iriam para uma fila de sobra, sem travar o relay. É mais topologia para operar e, mais tarde, mensagens para redistribuir. Faz sentido se houver vários consumidores com ciclos de vida independentes.
- **Travar as linhas lidas (`UPDLOCK, READPAST`) ou eleger um relay só:** evitaria publicação duplicada com várias instâncias da API. Hoje há uma instância, e o consumidor já precisa tratar duplicatas de qualquer forma.

## Consequências

- Nenhum lançamento fica sem evento e nenhum evento sai sem lançamento. O preço é a duplicata: se o processo cair entre o confirm e a gravação de `ProcessedAt`, a mensagem sai de novo. Todo consumidor precisa ser idempotente pelo `MessageId`.
- O evento chega com até cerca de 1 s de atraso. Publicar uma mensagem por vez, esperando cada confirm, limita a vazão a centenas de mensagens por segundo. Se isso virar gargalo, o próximo passo é confirmar em lote.
- A ordem por `Sequence` vale dentro de um relay, mas não entre transações concorrentes nem entre instâncias. Por isso o evento é autocontido: o estorno carrega a referência externa do original.
- Uma mensagem que não pode ser publicada bloqueia as seguintes. O bloqueio aparece em `Attempts`, em `LastError` e num log `Warning` por ciclo. A fila de um consumidor precisa existir antes do primeiro evento. Até isso acontecer, o outbox acumula.
- Duas instâncias da API publicariam as mesmas mensagens em duplicidade. O consumidor absorve, mas o tráfego dobra.
- O relay consulta o banco a cada segundo. Para essa consulta não encher o log, o log de comandos do EF Core (`Microsoft.EntityFrameworkCore.Database.Command`) passou a `Warning` na API. Comandos que falham continuam no log.
- As linhas já processadas do outbox não são apagadas. Uma limpeza por idade entra quando o volume pedir.
