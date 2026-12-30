# AWS

O projeto roda inteiro na máquina local, sem conta na AWS. Este guia prepara uma conta para um deploy curto, criado e apagado pelo GitHub Actions. Tudo fica em `us-east-1`, com a tag `Project=core-bancario`.

O Terraform de [`infra/bootstrap`](../../infra/bootstrap) é aplicado uma vez, da máquina do desenvolvedor, e cria:

- **o orçamento, antes de qualquer outro recurso:** US$ 10 por mês, com alertas por e-mail em US$ 5, 8 e 10 sobre o custo real, sem descontar créditos nem reembolsos. O orçamento avisa, mas não bloqueia o gasto;
- **o bucket do estado do Terraform,** com versionamento, criptografia e bloqueio de acesso público;
- **os repositórios de imagens (ECR),** com tags imutáveis e busca de vulnerabilidades em cada imagem enviada. Vazios, não têm custo;
- **o acesso do GitHub Actions,** por OIDC, sem chave de acesso guardada. Cada environment deste repositório assume uma role:
  - `aws`, que exige aprovação, assume a `core-bancario-deploy`, que cria e apaga;
  - `aws-teardown`, a salvaguarda que apaga tudo sozinha, sem aprovação, assume a `core-bancario-teardown`, que só lê e apaga. Só a `main` pode usá-lo.

As permissões das duas se limitam aos recursos com o prefixo `core-bancario` ou, onde a AWS não aceita nome, com a tag do projeto. Além das leituras, três permissões de escrita valem para a conta inteira: sobre as definições de task do ECS, os controles de acesso à origem do CloudFront e as interfaces de rede e os endpoints, que o broker cria. Por isso a conta deve ser só deste projeto. As roles que o deploy cria para os containers precisam levar o limite `core-bancario-task-boundary`; sem ele, quem cria roles poderia dar a si mesmo acesso de administrador.

## Aplicar numa conta

**Pré-requisitos:** [Terraform](https://developer.hashicorp.com/terraform/install) 1.17, [AWS CLI](https://docs.aws.amazon.com/cli/latest/userguide/getting-started-install.html) 2.32 ou mais novo e uma conta com MFA no root e um usuário IAM administrador, também com MFA. O `aws login` abre o navegador e guarda só credenciais temporárias.

1. Entre na conta e informe o e-mail dos alertas no `terraform.tfvars`, que o Git ignora:

   ```bash
   aws login --profile core-bancario-admin
   export AWS_PROFILE=core-bancario-admin
   cd infra/bootstrap
   cp terraform.tfvars.example terraform.tfvars
   ```

2. Aplique com o estado local, porque o bucket ainda não existe. O arquivo `backend_override.tf`, também ignorado pelo Git, troca o backend só nesta vez:

   ```bash
   printf 'terraform {\n  backend "local" {}\n}\n' > backend_override.tf
   terraform init
   terraform plan -out=bootstrap.tfplan
   terraform apply bootstrap.tfplan
   ```

3. Mova o estado para o bucket. Só apague a cópia local depois que o `state list` mostrar os recursos:

   ```bash
   bucket=$(terraform output -raw state_bucket)
   rm backend_override.tf
   terraform init -migrate-state -backend-config="bucket=$bucket"
   terraform state list
   rm terraform.tfstate*
   ```

4. No GitHub, crie os environments `aws` (com aprovação obrigatória) e `aws-teardown` (com espera de 240 minutos), os dois só para a `main`, que recebe código apenas por PR, e grave os segredos com as saídas do Terraform: `TF_STATE_BUCKET` (`state_bucket`) nos dois, `AWS_DEPLOY_ROLE_ARN` (`deploy_role_arn`) e `AWS_DEPLOY_ROLE_ID` (`deploy_role_id`) no `aws` e `AWS_TEARDOWN_ROLE_ARN` (`teardown_role_arn`) e `AWS_TEARDOWN_ROLE_ID` (`teardown_role_id`) no `aws-teardown`. No repositório, fora dos environments, grave `SCREENS_KEY` com um valor aleatório (`openssl rand -hex 32`): ele cifra a senha de demonstração que passa do deploy para o teste das telas.

5. Em outro repositório, troque o `github_subject` do [`github-oidc.tf`](../../infra/bootstrap/github-oidc.tf) antes de aplicar. O valor vem de `gh api repos/<dono>/<repositório>/actions/oidc/customization/sub`.

## Ensaio local do deploy

O [`docker-compose.aws-rehearsal.yml`](../../docker-compose.aws-rehearsal.yml) roda o sistema na máquina como ele vai rodar na AWS, sem conta e sem custo: SQL Server 2025 Express e RabbitMQ 4.3, as versões oferecidas lá, e um endereço só, `http://localhost:24000`. O nginx faz o papel do CloudFront: a página na raiz, as APIs em `/api/ledger` e `/api/reconciliation` e o Keycloak em `/auth`, só com o que o login usa. O console de administração e o realm `master` respondem `403`.

É outro projeto do compose, com volumes próprios, então não toca nos dados do dia a dia:

```bash
docker compose -f docker-compose.yml -f docker-compose.aws-rehearsal.yml up -d --build --wait

export COREBANKING_CLIENT_SECRET=operations-dev-secret-2026
url=http://localhost:24000
token_url=$url/auth/realms/core-banking/protocol/openid-connect/token
dotnet run --project tools/CoreBanking.PortfolioSeeder -- --base-url $url/api/ledger --token-url $token_url
dotnet run --project tools/CoreBanking.StatementGenerator -- --api $url/api/ledger --token-url $token_url --date 2026-01-01 --drop 1 --mismatch 1 --extra 1 --output extrato.csv
token=$(curl -s -d grant_type=client_credentials -d client_id=core-banking-operations -d client_secret=$COREBANKING_CLIENT_SECRET $token_url | jq -r .access_token)
curl -H "Authorization: Bearer $token" -F date=2026-01-01 -F file=@extrato.csv $url/api/reconciliation/statements
docker compose -f docker-compose.yml -f docker-compose.aws-rehearsal.yml run --rm regulatory-worker --reference-date 2026-10-31

cd frontend && npm run aws-smoke
```

O `aws-smoke` só lê: abre as quatro telas com o login do supervisor, grava as imagens em `frontend/test-results/aws-smoke-screens` e confere os prefixos, os cabeçalhos de segurança e o que o Keycloak deixa público. Para apagar tudo, use os mesmos dois arquivos com `down -v`.

## Sessão na AWS

![Mapa da sessão na AWS: CloudFront na frente, load balancer interno, RDS e Amazon MQ em sub-redes privadas, e ECS Fargate em sub-redes públicas](../architecture/aws.png)

O Terraform de [`infra/aws`](../../infra/aws) cria o sistema inteiro para uma sessão de poucas horas, e o workflow [`aws-deploy.yml`](../../.github/workflows/aws-deploy.yml), disparado à mão, faz o resto:

| Parte | Na AWS |
|---|---|
| Endereço público, com HTTPS | CloudFront: a página na raiz, as APIs em `/api` e o login em `/auth` |
| Página | S3, que só o CloudFront lê |
| APIs, conciliação e Keycloak | ECS Fargate, atrás de um load balancer sem endereço público, que só o CloudFront alcança |
| Criação dos bancos, migrations e relatório | Tarefas do ECS que rodam uma vez e terminam |
| Banco | RDS SQL Server 2025 Express, numa sub-rede sem saída para a internet |
| Mensageria | Amazon MQ com RabbitMQ 4.3, na mesma situação |
| Relatórios | S3 |
| Senhas | Secrets Manager, geradas a cada sessão |

1. **`deploy`** espera uma aprovação, constrói as imagens, cria a infraestrutura, prepara os bancos, carrega os mesmos dados do ensaio, publica a página e abre as quatro telas com o `aws-smoke`. As imagens das telas ficam como artefato do run.
2. **`teardown-safety`** roda sozinho quatro horas depois, mesmo que o `deploy` tenha falhado, e apaga tudo.
3. **`destroy`** faz o mesmo antes disso. Os dois usam o [`destroy.sh`](../../infra/aws/destroy.sh), que no fim consulta cada serviço e falha se sobrar algo que gera custo.

Antes de um segundo `deploy`, cancele o run do primeiro, senão a salvaguarda dele apaga a sessão nova. Um run cancelado perde a salvaguarda: se ele já tinha criado algo, dispare o `destroy`.

**Se o `deploy` for interrompido enquanto o Terraform roda**, a trava do estado pode ficar presa, e o `destroy` falha com `Error acquiring the state lock`. Para recuperar:

1. Confira que nenhum run está em andamento e copie o `ID` que aparece no erro.
2. Em `infra/aws`, com a credencial de administrador, rode `terraform init -backend-config="bucket=<state_bucket>"` e `terraform force-unlock <ID>`.
3. Dispare o `destroy` de novo.
4. O que estava sendo criado na hora da interrupção pode não estar no estado, e o `destroy` não o apaga. Se o script listar o banco ou o broker, espere a criação terminar, apague-os com os comandos abaixo e repita o `destroy`. Para qualquer outro item da lista, use o console.

```bash
aws rds delete-db-instance --db-instance-identifier core-bancario-db --skip-final-snapshot
aws mq list-brokers --query 'BrokerSummaries[].[BrokerName,BrokerId]' --output text
aws mq delete-broker --broker-id <BrokerId>
```

Pelos preços de tabela, a sessão custa cerca de US$ 0,30 por hora. O broker é quase metade disso. O motivo de ser uma sessão curta está no [ADR 0014](../adr/0014-deploy-curto-na-aws.md).

**Segurança**
- As senhas vão direto para o Secrets Manager, sem passar pelo estado nem pelo plano do Terraform. A exceção é a do broker, que o provider não aceita de outra forma. Ela muda a cada sessão, e as versões antigas do estado expiram em 7 dias.
- As conexões com o banco conferem o certificado do RDS. As CAs estão em [`certs/`](../../certs) e entram nas imagens.
- Do Keycloak, só o realm `core-banking` é público. O console de administração e o realm `master` respondem `403`, e nenhum administrador é criado.
- O log do workflow é público, porque o repositório é. O ID da conta, os IDs das roles e as senhas são mascarados, e o plano do Terraform não é mostrado.

**Limites conhecidos**
- Entre o CloudFront e o load balancer, o tráfego vai em HTTP, mas por uma conexão privada da AWS (VPC origin). HTTPS nesse trecho exigiria um domínio próprio.
- Por causa desse trecho, o Keycloak grava os cookies de login sem o atributo `Secure`. O CloudFront redireciona todo acesso para HTTPS, e a página envia HSTS.

O ambiente só recebe dados fictícios e senhas descartáveis.
