---
version: alpha
name: Core Bancário
description: Ferramenta interna de contabilidade. Densa, sóbria e legível.
colors:
  primary: "#1F4B43"
  primary-hover: "#173A34"
  on-primary: "#FFFFFF"
  background: "#FFFFFF"
  surface: "#F3F5F4"
  selected: "#E6EEEC"
  text: "#17201E"
  text-muted: "#55615E"
  border: "#D9DEDC"
  border-control: "#7C8784"
  ok: "#1B6B3A"
  ok-surface: "#EEF5F0"
  atencao: "#8A5300"
  atencao-surface: "#FBF5EA"
  erro: "#A32020"
  erro-surface: "#FBEEEE"
typography:
  titulo:
    fontFamily: IBM Plex Sans
    fontSize: 20px
    fontWeight: 600
    lineHeight: 1.3
  subtitulo:
    fontFamily: IBM Plex Sans
    fontSize: 16px
    fontWeight: 600
    lineHeight: 1.35
  corpo:
    fontFamily: IBM Plex Sans
    fontSize: 14px
    fontWeight: 400
    lineHeight: 1.45
  rotulo:
    fontFamily: IBM Plex Sans
    fontSize: 12px
    fontWeight: 500
    lineHeight: 1.4
  codigo:
    fontFamily: IBM Plex Mono
    fontSize: 13px
    fontWeight: 400
    lineHeight: 1.45
rounded:
  controle: 4px
spacing:
  minimo: 4px
  celula: 8px
  grupo: 16px
  bloco: 24px
components:
  barra-superior:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.text}"
    typography: "{typography.corpo}"
    height: 48px
  link-atual:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.primary}"
  button-primary:
    backgroundColor: "{colors.primary}"
    textColor: "{colors.on-primary}"
    typography: "{typography.corpo}"
    rounded: "{rounded.controle}"
    height: 32px
  button-primary-hover:
    backgroundColor: "{colors.primary-hover}"
    textColor: "{colors.on-primary}"
  button-outline:
    backgroundColor: "{colors.background}"
    textColor: "{colors.text}"
    rounded: "{rounded.controle}"
    height: 32px
  tabela:
    backgroundColor: "{colors.background}"
    textColor: "{colors.text}"
    typography: "{typography.corpo}"
  tabela-cabecalho:
    backgroundColor: "{colors.surface}"
    textColor: "{colors.text-muted}"
    typography: "{typography.rotulo}"
  divisoria:
    backgroundColor: "{colors.border}"
    height: 1px
  contorno-controle:
    backgroundColor: "{colors.border-control}"
    width: 1px
  linha-selecionada:
    backgroundColor: "{colors.selected}"
    textColor: "{colors.text}"
  status-conciliado:
    backgroundColor: "{colors.ok-surface}"
    textColor: "{colors.ok}"
    typography: "{typography.rotulo}"
  status-falta:
    backgroundColor: "{colors.atencao-surface}"
    textColor: "{colors.atencao}"
    typography: "{typography.rotulo}"
  status-divergente:
    backgroundColor: "{colors.erro-surface}"
    textColor: "{colors.erro}"
    typography: "{typography.rotulo}"
---

# Design System: Core Bancário

## Overview

**O livro-razão na mesa.** Quem usa é um analista que confere lançamentos o dia todo, num monitor de escritório, com luz de dia. A tela é uma página de razão bem composta: papel branco, linhas finas, números alinhados e uma única cor de tinta. Ela mostra dados, não decoração.

A interface usa padrões conhecidos (barra superior, abas, tabela, painel de detalhe) para que ninguém precise aprendê-la. O cuidado aparece no alinhamento, na densidade e no texto.

- Só tema claro.
- Uma cor de destaque, usada para agir e para dizer onde você está.
- Densidade alta, com o respiro entre blocos e não entre linhas.

## Colors

- **Verde-tinta** (`primary`): ação principal, link, item atual da navegação e anel de foco. Nunca como enfeite.
- **Papel** (`background`) e **margem** (`surface`): conteúdo em branco; barra superior e cabeçalho de tabela no segundo tom.
- **Texto** (`text`) e **texto de apoio** (`text-muted`): os dois passam de 4,5:1 sobre papel e sobre margem.
- **Linha** (`border`): separa. **Linha de controle** (`border-control`): contorna botão e campo com pelo menos 3:1 (WCAG 1.4.11).
- **Status:** `ok` (Conciliado), `atencao` (Falta no razão, Falta no extrato) e `erro` (Valor divergente, falhas), cada um sobre o próprio fundo claro.

**A cor confirma, o texto informa.** Todo status tem rótulo escrito; em preto e branco, a tela continua dizendo a mesma coisa.

## Typography

IBM Plex Sans em tudo, servida pelo próprio site. IBM Plex Mono só para o que se copia e compara caractere a caractere: referência, id do lançamento e código de rastreio.

- **Título** (20px, 600): um por tela, no `h1`.
- **Subtítulo** (16px, 600): título do painel e dos estados de vazio e erro.
- **Corpo** (14px, 400): texto, tabela e controles.
- **Rótulo** (12px, 500): cabeçalho de tabela e etiqueta de status. É o menor tamanho permitido.

Tamanhos fixos, sem escala fluida. Texto corrido até 70 caracteres por linha.

## Layout

- Barra superior de 48px com marca, navegação, usuário e "Sair"; o conteúdo ocupa a largura toda, com 24px de margem (16px abaixo de 640px).
- Espaços: 4px dentro de um controle, 8px na célula, 16px entre controles de um grupo, 24px entre blocos.
- **640px:** abaixo disso, os links vão para um menu e o detalhe vira tela própria.
- **900px:** abaixo disso, a tabela mantém só as colunas de achar; as de entender ficam no painel.
- Em 375px, só a tabela pode rolar na horizontal. A página, nunca.

## Elevation & Depth

Sem sombra no conteúdo: a separação vem da linha e do segundo tom. Só o que flutua sobre a página (menu, diálogo) tem sombra, curta e suave.

## Shapes

Cantos de 4px em botão, campo, etiqueta e menu. Tabela, barra e painel têm canto reto.

## Components

- **Botão:** 32px de altura. Primário preenchido para a ação da tela, no máximo um por tela; os demais com contorno.
- **Navegação:** o item atual tem peso 600, a cor `primary` e uma linha de 2px embaixo, além do `aria-current`.
- **Foco:** anel de 2px em `primary`, afastado 2px. Vale para todo elemento que recebe foco; na linha da tabela, o anel fica por dentro.
- **Tabela:** linha de 32px, cabeçalho no segundo tom, separação por linha fina, sem zebra. Seleção com fundo `selected`.
- **Valores:** à direita, com `tabular-nums`, no formato `pt-BR` em BRL. Diferença leva sinal (`+` ou `−`); o lado ausente é um travessão.
- **Carregando:** esqueleto com o formato do que vem, sem rodinha no meio da tela.
- **Vazio e erro:** subtítulo que diz o que houve, a saída quando existe e, no erro, o código de rastreio em mono.

## Do's and Don'ts

- **Do** alinhar valores à direita, com o mesmo número de casas.
- **Do** escrever o status por extenso.
- **Do** manter o foco visível e previsível: ele nunca some nem pula sozinho.
- **Don't** usar cor, fonte ou espaço fora dos tokens.
- **Don't** usar degradê, cartão dentro de cartão, número animado nem ícone sem rótulo.
- **Don't** usar movimento além da transição curta de estado (150ms), e nenhuma para quem pede menos movimento.
