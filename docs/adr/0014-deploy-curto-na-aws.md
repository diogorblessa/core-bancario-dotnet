# 0014 — Deploy curto na AWS, com serviços gerenciados, criado e apagado pelo GitHub Actions

- **Status:** Aceito
- **Data:** 2026-12-30

## Contexto

O projeto roda inteiro na máquina local. A fase 4 pedia provar que ele também roda na AWS, com endereço público, login e HTTPS, numa conta pessoal e com pouco dinheiro. Ninguém usa o sistema no dia a dia, então mantê-lo no ar só geraria custo e uma superfície de ataque para cuidar.

O emulador local ([ADR 0003](0003-floci-como-emulador-de-aws.md)) não reproduz as permissões da AWS nem todos os serviços. Só a conta real mostra se o desenho funciona.

## Decisão

**O sistema vai para a AWS em sessões de poucas horas. O GitHub Actions cria tudo com Terraform, testa e apaga. Entre uma sessão e outra, só fica na conta o que prepara a próxima.**

- **Serviços gerenciados:** CloudFront, load balancer interno, ECS Fargate, RDS SQL Server Express, Amazon MQ com RabbitMQ, S3 e Secrets Manager. O desenho está no [guia da AWS](../aws/README.md#sessão-na-aws).
- **Uma entrada só:** o CloudFront alcança o load balancer por uma conexão privada (VPC origin). O load balancer, o banco e o broker ficam em sub-redes sem rota para a internet.
- **Sem chave guardada:** o GitHub Actions entra na conta por OIDC. A role que cria exige aprovação. A da salvaguarda só lê e apaga.
- **Fim garantido:** uma salvaguarda apaga tudo 4 horas depois do deploy, mesmo que ele falhe. O script de destruição consulta os serviços mais caros direto na AWS e falha se sobrar algum.
- **Custo vigiado antes de existir:** o orçamento de US$ 10 por mês, com alertas em US$ 5, 8 e 10, foi o primeiro recurso criado. Ele avisa, mas não bloqueia o gasto.
- **Ensaio antes:** o mesmo desenho roda na máquina, num endereço só e com as versões de banco e de broker oferecidas na AWS.

## Alternativas consideradas

- **Só o S3 na AWS:** custaria centavos, mas deixaria de fora rede, permissões, containers e banco gerenciado, que são a parte difícil.
- **Uma máquina EC2 com o compose:** uns US$ 2,20 por dia e quase nada para mudar. Mas seria o mesmo ambiente local em outra máquina. E o compose usa o SQL Server Developer, cuja licença não permite produção.
- **Ambiente permanente:** daria um endereço para visitar a qualquer hora. Custaria uns US$ 7 por dia no desenho atual e pediria monitoramento, backup e correções de segurança. O vídeo e as imagens mostram o mesmo resultado sem isso.
- **NAT Gateway, com as tarefas em sub-redes privadas:** é o desenho comum em produção. Acrescenta um custo fixo por hora só para as tarefas saírem para a internet.
- **Load balancer público:** foi o primeiro desenho. O trecho entre o CloudFront e ele passaria pela internet em HTTP, com as senhas de login. A troca pelo VPC origin veio antes de criar qualquer recurso ([auditoria da fase 4](../auditoria/2026-12-29-auditoria-fase-4.md), Adendo).
- **CDK em C#:** a mesma linguagem do projeto. Mas ele cria recursos que não aparecem no código, e aqui o objetivo era enxergar cada um.
- **Deploy da máquina local:** mais simples, mas com a credencial de administrador e sem o registro de cada execução.

## Consequências

**O que a sessão de 30/12/2026 mostrou**

- O sistema inteiro subiu, com a carteira fictícia, um extrato e um relatório. O teste das quatro telas passou no endereço público.
- **Duas permissões faltavam, apesar do ensaio e da simulação.** Sem a primeira, o deploy parou ao criar o load balancer. Sem a segunda, o `destroy` deixou o broker ligado, e a salvaguarda também deixaria. Corrigidas as duas, a salvaguarda apagou o resto.
- A correção tem um preço: as duas roles podem apagar interfaces de rede e endpoints da conta inteira. Por isso a conta deve ser só deste projeto.

**Custo**

| | Valor |
|---|---|
| Estimativa por hora, pelos preços de tabela | US$ 0,30 |
| Tempo com recursos ligados, do primeiro criado ao último apagado | cerca de 2h20 |
| Estimativa da sessão | até US$ 0,70 |
| Custo real | ainda não disponível em 30/12/2026 |

A AWS leva pelo menos um dia para mostrar o custo. O valor real entra nesta tabela quando aparecer.

**O que fica na conta:** o orçamento, o bucket com o estado do Terraform, os repositórios de imagens vazios e as permissões do GitHub Actions. O bucket é o único que pode custar algo, na casa dos centavos.

**Limites aceitos**

- **As tarefas do ECS têm IP público,** para sair para a internet sem NAT. As regras de rede só deixam entrar o que vem do load balancer.
- **HTTP entre o CloudFront e o load balancer,** dentro da rede da AWS. HTTPS nesse trecho exigiria um domínio próprio. Por causa disso, o Keycloak grava os cookies de login sem o atributo `Secure`.
- **A senha do broker fica no estado do Terraform,** porque o provider não aceita outra forma. O bucket é privado e criptografado, a senha muda a cada sessão, e as versões antigas expiram em 7 dias.
- **Sem alta disponibilidade nem backup:** um banco, um broker e dados que podem ser gerados de novo.
- **Cancelar a execução do deploy desliga a salvaguarda dela.** Nesse caso, é preciso disparar o `destroy`.

**Para repetir:** comece pelo [ensaio local](../aws/README.md#ensaio-local-do-deploy) e siga para a [sessão na AWS](../aws/README.md#sessão-na-aws). Um ambiente permanente pediria outra decisão, a começar por domínio próprio, NAT ou endpoints privados, e backup.
