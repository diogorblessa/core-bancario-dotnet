# Relatório regulatório

> O arquivo é **inspirado** no Documento 3040 do SCR, de forma simplificada e **sem nenhuma pretensão de conformidade**. Ele não segue o leiaute, os códigos nem as regras de envio do Banco Central.

O relatório mostra quanto cada cliente deve e quando vence. Quem o gera é o `RegulatoryReporting.Worker`, um processo separado que não referencia nenhum módulo e só fala HTTP com a API.

O token dele tem um papel só, `reporting`. Com ele, o worker lê tudo, inclusive o CPF completo no `GET /loans`, e não grava nada.

## Como o arquivo é gerado

O worker recebe uma data-base, que é o último dia de um mês fechado. Para essa data, ele:

1. confere se o período está fechado (`GET /periods/{yyyy-MM}`);
2. lê os contratos com saldo devedor na data (`GET /loans?asOf=`, todas as páginas) e o saldo da conta `1.6.1` (`GET /accounts/by-code/1.6.1/balance?asOf=`);
3. calcula a posição de cada cliente: o saldo devedor dos contratos dele, dividido em vencido, a vencer em até 90 dias e a vencer em mais de 90 dias;
4. valida a posição contra o ledger e gera o XML;
5. valida o XML contra o XSD [`credit-position-v1.xsd`](../src/Hosts/CoreBanking.RegulatoryReporting.Worker/Schemas/credit-position-v1.xsd);
6. envia o arquivo para o bucket `regulatory-reports`.

O arquivo fica na chave `credit-position/{yyyy-MM}/{yyyyMMddHHmmss}.xml`, com os metadados `reference-date` e `sha256` (o hash dos bytes enviados).

**Qualquer erro de validação para o processo antes do envio, e nada chega ao bucket.**

## Quando ele roda

### Uma vez, por comando

```bash
docker compose run --rm regulatory-worker --reference-date 2026-10-31
```

O processo sai com `0` quando o arquivo foi enviado e com `1` em qualquer falha. É o que um agendador externo espera, como o cron ou o CronJob do Kubernetes. Numa falha de validação, os erros também saem em JSON na saída padrão.

### Agendado

O serviço `regulatory-worker` do compose roda sem argumento. Ele faz um ciclo na subida e depois um por dia (`Reporting:Interval`).

Cada ciclo gera o relatório de todo mês fechado que ainda não tem arquivo no bucket, do mais antigo para o mais novo. Um mês que falha não impede os outros e é tentado de novo no ciclo seguinte.

## Regras do arquivo

- **Nunca sobrescreve.** Gerar de novo a mesma data-base cria outro arquivo, com outro horário na chave, e o anterior fica. A gravação é condicional (`If-None-Match: *`), então nem duas execuções no mesmo segundo substituem um arquivo.
- **O resultado se repete.** Com o período fechado, os números saem iguais.
- **Só entra o que o ledger confirmou.** Fica de fora o contrato pendente, recusado, concedido depois da data-base ou quitado até ela.
- **Parcela que vence na própria data-base** ainda conta como a vencer.

## Falhas e logs

O cliente HTTP repete, com espera crescente, as chamadas que falham por um problema temporário da API ou do Keycloak.

Os logs saem em JSON, como os da API (`docker compose logs regulatory-worker`). Cada erro de validação gera uma linha `Error`.

## Erros de validação

| Código | Quando |
|---|---|
| `period.not_closed` | O mês da data-base está aberto e ainda aceita lançamentos |
| `report.empty` | Nenhum cliente com saldo devedor na data |
| `position.ledger_mismatch` | A soma das posições, contrato a contrato (razão auxiliar), é diferente do saldo da conta `1.6.1` no ledger (razão geral) |
| `customer.invalid_document` | CPF com dígito verificador inválido |
| `customer.invalid_name` | Nome com caractere que o XML não aceita, gravado antes de o cadastro recusá-lo |
| `position.negative_amount` | Valor negativo numa posição |
| `position.total_mismatch` | Faixas que não somam o total do cliente |
| `position.duplicate_contract` | O mesmo contrato duas vezes na leitura paginada do `GET /loans` |
| `xsd.invalid` | XML que não passa no XSD, com o motivo. A mensagem não tem número de linha, porque o documento é validado em memória, antes de virar texto |

O XSD, o esquema que descreve o XML, confere a forma: elementos obrigatórios, datas, valores com ponto decimal e até 2 casas, CPF com 11 dígitos.

Um XSD não consegue expressar o resto. As somas, o dígito verificador do CPF e a comparação com o ledger ficam no código.

## Exemplo

O começo de um arquivo gerado:

```xml
<CreditPositionReport xmlns="urn:corebanking:credit-position:v1">
  <Header>
    <ReferenceDate>2026-10-31</ReferenceDate>
    <InstitutionCode>99999999</InstitutionCode>
    <GeneratedAt>2026-12-23T19:35:10-03:00</GeneratedAt>
    <CustomerCount>18</CustomerCount>
    <TotalOutstanding>452626.98</TotalOutstanding>
  </Header>
  <Customer>
    <Document>16671205817</Document>
    <Name>Carla Santos</Name>
    <Total>77316.20</Total>
    <DueUpTo90Days>42393.03</DueUpTo90Days>
    <DueOver90Days>34923.17</DueOver90Days>
    <Overdue>0.00</Overdue>
    <Contract>
      <ContractId>25ff6056-9df0-40c9-aefd-01202771952b</ContractId>
      <GrantDate>2026-05-09</GrantDate>
      <Outstanding>20170.95</Outstanding>
      <DueUpTo90Days>10085.43</DueUpTo90Days>
      <DueOver90Days>10085.52</DueOver90Days>
      <Overdue>0.00</Overdue>
    </Contract>
```

## Correspondência com o Documento 3040

Mapa feito a partir do [leiaute e das instruções de preenchimento](https://www.bcb.gov.br/estabilidadefinanceira/scrdoc3040) publicados pelo Banco Central:

| Conceito | Documento 3040 | Este projeto |
|---|---|---|
| Data-base | `Doc3040/@DtBase` (`AAAA-MM`) | `Header/ReferenceDate` (último dia do mês) |
| Total de clientes | `Doc3040/@TotalCli` | `Header/CustomerCount` |
| Cliente | `Cli/@Cd` (CPF com 11 dígitos) e `@Tp` = 1 (pessoa física) | `Customer/Document` |
| Operação | `Op/@Contrt` (código interno); `@IPOC` é o identificador padronizado | `Contract/ContractId` |
| Data de contratação | `Op/@DtContr` | `Contract/GrantDate` |
| A vencer até 90 dias | `Venc/@v110` + `@v120` + `@v130` | `DueUpTo90Days` |
| A vencer acima de 90 dias | `Venc/@v140` a `@v190` | `DueOver90Days` |
| Vencido | `Venc/@v205` a `@v290` | `Overdue` |

Três dados existem no modelo, mas não vão no arquivo:

- o valor contratado (`Op/@VlrContr`), que é o `principal`;
- o vencimento da operação (`Op/@DtVencOp`), que é o da última parcela;
- a conta COSIF (`Op/@Cosif`), que é a `1.6.1`.

Diferenças em relação ao 3040:

- O 3040 tem faixas de vencimento mais finas e informa o valor presente. Aqui são 3 faixas, e não há juros.
- O 3040 só individualiza clientes com responsabilidade de R$ 200,00 ou mais. Aqui todo cliente com saldo entra.
- O nome do cliente (`NomeCli`) só é informado para cliente no exterior. Aqui o arquivo leva o nome de todos.
- Uma operação quitada é informada uma vez, no mês da saída. Aqui ela simplesmente não aparece.
- Não há taxa, garantias, provisão nem modalidade da operação.

Um ponto coincide com o oficial: a parcela que vence no último dia do mês e não foi paga conta como a vencer (`v110`), e não como vencida.

## Roteiro: arquivo no bucket e relatório recusado

Este roteiro gera um relatório que passa e outro que é recusado.

**Antes de começar:** fechar um período não tem volta, então use um volume novo. O `docker compose down -v` apaga o atual.

**As datas são de dezembro de 2026.** A [carteira fictícia](api.md#carteira-fictícia) fecha `2026-10`, o penúltimo mês completo, e deixa `2026-11` aberto. Em outro mês, troque as datas.

1. Suba o ambiente e preencha a carteira:

   ```bash
   docker compose up -d --wait
   dotnet run --project tools/CoreBanking.PortfolioSeeder -- --base-url http://localhost:8080 --seed 2026 --client-secret operations-dev-secret-2026
   ```

2. Gere o relatório do mês fechado. O processo sai com `0`, e o log mostra `Report for 2026-10-31 uploaded as credit-position/2026-10/….xml`:

   ```bash
   docker compose run --rm regulatory-worker --reference-date 2026-10-31
   ```

3. Liste o bucket. O comando usa o AWS CLI do container `floci-init`, então você não precisa instalá-lo:

   ```bash
   docker compose run --rm -T --entrypoint aws floci-init s3 ls s3://regulatory-reports --recursive
   ```

   Com o AWS CLI instalado, o equivalente é `aws --endpoint-url http://localhost:4566 s3 ls s3://regulatory-reports --recursive`, com as credenciais `test`/`test`.

   O arquivo também aparece em `http://localhost:3000/relatorios`, e o `bruno.costa`, que é supervisor, pode baixá-lo.

4. Estorne uma concessão no mês aberto e feche o mês. A última seção do [`CoreBanking.Api.http`](../src/Hosts/CoreBanking.Api/CoreBanking.Api.http) faz isso:

   - acha um contrato;
   - mostra o lançamento da concessão dele na conta `1.6.1`;
   - estorna esse lançamento com `bookingDate` em `2026-11-20`;
   - fecha o mês.

   O ledger aceita o estorno, mas o contrato continua com o saldo devedor no módulo de crédito ([ADR 0012](adr/0012-integracao-credit-ledger-por-idempotencia.md)).

5. Gere o relatório desse mês. O processo sai com `1`, e a diferença é o principal do contrato estornado:

   ```bash
   docker compose run --rm regulatory-worker --reference-date 2026-11-30
   ```

   ```json
   {"referenceDate":"2026-11-30","errors":[{"code":"position.ledger_mismatch","message":"Positions total 469721.35, but the ledger balance of account 1.6.1 is 431738.35."}]}
   ```

6. Liste o bucket de novo. Não há nenhum objeto em `credit-position/2026-11/`.

   Podem aparecer também os arquivos de `2026-01` a `2026-09`. Isso acontece se o serviço agendado fez um ciclo depois da carteira pronta, por exemplo depois de um novo `docker compose up`. Ele gera todo mês fechado sem arquivo.

No PowerShell, o código de saída do último comando fica em `$LASTEXITCODE`; no bash, em `$?`.
