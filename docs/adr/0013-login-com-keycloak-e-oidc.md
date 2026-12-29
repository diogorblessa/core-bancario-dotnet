# 0013 — Login com Keycloak e OIDC, papéis nas duas APIs e token só em memória no navegador

- **Status:** Aceito
- **Data:** 2026-12-24

## Contexto

Até a fase 3, as duas APIs não pediam login. Era um não objetivo declarado do projeto: quem alcançava a porta fechava períodos, estornava lançamentos e listava o CPF de todos os clientes no `GET /loans`. A única barreira era publicar as portas só no `127.0.0.1` ([auditoria da fase 3](../auditoria/2026-12-23-auditoria-fase-3.md), "Decisões documentadas").

A fase 4 traz uma tela de back office e um deploy curto na AWS, com endereço público. As duas coisas precisam saber quem está chamando e o que essa pessoa ou máquina pode fazer.

Quem chama as APIs:

- pessoas, pelo navegador: analista e supervisor;
- o worker do relatório regulatório, que lê os contratos com o CPF completo;
- as ferramentas de linha de comando (carteira fictícia e gerador de extrato), que gravam ou leem sem uma pessoa logada.

## Decisão

**Este ADR revoga o não objetivo "sem autenticação". As duas APIs exigem um access token emitido pelo Keycloak (OpenID Connect) e decidem pelo papel que vem nele.**

- **Provedor:** Keycloak, no compose e na AWS, com o mesmo realm (`core-banking`). As APIs não guardam senha nem sessão. Elas baixam as chaves públicas do Keycloak e conferem em cada token a assinatura, o emissor (`iss`), a audiência (`aud`) e a validade (`exp`).
- **Pessoas:** Authorization Code com PKCE. A SPA é um cliente público, sem segredo, e guarda o token só na memória da página.
- **Máquinas:** client credentials, com um cliente confidencial para cada uso. O `ClientCredentialsHandler` pede o token, reusa até 60 s antes de vencer e faz um pedido por vez.
- **Uma audiência por API:** `core-banking-api` e `reconciliation-service`. O token do worker só leva a primeira, então a conciliação o recusa.
- **Fechado por padrão:** a política `Read`, que pede qualquer um dos quatro papéis, é a `FallbackPolicy`. Uma rota nova sem nenhuma política ainda exige token e papel. Só o `/health`, o `/health/ready` e a documentação da API, quando ligada, são anônimos.
- **Políticas com nome de ação:** as rotas pedem `Write` ou `ClosePeriod`, e um lugar só (`AddCoreBankingAuth`, no projeto `CoreBanking.Hosting`) diz qual papel tem cada uma.

| Rota | `analyst` | `supervisor` | `operator` | `reporting` |
|---|---|---|---|---|
| Leituras do ledger e da conciliação | sim | sim | sim | sim |
| `GET /loans` (CPF completo) | não | não | não | sim |
| `POST /periods/{yyyy-MM}/close` | não | sim | não | não |
| Demais escritas do ledger e do crédito, e `POST /statements` | não | não | sim | não |

- **Quem vê o CPF completo:** o worker, no `GET /loans`, porque o arquivo regulatório exige os 11 dígitos. O download do arquivo, que entra com a tela de relatórios, será só do supervisor.
- **Recusas com o mesmo formato dos outros erros:** `401 auth.unauthenticated` (sem token ou token inválido) e `403 auth.forbidden` (token válido, papel errado), em ProblemDetails.
- **Rastro:** cada requisição autenticada, aceita ou recusada, gera uma linha de log com o método, o caminho, o status, o `UserId` (`sub`) e o `ClientId` (`azp`). Quando um token é recusado, o corpo da resposta não diz o motivo: o header `WWW-Authenticate` traz um resumo, como manda o padrão do OAuth, e o log traz o erro completo.

## Alternativas consideradas

- **BFF (backend for frontend):** um servidor entre o navegador e as APIs guarda o token e dá ao navegador só um cookie de sessão. É a opção mais forte contra XSS, porque o token nunca chega ao navegador. Custa mais um servidor para manter e proteção contra CSRF. Com o token em memória, um script injetado ainda pode usar o token enquanto a página está aberta, mas não o encontra depois num armazenamento. Para dados reais de clientes, o BFF seria a escolha.
- **Token no `localStorage`:** sobrevive ao F5, mas fica ao alcance de qualquer script da página, inclusive depois que o usuário fecha a aba.
- **Amazon Cognito na AWS:** menos um serviço para rodar. Mas o access token dele não traz `aud`, e os papéis vêm em outro claim (`cognito:groups`). O código local e o da AWS seriam diferentes, e a diferença só apareceria no deploy.
- **ASP.NET Core Identity:** login e senhas dentro da própria API. As duas APIs dividiriam o cadastro de usuários, e faltaria um emissor de tokens para as máquinas.
- **Chave de API para as máquinas:** mais simples, mas é um segredo que não vence e que viaja em toda chamada. Com client credentials, o segredo só vai ao Keycloak, e o que viaja vale 5 minutos.
- **Biblioteca para o client credentials:** o handler próprio tem menos de 100 linhas, e a regra que importa (quando renovar) fica à vista e testada.

## Consequências

- **O Keycloak vira dependência das APIs.** Uma API que já baixou as chaves continua conferindo tokens com ele fora do ar, mas ninguém recebe um token novo. Uma API que sobe antes dele responde `401` até conseguir baixar as chaves e se recupera sozinha.
- **Um token não é revogado antes de vencer.** Ele vale 5 minutos, mais os 5 minutos de tolerância de relógio, que são o padrão do .NET. Tirar o papel de um usuário só tem efeito no próximo token.
- **Sem quatro olhos (maker-checker):** o supervisor fecha um período sozinho, sem a aprovação de uma segunda pessoa. Num banco, uma ação sem volta pediria as duas.
- **Sem MFA, recuperação de senha nem cadastro de usuários.** O Keycloak oferece os três, mas o realm de demonstração não os configura.
- **O papel vale para tudo:** o `operator` movimenta qualquer conta. É o certo para um back office. Um cliente final acessando a própria conta exigiria conferir o dono em cada rota.
- **O cliente de operações acumula `operator` e `supervisor`,** porque a carteira fictícia lança e fecha períodos. Fora de uma demonstração, seriam dois clientes.
- **A chave de idempotência continua global.** O [ADR 0007](0007-idempotencia-por-chave-na-mesma-transacao.md) previa combiná-la com o cliente autenticado. Hoje só um cliente grava lançamentos, o `core-banking-operations`. O frontend usa a chave apenas no fechamento de período, com um UUID. Um segundo cliente que grave lançamentos torna a mudança necessária.
- **Nenhum teste de integração depende do Keycloak.** Os testes assinam os próprios tokens com uma chave criada no processo, e o CI faz um fluxo com um token real no compose.
