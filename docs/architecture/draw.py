#!/usr/bin/env python3
"""Desenha o banner e os mapas da documentação em SVG. Este script é a fonte: ao mudar o sistema, mude aqui e
rode docs/architecture/render.sh, que grava os PNG desta pasta. Uso: python3 draw.py <pasta dos SVG>

Uma cor por papel nas caixas (C) e uma por fluxo nas setas (FLOW). Os ícones são do Lucide (licença ISC)."""
import html
import os
import sys

LUCIDE = {
    "database": '<ellipse cx="12" cy="5" rx="9" ry="3"/><path d="M3 5v14a9 3 0 0 0 18 0V5"/><path d="M3 12a9 3 0 0 0 18 0"/>',
    "queue": '<path d="M8 6h13M8 12h13M8 18h13M3 6h.01M3 12h.01M3 18h.01"/>',
    "folder": '<path d="M4 20h16a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.7-.9l-.8-1.2A2 2 0 0 0 7.9 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2Z"/>',
    "key": '<path d="m15.5 7.5 2.3 2.3a1 1 0 0 0 1.4 0l2.1-2.1a1 1 0 0 0 0-1.4L19 4"/><path d="m21 2-9.6 9.6"/><circle cx="7.5" cy="15.5" r="5.5"/>',
    "monitor": '<rect width="20" height="14" x="2" y="3" rx="2"/><path d="M8 21h8M12 17v4"/>',
    "terminal": '<path d="m4 17 6-6-6-6"/><path d="M12 19h8"/>',
    "clock": '<circle cx="12" cy="12" r="10"/><path d="M12 6v6l4 2"/>',
    "globe": '<circle cx="12" cy="12" r="10"/><path d="M2 12h20M12 2a15.3 15.3 0 0 1 4 10 15.3 15.3 0 0 1-4 10 15.3 15.3 0 0 1-4-10 15.3 15.3 0 0 1 4-10z"/>',
    "shield": '<path d="M20 13c0 5-3.5 7.5-7.7 9a1 1 0 0 1-.7 0C7.5 20.5 4 18 4 13V6a1 1 0 0 1 1-1c2 0 4.5-1.2 6.2-2.7a1.2 1.2 0 0 1 1.6 0C14.5 3.8 17 5 19 5a1 1 0 0 1 1 1z"/>',
    "box": '<path d="M21 8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16Z"/><path d="m3.3 7 8.7 5 8.7-5M12 22V12"/>',
    "branch": '<path d="M6 3v12"/><circle cx="18" cy="6" r="3"/><circle cx="6" cy="18" r="3"/><path d="M18 9a9 9 0 0 1-9 9"/>',
    "file": '<path d="M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7Z"/><path d="M14 2v4a2 2 0 0 0 2 2h4M10 13H8M16 17H8M16 13h-2"/>',
    "scale": '<path d="m16 16 3-8 3 8c-.87.65-1.92 1-3 1s-2.13-.35-3-1ZM2 16l3-8 3 8c-.87.65-1.92 1-3 1s-2.13-.35-3-1ZM7 21h10M12 3v18M3 7h2c2 0 5-1 7-2 2 1 5 2 7 2h2"/>',
}
# fora do sistema, código do projeto, banco, fila, arquivos, identidade
C = dict(out="#4A5866", app="#1F4B43", db="#A8434F", queue="#A85A12", files="#2A6593", auth="#65549E")
FLOW = dict(http="#1F4B43", login="#65549E", db="#A8434F", event="#A85A12", files="#2A6593")
INK, MUTED, BG, SAND = "#17201E", "#55615E", "#FBFAF7", "#8C6A43"
FONT = "'Segoe UI', system-ui, sans-serif"
W, H = 240, 72


def text(x, y, value, size, color=INK, weight=400, anchor="start"):
    return (f'<text x="{x}" y="{y}" font-size="{size}" font-weight="{weight}" fill="{color}" '
            f'text-anchor="{anchor}">{html.escape(value)}</text>')


def glyph(name, x, y, size, color):
    return (f'<g transform="translate({x},{y}) scale({size / 24})" fill="none" stroke="{color}" stroke-width="2" '
            f'stroke-linecap="round" stroke-linejoin="round">{LUCIDE[name]}</g>')


def box(x, y, title, sub, color, icon, caption=None):
    cx = x + 46 + (W - 54) / 2
    parts = [f'<rect x="{x}" y="{y}" width="{W}" height="{H}" rx="6" fill="{C[color]}"/>',
             glyph(icon, x + 14, y + 23, 26, "#fff"),
             text(cx, y + 31, title, 16, "#fff", 700, "middle"),
             text(cx, y + 53, sub, 13, "#fff", 400, "middle")]
    if caption:
        parts.append(text(x + W / 2, y + H + 19, caption, 13, MUTED, 400, "middle"))
    return "".join(parts)


def area(x, y, w, h, label, color=SAND, fill="none", at="top"):
    label_y = y + 22 if at == "top" else y + h - 12
    return (f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="10" fill="{fill}" fill-opacity="0.07" '
            f'stroke="{color}" stroke-width="1.4" stroke-dasharray="6 5"/>' + text(x + 14, label_y, label, 13, color, 700))


def arrow(points, flow, label=None, at=0.5, segment=None):
    """O rótulo fica no trecho mais longo, ou no trecho `segment`."""
    d = "M" + " L".join(f"{x},{y}" for x, y in points)
    out = (f'<path d="{d}" fill="none" stroke="{FLOW[flow]}" stroke-width="2.2" stroke-dasharray="7 5" '
           f'marker-end="url(#{flow})"/>')
    if label:
        parts = list(zip(points, points[1:]))
        (x1, y1), (x2, y2) = parts[segment] if segment is not None else max(
            parts, key=lambda p: abs(p[1][0] - p[0][0]) + abs(p[1][1] - p[0][1]))
        cx, cy, w = x1 + (x2 - x1) * at, y1 + (y2 - y1) * at, 6.9 * len(label) + 20
        out += f'<rect x="{cx - w / 2}" y="{cy - 13}" width="{w}" height="26" rx="13" fill="{FLOW[flow]}"/>'
        out += text(cx, cy + 4.5, label, 13, "#fff", 600, "middle")
    return out


def legend(y, items):
    out, x = "", 40
    for flow, name in items:
        out += f'<path d="M{x},{y} h30" stroke="{FLOW[flow]}" stroke-width="2.4" stroke-dasharray="7 5"/>'
        out += text(x + 38, y + 5, name, 14, INK, 600)
        x += 74 + 7.6 * len(name)
    return out


def save(name, w, h, title, subtitle, parts, bg=BG):
    markers = "".join(
        f'<marker id="{k}" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto">'
        f'<path d="M0,0 L10,5 L0,10 z" fill="{v}"/></marker>' for k, v in FLOW.items())
    head = text(40, 46, title, 24, INK, 700) + text(40, 72, subtitle, 15, MUTED) if title else ""
    with open(os.path.join(sys.argv[1], name + ".svg"), "w", encoding="utf-8", newline="\n") as f:
        f.write(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}" width="{w}" height="{h}" '
                f'font-family="{FONT}"><defs>{markers}</defs><rect width="100%" height="100%" fill="{bg}"/>'
                f'{head}{"".join(parts)}</svg>')


# ---------- banner ----------
# Mesmo estilo do banner do perfil no GitHub. As duas fontes vêm do Google Fonts, então gerar o banner pede internet.
NIGHT, ACCENT, GRAY, DOT = "#0B0F17", "#A78BFA", "#9BA6B2", "#30363D"
TITLE, MONO = "'Space Grotesk', sans-serif", "'JetBrains Mono', monospace"


def styled(font, spacing, element):
    return f'<g font-family="{font}" letter-spacing="{spacing}">{element}</g>'


save("banner", 1280, 320, "", "", [
    '<style>@import url("https://fonts.googleapis.com/css2?family=Space+Grotesk:wght@500;700&amp;'
    'family=JetBrains+Mono&amp;display=block");</style>',
    '<pattern id="grid" width="22" height="22" patternUnits="userSpaceOnUse">'
    '<circle cx="11" cy="11" r="1" fill="#212731"/></pattern><rect width="100%" height="100%" fill="url(#grid)"/>',
    styled(MONO, 0, text(32, 38, "~/core-bancario-dotnet", 14, "#7F848B")),
    "".join(f'<circle cx="{x}" cy="30" r="6" fill="{c}"/>' for x, c in ((1202, DOT), (1222, DOT), (1242, ACCENT))),
    styled(TITLE, -1, text(640, 141, "Core bancário em .NET", 72, "#F0F6FC", 700, "middle")),
    styled(TITLE, 0, text(640, 192, "Ledger contábil, conciliação e relatório de crédito", 26, ACCENT, 500, "middle")),
    styled(MONO, 0.4, text(640, 235, "C# · .NET 10 · SQL Server · RabbitMQ · React · Terraform · AWS", 17, GRAY,
                           anchor="middle")),
], NIGHT)

# ---------- arquitetura ----------
A, B, D = 70, 480, 920
R1, R2, R3, R4 = 120, 346, 496, 700
save("arquitetura", 1200, 860, "Arquitetura",
     "Três processos em .NET. Só o ledger grava lançamentos. A seta sai de quem chama e, nos eventos, acompanha a mensagem.", [
         box(A, R1, "Keycloak", "login e papéis (OIDC)", "auth", "key"),
         area(50, R2 - 46, 280, R4 + H + 30 - R2 + 46, "QUEM CHAMA AS APIS"),
         box(A, R2, "Frontend React", "analista e supervisor", "out", "monitor"),
         box(A, R4 - 40, "Operações", "cliente de máquina", "out", "terminal", "depósitos, empréstimos, extrato"),
         box(B, R1, "Worker do relatório", "processo agendado", "app", "clock"),
         area(456, R2 - 60, 288, R3 + H + 38 - R2 + 60, "COREBANKING.API · MONOLITO", C["app"], C["app"], "bottom"),
         box(B, R2, "Módulo Credit", "contratos e parcelas", "app", "file"),
         box(B, R3, "Módulo Ledger", "partidas dobradas e outbox", "app", "scale"),
         box(B, R4, "Conciliação", "serviço próprio", "app", "box"),
         box(D, R1, "S3", "arquivos do relatório", "files", "folder"),
         box(D, R2, "SQL Server", "schemas ledger e credit", "db", "database"),
         box(D, R3, "RabbitMQ", "fila, retry e DLQ", "queue", "queue"),
         box(D, R4, "SQL Server", "database da conciliação", "db", "database", "inbox, itens, extrato e resultado"),
         arrow([(190, R2 - 46), (190, R1 + H)], "login", "login e token"),
         arrow([(B, R1 + 36), (A + W, R1 + 36)], "login", "token"),
         arrow([(456, R2 - 30), (393, R2 - 30), (393, R1 + 126), (285, R1 + 126), (285, R1 + H)], "login",
               "chave pública", segment=1),
         arrow([(330, R2 + 90), (456, R2 + 90)], "http", "HTTP"),
         arrow([(330, R4 + 36), (B, R4 + 36)], "http", "HTTP"),
         arrow([(600, R1 + H), (600, R2 - 60)], "http", "contratos e saldos"),
         arrow([(600, R2 + H), (600, R3)], "http", "lançamentos"),
         arrow([(B + W, R1 + 36), (D, R1 + 36)], "files", "envia o XML"),
         arrow([(744, R2 - 36), (1040, R2 - 36), (1040, R1 + H)], "files", "lista e baixa", 0.42),
         arrow([(B + W, R2 + 36), (D, R2 + 36)], "db", "contratos"),
         arrow([(B + W, R3 + 18), (800, R3 + 18), (800, R2 + 111), (1040, R2 + 111), (1040, R2 + H)], "db",
               "lançamento + outbox", segment=2),
         arrow([(B + W, R3 + 50), (D, R3 + 50)], "event", "publica"),
         arrow([(1040, R3 + H), (1040, R4 - 40), (600, R4 - 40), (600, R4)], "event", "evento: ao menos uma vez", 0.45),
         arrow([(B + W, R4 + 36), (D, R4 + 36)], "db", "lê e grava"),
         legend(832, [("http", "chamada"), ("login", "login"), ("db", "banco"), ("event", "evento"), ("files", "arquivo")]),
         text(1160, 837, "A conciliação também busca a chave pública no Keycloak, que tem banco próprio.", 13, MUTED,
              anchor="end"),
     ])

# ---------- fluxo de uma escrita ----------
A, B, D, R1, R2 = 40, 480, 920, 160, 390
save("fluxo-escrita", 1200, 556, "Uma escrita no ledger",
     "Repetir a mesma requisição não lança duas vezes, e duas operações na mesma conta não se sobrescrevem.", [
         box(A, R1, "Cliente", "POST /deposits", "out", "terminal"),
         box(B, R1, "API", "filtro confere a chave", "app", "shield"),
         box(D, R1, "Executor idempotente", "até 3 tentativas", "app", "clock"),
         box(D, R2, "Handler e domínio", "débitos = créditos", "app", "scale"),
         box(B, R2, "SQL Server", "uma transação só", "db", "database", "lançamento, saldo, outbox e chave"),
         arrow([(A + W, R1 + 18), (B, R1 + 18)], "http", "1. Idempotency-Key"),
         arrow([(B + W, R1 + 18), (D, R1 + 18)], "http", "2. chave e hash"),
         arrow([(980, R1 + H), (980, 325), (660, 325), (660, R2)], "db", "3. trava e busca a chave"),
         arrow([(1090, R1 + H), (1090, R2)], "http", "4. chave nova", 0.42),
         arrow([(D, R2 + 36), (B + W, R2 + 36)], "db", "5. grava"),
         arrow([(940, R1 + H), (940, 270), (560, 270), (560, R2)], "db", "6. grava a chave e confirma"),
         arrow([(D, R1 + 54), (B + W, R1 + 54)], "http", "7. resultado"),
         arrow([(B, R1 + 54), (A + W, R1 + 54)], "http", "8. resposta"),
         arrow([(1040, R1), (1040, 118), (600, 118), (600, R1)], "http",
               "chave repetida: devolve a resposta gravada, sem 4 a 7"),
         text(40, 516, "Conflito no saldo: desfaz tudo e volta ao passo 3. Depois da 3ª tentativa, responde 409.", 13, MUTED),
         text(40, 536, "Mesma chave com outro conteúdo: recusa com 422.", 13, MUTED),
     ])

# ---------- fluxo da conciliação ----------
R1, R2, R3, R4 = 120, 280, 440, 600
save("fluxo-conciliacao", 1200, 736, "Do lançamento à divergência",
     "Nenhum evento se perde se o broker cair, e um evento repetido só tem efeito uma vez.", [
         box(A, R1, "Ledger", "depósito, saque, estorno", "app", "scale"),
         box(B, R1, "SQL Server", "lançamento e outbox", "db", "database"),
         box(D, R1, "OutboxRelay", "lê a cada segundo", "app", "clock"),
         box(D, R2, "RabbitMQ", "fila principal", "queue", "queue"),
         box(B, R2, "Consumidor", "serviço de conciliação", "app", "box"),
         box(A, R2, "SQL Server", "inbox, itens, extrato, resultado", "db", "database"),
         box(D, R3, "Fila de retry", "espera 5 s", "queue", "clock"),
         box(B, R4, "DLQ", "espera uma pessoa", "queue", "shield"),
         box(A, R3, "Conciliação", "compara referência e valor", "app", "scale"),
         box(A, R4, "Extrato do banco", "CSV de uma data", "out", "file"),
         arrow([(A + W, R1 + 36), (B, R1 + 36)], "db", "1. mesmo commit"),
         arrow([(B + W, R1 + 18), (D, R1 + 18)], "event", "2. pendentes"),
         arrow([(D, R1 + 54), (B + W, R1 + 54)], "db", "4. marca publicada"),
         arrow([(1040, R1 + H), (1040, R2)], "event", "3. publica e espera confirmação"),
         arrow([(D, R2 + 36), (B + W, R2 + 36)], "event", "5. entrega"),
         arrow([(B, R2 + 36), (A + W, R2 + 36)], "db", "6. mesmo commit"),
         arrow([(660, R2 + H), (660, R3 + 36), (D, R3 + 36)], "event", "falha temporária", 0.55),
         arrow([(1040, R3), (1040, R2 + H)], "event", "volta, até 3 tentativas"),
         arrow([(540, R2 + H), (540, R4)], "event", "falha definitiva ou 3ª falha", 0.78),
         arrow([(160, R4), (160, R3 + H)], "http", "7. envia"),
         arrow([(160, R3), (160, R2 + H)], "db", "8. grava extrato e resultado"),
         text(40, 714, "No passo 6, se o extrato da data já chegou, o consumidor também refaz a conciliação daquela "
              "referência.", 13, MUTED),
     ])

# ---------- AWS ----------
R1, R2, R3, R4 = 120, 300, 470, 660
save("aws", 1200, 826, "A sessão na AWS",
     "A única entrada pública é o CloudFront. O GitHub Actions cria tudo com Terraform e apaga no fim.", [
         box(A, R1, "Navegador", "analista e supervisor", "out", "globe"),
         box(B, R1, "CloudFront", "cabeçalhos de segurança", "files", "shield"),
         box(D, R1, "S3 da página", "só o CloudFront lê", "files", "folder"),
         area(20, R2 - 44, 740, 520, "VPC"),
         area(32, R2 - 12, 716, 98, "SUB-REDES PRIVADAS", C["db"], C["db"]),
         box(B, R2, "Load balancer", "interno, sem IP público", "files", "branch"),
         area(32, R3 - 36, 716, 126, "SUB-REDES PÚBLICAS · NENHUMA PORTA ABERTA PARA A INTERNET", C["app"], C["app"]),
         box(A, R3, "Tarefas únicas", "bancos, migrations, relatório", "app", "clock"),
         box(B, R3, "ECS Fargate", "API, conciliação e Keycloak", "app", "box"),
         area(32, R4 - 24, 716, 126, "SUB-REDES PRIVADAS · SEM SAÍDA PARA A INTERNET", C["db"], C["db"], "bottom"),
         box(A, R4, "RDS SQL Server", "2025 Express", "db", "database"),
         box(B, R4, "Amazon MQ", "RabbitMQ 4.3", "queue", "queue"),
         box(D, R2, "GitHub Actions", "OIDC, sem chave guardada", "out", "branch", "cria e apaga tudo na AWS"),
         box(D, R3, "Secrets Manager", "senhas de cada sessão", "auth", "key"),
         box(D, R4, "S3 dos relatórios", "XML por mês", "files", "folder"),
         arrow([(A + W, R1 + 36), (B, R1 + 36)], "http", "HTTPS"),
         arrow([(B + W, R1 + 18), (D, R1 + 18)], "files", "página"),
         arrow([(1040, R2), (1040, R1 + H)], "files", "publica a página"),
         arrow([(748, R3 - 10), (840, R3 - 10), (840, R1 + 54), (B + W, R1 + 54)], "http", "chave, token e API", 0.7),
         arrow([(600, R1 + H), (600, R2)], "http", "/api e /auth por VPC origin", 0.32),
         arrow([(600, R2 + H), (600, R3)], "http", "8080", 0.35),
         arrow([(110, R3 + H), (110, R4)], "db", "1433 com TLS", 0.48),
         arrow([(540, R3 + H), (540, R3 + 128), (220, R3 + 128), (220, R4)], "db", "1433 com TLS"),
         arrow([(640, R3 + H), (640, R4)], "event", "5671 com TLS", 0.48),
         arrow([(748, R3 + 36), (D, R3 + 36)], "login", "senhas"),
         arrow([(748, R3 + 66), (840, R3 + 66), (840, R4 + 36), (D, R4 + 36)], "files", "grava e baixa"),
         text(40, 804, "Pelo endereço público, as APIs buscam a chave do Keycloak, e a tarefa do relatório pede o token "
              "e chama a API.", 13, MUTED),
     ])
