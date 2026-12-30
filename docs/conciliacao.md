# Conciliação

Conciliar é comparar o que o sistema registrou com o que o banco informa, e mostrar o que não bate.

O ledger, que é a contabilidade do sistema, publica cada lançamento no RabbitMQ. O serviço de conciliação guarda os que passam pela conta de liquidação (`1.1.2`): depósitos, saques e os estornos deles. O banco envia o extrato de uma data em CSV, e o serviço procura o lançamento de cada linha pela referência externa e pelo valor.

![Fluxo da conciliação: o ledger grava o lançamento e o outbox, o relay publica no RabbitMQ, o consumidor grava o item, e o extrato do banco é comparado com ele](architecture/fluxo-conciliacao.png)

## O caminho de um lançamento

1. **Gravação.** O ledger grava o lançamento e a mensagem no mesmo commit. A mensagem vai para o outbox, uma tabela do banco com os eventos a publicar.
2. **Publicação.** O `OutboxRelay` lê as mensagens pendentes a cada segundo e as publica. Cada uma só é marcada como publicada depois que o RabbitMQ confirma.
3. **Consumo.** O serviço de conciliação grava o item do ledger e o `MessageId` no mesmo commit. Só então confirma a mensagem. O `MessageId` vai para o inbox (`ProcessedMessages`), a tabela das mensagens já recebidas.

A entrega é pelo menos uma vez, então a mesma mensagem pode chegar repetida. A cópia bate na chave primária do inbox e é descartada. Por isso cada evento tem efeito uma vez só.

## Quando uma mensagem falha

| Falha | O que acontece |
|---|---|
| Temporária, como o banco fora do ar | Espera 5 s na fila de retry e volta. Depois de 3 tentativas, vai para a DLQ |
| Mensagem ilegível ou incompleta (sem `bookingDate`, sem linhas ou com valor zero) | Vai direto para a DLQ |
| Recusada por regra de negócio | Vai direto para a DLQ |

A DLQ é a fila de mensagens mortas. O que chega ali espera por uma pessoa. O motivo fica no header `x-last-error` e no log, porque não há uma requisição HTTP para recebê-lo.

As recusas por regra de negócio têm estes códigos:

- `ledger_item.external_reference_required`: falta a referência externa. Acontece com um estorno antigo, gravado sem ela;
- `ledger_item.external_reference_too_long`;
- `ledger_item.invalid_amount`.

O RabbitMQ também pode encerrar a assinatura do consumidor, por exemplo se a fila for apagada. Nesse caso, o consumidor se conecta de novo em 5 s e declara a fila outra vez.

## Como o extrato é comparado

As linhas do extrato e os itens do ledger são agrupados por referência e data. Dentro de cada grupo, são pareados pelo valor exato. O que sobra vira divergência.

| Status | Quando |
|---|---|
| `Matched` | Mesma referência, data e valor nos dois lados |
| `AmountMismatch` | Mesma referência e data, valores diferentes |
| `MissingInStatement` | Está no ledger e não está no extrato |
| `MissingInLedger` | Está no extrato e não está no ledger |

- **A referência é comparada caractere a caractere,** depois de tirar os espaços das pontas dos dois lados. `PIX-1` e `pix-1` são diferentes.
- **Um extrato enviado recalcula a data inteira.** Um item novo do ledger recalcula só a referência dele.

## Rotas

O serviço roda na porta 8082.

| Método e rota | O que faz | Sucesso |
|---|---|---|
| `POST /statements` | Recebe o extrato de uma data (multipart com `date` e `file`, CSV de até 5 MB e 50.000 linhas) e concilia a data. Reenviar a mesma data substitui o extrato | `200` com a conciliação da data (primeira página) |
| `GET /reconciliations?date=yyyy-MM-dd&status=AmountMismatch&page=1&pageSize=50` | Conciliação de uma data. `status` é opcional e pode se repetir. `summary` conta cada status na data inteira; `totalItems` e `items` seguem o filtro, e `items` traz só a página pedida (até 200 por página) | `200` |

- **`difference`** é o extrato menos o razão, com o lado ausente valendo zero. Razão é outro nome do ledger, e é o que aparece na tela.
- **Um item é identificado pela data, pela referência e pela `position`,** porque a mesma referência pode se repetir numa data.
- **Não há `Idempotency-Key`.** Reenviar o extrato de uma data substitui o anterior, então repetir o envio já é seguro.

## Formato do extrato

O extrato é um CSV em UTF-8:

- O cabeçalho é `external_reference,date,amount`.
- A data de todas as linhas é igual à do envio.
- O valor tem ponto decimal e até 2 casas (`-40.50`).

**Linhas inválidas:** uma só já recusa o arquivo inteiro, e o extrato anterior da data continua valendo. A resposta traz as 100 primeiras em `errors` (`[{ "line": 3, "code": "invalid_amount" }]`) e o total em `invalidLineCount`. O cabeçalho conta como linha 1.

**Extrato vazio:** um arquivo só com o cabeçalho é aceito e substitui o anterior. Todo item do ledger da data vira `MissingInStatement`.

**Referência com vírgula:** o CSV não tem aspas, então ela não cabe no extrato. O item dela fica sempre `MissingInStatement`.

## Roteiro: os 4 status

Com o `docker compose up` rodando, abra o [`CoreBanking.Reconciliation.Service.http`](../src/Hosts/CoreBanking.Reconciliation.Service/CoreBanking.Reconciliation.Service.http) e execute as requisições de cima para baixo. Ele:

1. cadastra uma cliente;
2. faz 3 depósitos na API, com data contábil `2026-11-20`;
3. envia um extrato com uma divergência de cada tipo;
4. consulta o resultado:

```json
"summary": { "Matched": 1, "MissingInLedger": 1, "MissingInStatement": 1, "AmountMismatch": 1 }
```

### Gerar o extrato

O extrato também pode vir do gerador. Ele lê da API os lançamentos da conta de liquidação numa data e escreve o CSV com as divergências pedidas:

- `--drop` tira lançamentos do extrato;
- `--mismatch` soma 1,00 ao valor;
- `--extra` acrescenta linhas que não existem no ledger.

```bash
dotnet run --project tools/CoreBanking.StatementGenerator -- --date 2026-11-20 --drop 1 --mismatch 1 --extra 1 --output extrato.csv --client-secret operations-dev-secret-2026
curl -H "Authorization: Bearer $TOKEN" -F date=2026-11-20 -F file=@extrato.csv http://localhost:8082/statements
```

O `$TOKEN` vem do [Login local](ambiente-local.md#login-local).

O gerador e a [carteira fictícia](api.md#carteira-fictícia) pedem o próprio token, com o cliente `core-banking-operations`. Para não deixar o segredo no histórico do terminal, ponha-o na variável `COREBANKING_CLIENT_SECRET` e tire o `--client-secret`.

No PowerShell do Windows 5.1, `curl` é um apelido de outro comando: use `curl.exe`.

## Roteiro: uma mensagem na DLQ

Este roteiro publica uma mensagem inválida e mostra para onde ela vai.

1. Abra o painel em `http://localhost:15672` (usuário e senha no [`.env.example`](../.env.example)) e vá em *Queues and Streams* → `reconciliation.journal-entries`.
2. Em *Publish message*, escreva `{}` no *Payload*, sem nenhuma propriedade, e clique em *Publish message*. Sem `message_id`, a mensagem não pode ser processada.
3. O consumidor a recusa na hora, sem tentar de novo. A fila `reconciliation.journal-entries.dlq` passa a ter 1 mensagem em *Ready*.
4. Veja o motivo em um destes lugares:
   - no header `x-last-error`, em *Get messages*, com *Ack mode* em *Nack message requeue true*;
   - na linha `Error` de `docker compose logs reconciliation`.
5. Para limpar, use *Purge Messages* na DLQ.

Numa falha real, corrija a causa e devolva as mensagens à fila principal com *Move messages*. Essa opção depende do plugin de shovel ([ADR 0010](adr/0010-mensageria-com-rabbitmq-client.md), seção "Reprocessar a DLQ").
