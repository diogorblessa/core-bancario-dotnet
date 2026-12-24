# Product

<!-- impeccable:product-schema 1 -->

## Platform

web

## Stack

React, TypeScript e Vite em `frontend/`, com shadcn/ui (Base UI) e Tailwind CSS. A tela consome duas APIs .NET (razão e conciliação) e o login é do Keycloak (OIDC).

## Users

- **Analista de back office:** confere lançamentos o dia todo, num monitor de escritório, com as mãos no teclado. O trabalho principal é achar e entender as divergências da conciliação em poucos segundos.
- **Supervisor:** faz o mesmo e também fecha o período contábil e baixa o relatório regulatório.

## Product Purpose

Mostrar o que o core bancário registrou e o que o extrato externo trouxe, para que uma pessoa ache e explique cada diferença. Deu certo quando o analista abre a data, percorre as divergências sem tirar a mão do teclado e sabe o motivo de cada uma sem abrir outra ferramenta.

## Operating Context

- O extrato de um dia chega na manhã seguinte, então a conciliação abre no dia anterior.
- Um endereço (URL) reproduz a tela: data, filtro e item. Serve para recarregar, voltar e mandar a um colega.
- As telas são Conciliação, Saldo e extrato, Relatórios e Períodos. Depósitos, transferências, estornos, cadastro e envio do extrato continuam pela API.

## Capabilities and Constraints

- A única escrita do frontend é o fechamento de período, só para o supervisor. Esconder o botão é conveniência; quem recusa é a API, com 403.
- Todo valor é calculado pela API em `decimal`. A tela só formata: não soma nem subtrai dinheiro.
- O CPF aparece sempre mascarado nas telas.
- Datas e "ontem" seguem o fuso de São Paulo, seja qual for o do navegador.
- O token fica só em memória. Ao recarregar, a sessão volta pelo Keycloak sem pedir senha.
- Vocabulário fixo: Conciliado, Falta no razão, Falta no extrato, Valor divergente; razão (o livro contábil) e extrato (o arquivo externo); período Aberto ou Fechado; papéis Analista e Supervisor.

## Brand Commitments

- Nome: Core Bancário.
- Voz: português do Brasil, frases curtas, sem exclamação. O erro diz o que houve e, quando existe, o código de rastreio.
- Projeto de portfólio, com pessoas e dados fictícios. Não há clientes, depoimentos nem números de uso a citar.

## Product Principles

1. O dado vem antes da moldura: o que não ajuda a achar ou entender um lançamento sai da tela.
2. Teclado primeiro: todo trabalho repetido se faz sem mouse, com o foco sempre visível.
3. Texto antes de cor: status, sinal e erro se leem sem depender da cor.
4. A tela diz a verdade sobre o próprio estado: carregando, vazio e erro são telas prontas, não sobras.

## Accessibility & Inclusion

WCAG 2.2 nível AA: conferida com axe em 375, 768 e 1440 px, mais teclado e foco à mão.
