# Conciliação

O ledger publica cada lançamento no RabbitMQ, e o serviço de conciliação guarda os que passam pela conta de liquidação (`1.1.2`): depósitos, saques e os estornos deles. O banco envia o extrato de uma data em CSV, e o serviço casa cada linha com um lançamento pela referência externa e pelo valor.

```mermaid
flowchart LR
    subgraph API["CoreBanking.Api :8080"]
        H[Handlers do ledger]
        RL[OutboxRelay]
    end
    DBL[(CoreBanking<br/>schema ledger)]
    subgraph MQ["RabbitMQ :5672, painel :15672"]
        X{{ledger.events<br/>exchange topic}}
        Q[[reconciliation.journal-entries]]
        QR[[reconciliation.journal-entries.retry<br/>TTL 5 s, sem consumidor]]
        QD[[reconciliation.journal-entries.dlq]]
    end
    subgraph SVC["Reconciliation.Service :8082"]
        CO[JournalEntryPostedConsumer]
        EP[POST /statements<br/>GET /reconciliations]
    end
    DBR[(CoreBankingReconciliation)]

    H -- lançamento e outbox<br/>no mesmo commit --> DBL
    RL -- lê as pendentes --> DBL
    RL -- publisher confirms --> X
    X -- journal-entry.posted --> Q
    Q --> CO
    CO -- falha transitória --> QR
    QR -- prazo vencido --> Q
    CO -- venenosa, permanente<br/>ou 3ª falha --> QD
    CO -- inbox e LedgerItem<br/>no mesmo commit, depois ack --> DBR
    EP --> DBR
```

- **Do ledger ao broker:** o lançamento e a mensagem do outbox são gravados no mesmo commit. O `OutboxRelay` publica as pendentes a cada segundo e só marca cada uma depois da confirmação do broker. A entrega é pelo menos uma vez.
- **Do broker à conciliação:** o consumidor grava o `MessageId` no inbox (`ProcessedMessages`) e o item do ledger no mesmo commit, e só então confirma a mensagem. Uma cópia repetida bate na chave primária do inbox e é descartada, então cada evento tem efeito uma vez só.
- **Falhas:** uma falha transitória (o banco fora do ar, por exemplo) volta depois de 5 s pela fila de retry, até 3 tentativas. Uma mensagem ilegível, incompleta (sem `bookingDate`, sem linhas, com valor zero) ou recusada por regra de negócio vai direto para a DLQ, onde espera por uma pessoa. Se o broker encerrar a assinatura (a fila foi apagada, por exemplo), o consumidor se conecta de novo em 5 s e declara a fila outra vez.
- **Casamento:** dentro de cada par (referência, data), as linhas do extrato e os itens do ledger são pareados pelo valor exato. O que sobra vira divergência. A referência é comparada caractere a caractere (`PIX-1` e `pix-1` são diferentes), depois de tirar os espaços das pontas dos dois lados. Um extrato enviado recalcula a data inteira; um item novo do ledger recalcula só a referência dele.

| Status | Quando |
|---|---|
| `Matched` | Mesma referência, data e valor nos dois lados |
| `AmountMismatch` | Mesma referência e data, valores diferentes |
| `MissingInStatement` | Está no ledger e não está no extrato |
| `MissingInLedger` | Está no extrato e não está no ledger |

| Método e rota (porta 8082) | O que faz | Sucesso |
|---|---|---|
| `POST /statements` | Recebe o extrato de uma data (multipart com `date` e `file`, CSV de até 5 MB e 50.000 linhas) e concilia a data. Reenviar a mesma data substitui o extrato | `200` com a conciliação da data (primeira página) |
| `GET /reconciliations?date=yyyy-MM-dd&status=AmountMismatch&page=1&pageSize=50` | Conciliação de uma data. `status` é opcional e pode se repetir. `summary` conta cada status na data inteira; `totalItems` e `items` seguem o filtro, e `items` traz só a página pedida (até 200 por página) | `200` |

- **Extrato:** CSV em UTF-8 com o cabeçalho `external_reference,date,amount`, a data de todas as linhas igual à do envio e o valor com ponto decimal e até 2 casas (`-40.50`). Uma linha inválida recusa o arquivo inteiro, e o extrato anterior da data continua valendo. Um arquivo só com o cabeçalho é um extrato vazio: substitui o anterior, e todo item do ledger da data vira `MissingInStatement`. O CSV não tem aspas, então uma referência com vírgula não cabe no extrato e o item dela fica sempre `MissingInStatement`. A resposta traz as 100 primeiras linhas inválidas em `errors` (`[{ "line": 3, "code": "invalid_amount" }]`, contando o cabeçalho como linha 1) e o total em `invalidLineCount`.
- **Item:** `difference` é o extrato menos o razão, com o lado ausente valendo zero. A mesma referência pode se repetir numa data, então o que identifica um item é a data, a referência e a `position`.
- **Sem `Idempotency-Key`:** reenviar o extrato de uma data substitui o anterior, então repetir o envio já é seguro.

## Roteiro: os 4 status

Com o `docker compose up` rodando, abra o [`CoreBanking.Reconciliation.Service.http`](../src/Hosts/CoreBanking.Reconciliation.Service/CoreBanking.Reconciliation.Service.http) e execute as requisições de cima para baixo. Ele cadastra uma cliente, faz 3 depósitos com data contábil `2026-11-20` na API, envia um extrato com uma divergência de cada tipo e consulta o resultado:

```json
"summary": { "Matched": 1, "MissingInLedger": 1, "MissingInStatement": 1, "AmountMismatch": 1 }
```

O extrato também pode vir do gerador, que lê da API os lançamentos da conta de liquidação numa data e escreve o CSV com as divergências pedidas: `--drop` tira lançamentos do extrato, `--mismatch` soma 1,00 ao valor e `--extra` acrescenta linhas que não existem no ledger.

```bash
dotnet run --project tools/CoreBanking.StatementGenerator -- --date 2026-11-20 --drop 1 --mismatch 1 --extra 1 --output extrato.csv --client-secret operations-dev-secret-2026
curl -H "Authorization: Bearer $TOKEN" -F date=2026-11-20 -F file=@extrato.csv http://localhost:8082/statements
```

O `$TOKEN` vem do [Login local](ambiente-local.md#login-local). As duas ferramentas pedem o próprio token com o cliente `core-banking-operations`. Para não deixar o segredo no histórico do terminal, ponha-o na variável `COREBANKING_CLIENT_SECRET` e tire o `--client-secret`.

No PowerShell do Windows 5.1, `curl` é um apelido de outro comando: use `curl.exe`.

## Roteiro: uma mensagem na DLQ

1. Abra o painel em `http://localhost:15672` (usuário e senha no [`.env.example`](../.env.example)) e vá em *Queues and Streams* → `reconciliation.journal-entries`.
2. Em *Publish message*, escreva `{}` no *Payload*, sem nenhuma propriedade, e clique em *Publish message*. Sem `message_id`, a mensagem é venenosa.
3. O consumidor a recusa na hora, sem tentar de novo: a fila `reconciliation.journal-entries.dlq` passa a ter 1 mensagem em *Ready*. Em *Get messages* (com *Ack mode* em *Nack message requeue true*), o header `x-last-error` traz o motivo, e `docker compose logs reconciliation` mostra a linha `Error`.
4. Para limpar, use *Purge Messages* na DLQ. Depois de corrigir a causa de uma falha real, as mensagens podem voltar para a fila principal com *Move messages*, que depende do plugin de shovel ([ADR 0010](adr/0010-mensageria-com-rabbitmq-client.md), seção "Reprocessar a DLQ").

Também vão para a DLQ, sem retry, os eventos recusados por regra de negócio: `ledger_item.external_reference_required` (um estorno antigo, gravado sem referência externa), `ledger_item.external_reference_too_long` e `ledger_item.invalid_amount`. Esses códigos ficam no header `x-last-error` e no log, porque não há uma requisição HTTP para recebê-los.
