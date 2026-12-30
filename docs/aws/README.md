# AWS

O projeto roda inteiro na máquina local, sem conta na AWS. Este guia serve para fazer uma sessão curta lá: um deploy criado e apagado pelo GitHub Actions.

Tudo fica em `us-east-1`, com a tag `Project=core-bancario`. O caminho tem três partes:

1. [Aplicar numa conta](#aplicar-numa-conta), uma vez só.
2. [Ensaio local do deploy](#ensaio-local-do-deploy), sem conta e sem custo.
3. [Sessão na AWS](#sessão-na-aws).

## O que fica na conta

O Terraform de [`infra/bootstrap`](../../infra/bootstrap) é aplicado uma vez, da máquina do desenvolvedor. Ele cria:

- **O orçamento, antes de qualquer outro recurso.** São US$ 10 por mês, com alertas por e-mail em US$ 5, 8 e 10. O valor é o custo real, sem descontar créditos nem reembolsos. **O orçamento avisa, mas não bloqueia o gasto.**
- **O bucket do estado do Terraform,** com versionamento, criptografia e bloqueio de acesso público.
- **Os repositórios de imagens (ECR),** com tags imutáveis e busca de vulnerabilidades em cada imagem enviada. Vazios, não têm custo.
- **O acesso do GitHub Actions,** por OIDC, sem chave de acesso guardada.

### As permissões do GitHub Actions

Cada environment deste repositório assume uma role:

| Environment | Role | O que pode |
|---|---|---|
| `aws`, que exige aprovação | `core-bancario-deploy` | Cria e apaga |
| `aws-teardown`, a salvaguarda, que roda sem aprovação e só pela `main` | `core-bancario-teardown` | Só lê e apaga |

As permissões das duas se limitam aos recursos com o prefixo `core-bancario`. Onde a AWS não aceita nome, valem para os que têm a tag do projeto.

**A conta deve ser só deste projeto.** Além das leituras, três permissões de escrita valem para a conta inteira:

- as definições de task do ECS;
- os controles de acesso à origem do CloudFront;
- as interfaces de rede e os endpoints, que o Amazon MQ cria.

As roles que o deploy cria para os containers precisam levar o limite `core-bancario-task-boundary`. Sem ele, quem cria roles poderia dar a si mesmo acesso de administrador.

## Aplicar numa conta

**Pré-requisitos:**

- [Terraform](https://developer.hashicorp.com/terraform/install) 1.17;
- [AWS CLI](https://docs.aws.amazon.com/cli/latest/userguide/getting-started-install.html) 2.32 ou mais novo;
- uma conta com MFA no root e um usuário IAM administrador, também com MFA.

O `aws login` abre o navegador e guarda só credenciais temporárias.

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

4. No GitHub, crie os dois environments, só para a `main`, que recebe código apenas por PR:

   - `aws`, com aprovação obrigatória;
   - `aws-teardown`, com espera de 240 minutos.

5. Grave os segredos com as saídas do Terraform:

   | Segredo | Saída do Terraform | Environment |
   |---|---|---|
   | `TF_STATE_BUCKET` | `state_bucket` | `aws` e `aws-teardown` |
   | `AWS_DEPLOY_ROLE_ARN` | `deploy_role_arn` | `aws` |
   | `AWS_DEPLOY_ROLE_ID` | `deploy_role_id` | `aws` |
   | `AWS_TEARDOWN_ROLE_ARN` | `teardown_role_arn` | `aws-teardown` |
   | `AWS_TEARDOWN_ROLE_ID` | `teardown_role_id` | `aws-teardown` |

6. No repositório, fora dos environments, grave `SCREENS_KEY` com um valor aleatório (`openssl rand -hex 32`). Ele cifra a senha de demonstração que passa do deploy para o teste das telas.

**Em outro repositório:** antes de aplicar, troque o `github_subject` do [`github-oidc.tf`](../../infra/bootstrap/github-oidc.tf). O valor vem de `gh api repos/<dono>/<repositório>/actions/oidc/customization/sub`.

## Ensaio local do deploy

O [`docker-compose.aws-rehearsal.yml`](../../docker-compose.aws-rehearsal.yml) roda o sistema na máquina como ele vai rodar na AWS:

- **As mesmas versões** oferecidas lá: SQL Server 2025 Express e RabbitMQ 4.3.
- **Um endereço só,** `http://localhost:24000`. O nginx faz o papel do CloudFront: a página na raiz, as APIs em `/api/ledger` e `/api/reconciliation` e o Keycloak em `/auth`.
- **O mesmo bloqueio no Keycloak.** Só fica acessível o que o login usa. O console de administração e o realm `master` respondem `403`.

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

O `aws-smoke` só lê. Ele abre as quatro telas com o login do supervisor, grava as imagens em `frontend/test-results/aws-smoke-screens` e confere:

- os prefixos dos endereços;
- os cabeçalhos de segurança;
- o que o Keycloak deixa público.

Para apagar tudo, use os mesmos dois arquivos com `down -v`.

## Sessão na AWS

![Mapa da sessão na AWS: CloudFront na frente, load balancer interno, RDS e Amazon MQ em sub-redes privadas, e ECS Fargate em sub-redes públicas](../architecture/aws.png)

O Terraform de [`infra/aws`](../../infra/aws) cria o sistema inteiro para uma sessão de poucas horas. O workflow [`aws-deploy.yml`](../../.github/workflows/aws-deploy.yml), disparado à mão, faz o resto.

Pelos preços de tabela, a sessão custa cerca de US$ 0,30 por hora, e o Amazon MQ é quase metade disso. O motivo de ser uma sessão curta está no [ADR 0014](../adr/0014-deploy-curto-na-aws.md).

### As partes

| Parte | Na AWS |
|---|---|
| Endereço público, com HTTPS | CloudFront: a página na raiz, as APIs em `/api` e o login em `/auth` |
| Página | S3, que só o CloudFront lê |
| APIs, conciliação e Keycloak | ECS Fargate, atrás de um load balancer sem endereço público, que só o CloudFront alcança |
| Criação dos bancos, migrations e relatório | Tarefas do ECS que rodam uma vez e terminam |
| Banco | RDS SQL Server 2025 Express, numa sub-rede sem saída para a internet |
| Mensageria | Amazon MQ com RabbitMQ 4.3, também numa sub-rede sem saída para a internet |
| Relatórios | S3 |
| Senhas | Secrets Manager, geradas a cada sessão |

### Criar e apagar a sessão

**`deploy`** espera uma aprovação e então:

1. constrói as imagens e cria a infraestrutura;
2. prepara os bancos e carrega os mesmos dados do ensaio;
3. publica a página;
4. abre as quatro telas com o `aws-smoke`. As imagens ficam como artefato do run.

**`teardown-safety`** é a salvaguarda. Roda sozinho quatro horas depois, mesmo que o `deploy` tenha falhado, e apaga tudo.

**`destroy`** faz o mesmo antes disso, quando você o dispara.

O `teardown-safety` e o `destroy` usam o [`destroy.sh`](../../infra/aws/destroy.sh). No fim, ele consulta cada serviço e falha se sobrar algo que gera custo.

### Cuidados com a salvaguarda

- **Antes de um segundo `deploy`,** cancele o run do primeiro. Senão, a salvaguarda dele apaga a sessão nova.
- **Um run cancelado perde a salvaguarda.** Se ele já tinha criado algo, dispare o `destroy`.

### Recuperar um deploy interrompido

Se o `deploy` for interrompido enquanto o Terraform roda, a trava do estado pode ficar presa. O `destroy` então falha com `Error acquiring the state lock`. Para recuperar:

1. Confira que nenhum run está em andamento e copie o `ID` que aparece no erro.
2. Em `infra/aws`, com a credencial de administrador, rode `terraform init -backend-config="bucket=<state_bucket>"` e `terraform force-unlock <ID>`.
3. Dispare o `destroy` de novo.
4. Veja se o script listou algo que sobrou. O que estava sendo criado na hora da interrupção pode não estar no estado, e o `destroy` não o apaga:
   - **o banco ou o Amazon MQ:** espere a criação terminar, apague-os com os comandos abaixo e repita o `destroy`;
   - **qualquer outro item:** apague pelo console.

```bash
aws rds delete-db-instance --db-instance-identifier core-bancario-db --skip-final-snapshot
aws mq list-brokers --query 'BrokerSummaries[].[BrokerName,BrokerId]' --output text
aws mq delete-broker --broker-id <BrokerId>
```

### Segurança

- **Senhas:** vão direto para o Secrets Manager, sem passar pelo estado nem pelo plano do Terraform. A exceção é a do Amazon MQ, que o provider não aceita de outra forma. Ela muda a cada sessão, e as versões antigas do estado expiram em 7 dias.
- **Banco:** as conexões conferem o certificado do RDS. As autoridades certificadoras (CAs) estão em [`certs/`](../../certs) e entram nas imagens.
- **Keycloak:** só o realm `core-banking` é público. O console de administração e o realm `master` respondem `403`, e nenhum administrador é criado.
- **Log do workflow:** é público, porque o repositório é. O ID da conta, os IDs das roles e as senhas são mascarados, e o plano do Terraform não é mostrado.
- **Dados:** o ambiente só recebe dados fictícios e senhas descartáveis.

### Limites conhecidos

- Entre o CloudFront e o load balancer, o tráfego vai em HTTP, mas por uma conexão privada da AWS (VPC origin). HTTPS nesse trecho exigiria um domínio próprio.
- Por causa desse trecho, o Keycloak grava os cookies de login sem o atributo `Secure`. O CloudFront redireciona todo acesso para HTTPS, e a página envia HSTS.

