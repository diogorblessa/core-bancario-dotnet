# Auditoria técnica e de segurança — Fase 4 (Login, frontend e preparação da AWS)

> Auditoria feita antes do deploy na AWS, para corrigir o que for preciso antes de o sistema ficar exposto na internet. Primeiro os problemas foram encontrados e reproduzidos, sem mudar nada. Depois, cada correção entrou com um teste ou uma prova. As citações `arquivo:linha` referem-se ao **commit auditado**, não ao código atual. O que mudou desde então está em [Status das correções](#status-das-correções).

- **Commit auditado:** `2015d90` (`main`, depois do PR #106). Toda citação arquivo:linha refere-se a ele.
- **Data:** 2026-12-29
- **Escopo:** o que mudou desde o fim da fase 3 (`41948b6..2015d90`, 306 arquivos): login com Keycloak e papéis nas duas APIs, OpenAPI, frontend em React, rotas de consulta novas, logins separados e `CHECK` no banco, CI e o Terraform de `infra/bootstrap`. As auditorias anteriores não foram refeitas. O Terraform do deploy ainda não existe e fica para uma revisão própria.
- **Método:**
  - leitura do código novo, com prioridade para login, papéis e dados pessoais;
  - ferramentas (seção "Linha de base");
  - provas numa stack compose isolada, com tokens reais do Keycloak (ver o Apêndice);
  - consultas, sem mudança, às configurações do GitHub e da conta AWS;
  - o checklist de segurança de 14 itens da fase 3, agora com interface e login;
  - revisão independente, que tentou refutar cada achado, rebaixou dois e trouxe outros (DEBT-018, DEBT-019, DEBT-025 e parte do DEBT-020).

**Critérios:** os mesmos da [auditoria da fase 1](2026-12-07-auditoria-fase-1.md): severidade (Crítica, Alta, Média, Baixa), status da evidência (Reproduzido, Inspeção, Risco potencial, Decisão documentada) e prioridade (P0 a P3). A numeração continua a da [fase 3](2026-12-23-auditoria-fase-3.md): BUG-018 em diante, DEBT-017 em diante. O que o [ADR 0013](../adr/0013-login-com-keycloak-e-oidc.md) aceita é decisão documentada.

## Status das correções

| ID | Status | O que mudou | Teste ou prova |
|---|---|---|---|
| BUG-018 | Corrigido | Cada requisição autenticada gera uma linha de log com método, caminho, status, `UserId` e `ClientId`, seja qual for a resposta. A query string fica de fora, porque a busca de clientes pode trazer um CPF | `LoggingTests.AuthenticatedRequest_LogsWhoAskedAndTheAnswer` (200, 403, 404 e 422), `AuthorizationTests.UploadStatement_LogsWhoSentIt` |
| BUG-019 | **Resolvido** | O workflow mascara o ID interno das duas roles antes de assumi-las, falha se o segredo faltar e não mostra o plano do Terraform. O log publicado foi apagado | Run 52641889913: 0 ocorrências do ID da conta e do ID da role. Para o plano, ver o Adendo |
| DEBT-017 | Corrigido | CSP, HSTS, `nosniff` e `Referrer-Policy` numa função do CloudFront, só na página; HTTP redireciona para HTTPS | `functions.test.mjs`; `aws-smoke` no ensaio local e na sessão de 30/12/2026 |
| DEBT-018 | Parcial | Dez das onze senhas ficam só no Secrets Manager. A do broker continua no estado, trocada a cada sessão, e as versões antigas expiram em 7 dias | Adendo |
| DEBT-019 | **Resolvido** | O `aws-smoke` roda sem trace, vídeo nem relatório, e o artefato leva só as imagens das telas | `playwright.aws-smoke.config.ts`, `aws-deploy.yml` |
| DEBT-020 | Corrigido | Os endereços de volta do login são exatos e vêm do ambiente, o `admin-cli` do realm está desligado, e os logins com sucesso vão para o log. Do Keycloak, só `/auth/realms/core-banking/` e `/auth/resources/` são públicos: a regra está no CloudFront e, de novo, no load balancer. Nenhum administrador é criado | Tabela abaixo; `functions.test.mjs` (15 caminhos recusados); `aws-smoke` no ensaio local e na sessão de 30/12/2026 |
| DEBT-021 | Aceito | Registrado nas [limitações conhecidas](../limitacoes-conhecidas.md) | — |
| DEBT-022 | **Resolvido** | Toda resposta das duas APIs sai com `Cache-Control: no-store` | `AuthorizationTests.Get_AnyAnswer_IsNotStored`, `GetReconciliation_AsAnalyst_Returns200`; `ReportEndpointTests.Download_AsSupervisor_ReturnsSameBytesAndSha256` |
| DEBT-023 | **Resolvido** | Alertas do Dependabot ligados, job `infra` obrigatório na `main` e scan de cada imagem enviada ao ECR. O scan vale depois do próximo `terraform apply` do bootstrap | Consulta à API do GitHub; `terraform plan`: 1 recurso a criar |
| DEBT-024 | **Resolvido** | No ledger, o login da API só apaga em `IdempotencyRecords`. No crédito, não apaga nada | `DatabasePermissionTests.ApiLogin_DeleteOnOtherTables_IsDenied` (4 tabelas), `ApiLogin_Delete_IsDenied` (2 tabelas) |
| DEBT-025 | **Resolvido** | README e ADR 0013 ajustados | — |

Cada teste novo falhou antes da correção, menos o `EveryWriteRoute_DeclaresItsPolicy`, que cobre uma regra já cumprida: ele foi visto falhando com a política de uma rota removida em cada host.

**Na stack compose, depois das correções:**

| Operação | Auditoria (`2015d90`) | Depois das correções |
|---|---|---|
| Baixar o relatório com o CPF completo | `200`, nenhuma linha de log | `200` e uma linha com usuário e cliente |
| `POST /statements` aceito | `200`, nenhuma linha de log | `200` e uma linha com usuário e cliente |
| `403` em `GET /loans` | Log só com a rota | Uma linha com usuário e cliente |
| Login com volta para `http://localhost:23000/outro` | Aceito | `400` |
| Senha de `bruno.costa` direto no `admin-cli` | Token emitido (as APIs o recusavam) | `invalid_client` |
| Login com sucesso | Nenhuma linha no Keycloak | Evento `LOGIN` no log |
| `DELETE` em `ledger.Accounts` com o login da API | Permitido | Negado |

A suíte .NET passou de 731 para 746 testes. Os 48 testes de navegador passam com o realm novo.

---

## Linha de base

| Verificação | Resultado |
|---|---|
| `dotnet build -c Release` (warnings como erro) | 0 avisos, 0 erros |
| `dotnet format --verify-no-changes` | limpo |
| `dotnet test` | 731/731 verdes |
| Vitest, lint e build do frontend | 172/172 verdes, sem erro |
| Playwright, na stack isolada | 48/48 verdes |
| `dotnet list package --vulnerable --include-transitive` e `npm audit` | nenhum pacote vulnerável |
| `terraform fmt` e `validate`; `check-pinned.sh` | limpos |

**Limitações:** não houve teste de carga nem scanner de imagem. As permissões da AWS foram lidas no Terraform, não exercitadas.

---

## SEÇÃO A — Resumo executivo

**Avaliação geral: o controle de acesso está correto.** Nenhuma falha crítica ou alta. Ninguém entra sem login, sobe de papel ou altera um lançamento gravado.

**Contagem:**
- Bugs: 1 Média e 1 Baixa, os dois reproduzidos (seção B).
- Dívida técnica: 9 Baixas (seção C), 4 delas a resolver até o deploy.

**Principais riscos:**
1. **BUG-018:** quem baixou o arquivo com o CPF dos clientes não ficava registrado, embora o ADR 0013 e o README dissessem que sim.
2. **DEBT-017 a DEBT-020:** pouco pesam na máquina local e passam a valer quando o sistema sair para a internet.

**Pontos positivos:**
- Uma rota sem política exige um papel mesmo assim (`src/Shared/CoreBanking.Hosting/Auth/AuthServiceCollectionExtensions.cs:61`).
- Os tokens ficam só na memória da página (`frontend/src/auth/userManager.ts:22-25`).
- O login da API não altera nem apaga lançamentos, não desliga constraints e não abre os outros bancos.
- As Actions e imagens são fixadas por hash, e a AWS é acessada por OIDC, sem chave guardada.

**Achados anteriores:** os testes das correções de BUG-001 a BUG-017 passam, e não apareceu regressão.

---

## SEÇÃO B — Bugs encontrados

### BUG-018 — O log não diz quem leu dados pessoais, trocou um extrato ou foi recusado

| Campo | Informação |
|---|---|
| Severidade | **Média** · Reproduzido |
| Problema | O usuário só entrava nas linhas escritas dentro da operação. O escopo do log abre depois da autorização e fecha antes do tratador de erros, e as leituras e o envio do extrato não escrevem linha nenhuma. |
| Arquivos | `src/Hosts/CoreBanking.Api/Program.cs:99,120-121`; `src/Hosts/CoreBanking.Reconciliation.Service/Program.cs:75,96-97`; `Reports/ReportEndpoints.cs:27-44`; `Endpoints/CreditEndpoints.cs:30` |
| Evidência | Download do relatório, `GET /loans` e `POST /statements` com `200`: nenhuma linha. `403` e `422`: linhas sem `UserId` nem `ClientId`. |
| Impacto | Num vazamento de CPF, não haveria como saber quem baixou o arquivo. Contraria o ADR 0013 ("Rastro") e o README (linha 246). |
| Correção | Uma linha por requisição autenticada, escrita fora do tratador de erros. |

### BUG-019 — O log público do deploy revela o ID da conta AWS

| Campo | Informação |
|---|---|
| Severidade | **Baixa** · Reproduzido |
| Problema | O ID interno de uma role (`AROA…`) contém o número da conta, codificado. A Action e o `get-caller-identity` o imprimem, e o `mask-aws-account-id` só cobre o número escrito por extenso. |
| Arquivos | `.github/workflows/aws-deploy.yml:26-34` |
| Evidência | O valor decodificado do log do primeiro run é igual ao ID da conta. |
| Impacto | O ID não é senha nem dá acesso, mas o projeto se propõe a não publicá-lo, e o README dizia que ele saía mascarado. |
| Correção | Mascarar o ID da role e mostrar só o ARN. |

### Decisões documentadas (não são bugs)

- Sem quatro olhos e sem MFA; o token vale até vencer; o papel alcança todos os clientes; a chave de idempotência é global (ADR 0013).
- A sessão dura enquanto a aba estiver aberta, até 10 horas (README).

---

## SEÇÃO C — Riscos de dívida técnica

| ID | Severidade | Problema | Evidência | Correção |
|---|---|---|---|---|
| DEBT-017 | Baixa, antes do deploy | Os cabeçalhos de segurança só existem no nginx, e na AWS a página sai do CloudFront. A CSP também não limita para onde um script pode enviar dados | `frontend/nginx.conf:7-9`; um `fetch` para outra origem foi permitido | Função do CloudFront com `default-src 'self'` e HSTS; HTTPS obrigatório |
| DEBT-018 | Baixa, antes do deploy · Inspeção | A role que apaga tudo sem aprovação lê o estado do Terraform, onde ficarão as senhas geradas. O comentário da role diz que ela não lê segredos | `infra/bootstrap/teardown-role.tf:110-111,210-221` | Manter as senhas fora do estado onde o provider aceitar; no resto, registrar o limite e expirar versões antigas |
| DEBT-019 | Baixa, antes do deploy · Risco potencial | O trace do Playwright guarda o que foi digitado. Publicado depois de uma falha na AWS, levaria senhas reais | `frontend/playwright.config.ts:18` | Desligar o trace nesse teste e publicar só as imagens |
| DEBT-020 | Baixa, antes do deploy | Keycloak exposto além do necessário: `master` sem limite de tentativas, login direto pelo `admin-cli`, volta do login para `localhost` e para qualquer caminho, logins com sucesso sem registro | `keycloak/core-banking-realm.json:49-52`; 7 senhas erradas do `admin` seguidas da certa, aceita | Ajustar o realm; no CloudFront, liberar só `/auth/realms/core-banking/*` e `/auth/resources/*` |
| DEBT-021 | Baixa | O refresh token do frontend pode ser reutilizado: o mesmo funcionou 3 vezes | realm sem `revokeRefreshToken` | Rotação, depois de unificar os dois caminhos de renovação da página. Sem isso, duas renovações simultâneas derrubariam a sessão |
| DEBT-022 | Baixa | Respostas com dados pessoais sem `Cache-Control` | `src/Hosts/CoreBanking.Api/Reports/ReportEndpoints.cs:42` | `no-store` nas duas APIs |
| DEBT-023 | Baixa | Alertas do Dependabot desligados, job `infra` não obrigatório e ECR sem scan | Configuração do GitHub; `infra/bootstrap/ecr.tf` | Ligar os três |
| DEBT-024 | Baixa | O login da API podia apagar contas, clientes, o calendário e contratos. O código só apaga chaves vencidas | `20261224125407_AddLedgerWriterRole.cs:21`, `20261224052744_AddCreditWriterRole.cs:20` | Tirar o `DELETE` do schema |
| DEBT-025 | Baixa | Frases imprecisas: permissão de apagar, alcance das roles da AWS e "só um cliente grava". A falta de limite de requisições não estava documentada | README linhas 90 e 534; ADR 0013 linha 57 | Ajustar o texto |

---

## SEÇÃO D — Testes ausentes

| Cenário | Situação |
|---|---|
| Uma rota de escrita criada sem política ficaria aberta ao `analyst`, e os testes listavam as rotas à mão | Coberto: `EveryWriteRoute_DeclaresItsPolicy`, nos dois hosts |
| Usuário no log de leituras e recusas | Coberto (BUG-018) |
| Permissão de apagar do login da API | Coberto (DEBT-024) |

---

## Checklist de segurança

As 14 falhas do checklist da fase 3, da mais grave à menos grave neste projeto. A situação é a do commit auditado.

| Falha | Vulnerável? | Evidência |
|---|---|---|
| Banco aberto, SQL com texto do usuário, bucket público, upload livre | **Em parte** (DEBT-018 e DEBT-024) | Lançamentos protegidos por `DENY`. Busca parametrizada em `EfCustomerRepository.cs:49`. Bucket do estado bloqueado ao público. Upload só de CSV, até 5 MB (`ReconciliationEndpoints.cs:18`). Row Level Security não se aplica: é SQL Server, sem acesso direto do navegador |
| Chave secreta no navegador | Não | O bundle não tem segredo, e o `frontend/config.template.json` só tem endereços. Risco futuro no DEBT-019 |
| Login sem limite de tentativas | Não para os usuários; **sim** para o `master` (DEBT-020) | `keycloak/core-banking-realm.json:12-15`: depois de 6 erros, a senha certa foi recusada. Não há login por código |
| Rota sem o servidor checar o papel | Não | Rotas testadas sem token e com os 4 papéis; `AuthServiceCollectionExtensions.cs:61` |
| Virar supervisor pela requisição | Não | Token com o papel alterado: `401`. O realm não permite cadastro |
| Dado de outro usuário trocando o ID | Não se aplica | O back office vê todos os clientes por decisão (ADR 0013). O CPF sai mascarado (`CustomerListView.cs:22`) |
| Texto do usuário exibido sem limpar | Não | HTML no nome do cliente apareceu como texto; script inline bloqueado (`frontend/nginx.conf:7`) |
| Segredo no Git | Não | O histórico só tem os arquivos `.example`, com valores fictícios |
| Quantidade negativa, zero ou absurda | Não | `JournalEntry.cs:101`, `Money.cs:24` |
| Total calculado no cliente | Não | `LoanContract.cs:88,159` |
| Uso simultâneo sem proteção | Não | `EfIdempotencyStore.cs:18`, `AccountConfiguration.cs:40` |
| Pagamento confirmado sem assinatura; recurso pago só na tela; IA | Não se aplica | Não existem no projeto |

**A conferir fora do código:** se o e-mail do orçamento chega. O root da conta tem MFA e nenhuma chave de acesso.

---

## SEÇÃO E — Plano de correção e evolução

- **Antes do deploy (feito):** BUG-018, BUG-019, DEBT-022 a DEBT-025 e a parte do realm no DEBT-020.
- **Junto com o deploy:** DEBT-017, DEBT-018, DEBT-019 e o bloqueio do realm `master`, seguidos de uma revisão curta de segurança do Terraform e do workflow antes de criar os recursos.
- **Aceito:** DEBT-021. O token fica só na memória e deixa de valer no logout.

---

## SEÇÃO F — Conclusão

O login e os papéis resistiram às provas, e a base financeira continua íntegra. O problema que importava era de rastro: o sistema protegia o CPF, mas não registrava quem o lia. Os riscos que restam dependem da infraestrutura do deploy, que ainda não existe, e estão anotados como requisitos dela.

---

## Apêndice — Provas

Na stack isolada, com tokens reais:

- **Papéis:** cada rota sem token e com cada um dos papéis. Só `/health`, `/health/ready` e a documentação da API respondem sem token.
- **Tokens recusados (`401`):** papel alterado, `alg: none`, ID token, refresh token, emitido para outra API e vencido há mais de 5 minutos.
- **Entradas:** valores zero, negativos, com 3 casas e enormes; nomes de relatório com `../`; busca com `%` e `' OR 1=1--`; HTML no nome e na referência.
- **CORS:** só a origem configurada recebe permissão.
- **Banco:** com o login da API, `UPDATE` e `DELETE` em lançamentos e partidas, e `ALTER TABLE`, negados. O login do Keycloak não abre os outros bancos.

---

## Adendo — Revisão do deploy, antes da sessão na AWS

**Data:** 2026-12-29. **Escopo:** `infra/aws`, as mudanças em `infra/bootstrap`, o workflow `aws-deploy.yml` e as CAs do RDS nas imagens. Nada foi criado na conta. A revisão é do próprio autor, sem segunda pessoa; uma revisão automática dos commits trouxe os pontos do npm e do load balancer, e um agente de IA que não participou da escrita revisou o PR e trouxe os quatro últimos da tabela.

**Como foi conferido**
- `terraform apply` e `destroy` num emulador (Floci). O emulador não tem o VPC origin do CloudFront: os outros 76 recursos foram testados com uma origem comum no lugar dele;
- `terraform plan` contra a conta real, só leitura: 77 a criar, sem erro nem aviso;
- as chamadas que o Terraform fez no emulador, simuladas contra as permissões das duas roles, e as do VPC origin, contra as políticas novas;
- o sistema com TLS verificado no banco e no broker, com uma CA de teste.

**Problemas encontrados e corrigidos**

| Problema | Efeito na sessão | Correção | Prova |
|---|---|---|---|
| A role de deploy não podia criar as funções do CloudFront: a ação não aceita limite por nome | O `deploy` falharia | Permitida só com a tag do projeto | Simulação: com a tag, permitido; com outra ou sem tag, negado |
| A role da salvaguarda não podia listar as versões de um segredo | A destruição automática falharia, e os recursos continuariam gerando custo | Permissão acrescentada | Simulação: permitido; ler o segredo continua negado |
| `terraform destroy` mostra o ID interno das roles, de onde se calcula o ID da conta (BUG-019) | Vazamento no log público | O plano é salvo sem ser mostrado e depois aplicado | Emulador: 3 ocorrências antes, 0 depois |
| Uma consulta recusada na conferência final contava como "nada sobrou" | Custo escondido | O script falha quando a consulta falha | Testado com um broker esquecido e com uma consulta recusada |
| Se a AWS devolvesse o tipo do broker em maiúsculas, um segundo `apply` recriaria o broker | Cerca de 20 minutos perdidos | A diferença é ignorada | Emulador: segundo `plan` sem mudanças |
| O `npm ci` rodava no job com a credencial da AWS | Um pacote npm malicioso poderia usá-la | A construção da página e o teste das telas rodam em jobs sem acesso à AWS. O teste recebe cifrada a senha de um usuário de demonstração | `actionlint`; conferir no primeiro run |
| O load balancer tinha endereço público, e as senhas de login chegavam a ele em HTTP | Tráfego sem cifra entre endereços públicos | Load balancer interno, ligado ao CloudFront por um VPC origin. O cabeçalho secreto, que ficava no estado, deixou de existir | `plan` na conta real e simulação das permissões; conferir na sessão |
| Se a destruição falhasse, o script parava antes de apagar as imagens e de conferir o que sobrou | Custo escondido | As duas etapas rodam sempre, e o script falha no fim | Testado com uma destruição que falha |
| O worker também lista o bucket, e o plano só previa gravar | O relatório falharia | `s3:ListBucket` na role do worker | Leitura do código (`S3ReportStore`) |
| A role de deploy não tinha `ec2:GetSecurityGroupsForVpc`, que a AWS pode exigir ao criar um load balancer | O `deploy` poderia falhar, com o banco e o broker já criados | Permissão acrescentada, só de leitura | Simulação: permitido; conferir na sessão |
| A falta do segredo `SCREENS_KEY` só aparecia depois de tudo criado | O `deploy` falharia no fim | Conferida no primeiro passo | `actionlint`; conferir no primeiro run |
| O workflow esperava o Keycloak por 5 minutos, e o serviço tem 10 para iniciar | O `deploy` poderia falhar com o Keycloak ainda subindo | Espera de 10 minutos. O prazo do VPC origin também subiu, de 15 para 30 | Conferir na sessão |
| Um `deploy` interrompido deixa a trava do estado presa | A destruição falharia, e os recursos continuariam gerando custo | Recuperação descrita no README | Reproduzido com um `apply` interrompido: a destruição falhou com a trava e passou depois do `force-unlock` |

**TLS:** com a CA certa, o `db-init`, os migrators, as duas APIs e o Keycloak conectaram. Com as CAs do RDS, que não assinaram aquele servidor, todos recusaram a conexão.

**Limites aceitos:** HTTP entre o CloudFront e o load balancer, por conexão privada da AWS, e, por causa dele, cookies do Keycloak sem `Secure`; a senha do broker no estado; tarefas com endereço público, para dispensar o NAT, mas sem porta aberta para a internet.

**O que só a sessão prova:** o VPC origin, inclusive se o grupo de segurança que a AWS cria para ele some a tempo de apagar a VPC; as permissões com os serviços reais; o tempo de criação, o Keycloak criando as tabelas no `db.t3.micro` e a conexão com o certificado do RDS.

**O que a sessão mostrou (2026-12-30):** o sistema subiu e passou no `aws-smoke` (4 de 4), e nada da sessão sobrou na conta. Tudo o que estava em aberto acima funcionou, menos duas permissões:

| Problema | Efeito | Correção | Prova |
|---|---|---|---|
| A role de deploy não tinha `ec2:ValidateSecurityGroupQuotasForInterface`, que a AWS exige ao criar um load balancer | O primeiro `deploy` parou, com o banco e o broker já criados | Permissão acrescentada, só de leitura | O segundo `deploy` continuou de onde o primeiro parou e terminou |
| As duas roles não podiam apagar o broker: o Amazon MQ testa `ec2:DeleteNetworkInterfacePermission` em qualquer recurso e sem informar o serviço | O `destroy` deixou o broker ligado, e a salvaguarda também deixaria | Ação permitida nas duas roles, com `ec2:DeleteVpcEndpoints`, que a AWS também lista | A salvaguarda apagou o broker e o resto da rede, com a role dela |
