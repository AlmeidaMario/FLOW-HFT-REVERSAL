# FLOW_HFT_REVERSAL — Documentacao Completa

> **Plataforma:** NinjaTrader 8  
> **Linguagem:** NinjaScript (C#)  
> **Instrumento:** Micro Nasdaq (MNQ)  
> **Versao:** 3.0  

---

## 1. Proposito da Estrategia

A **FLOW_HFT_REVERSAL** e uma estrategia automatizada de **reversao de fluxo** (flow reversal) para day trade no Micro Nasdaq (MNQ). Seu objetivo e capturar movimentos direcionais apos a abertura do mercado americano, revertendo a posicao a cada stop loss ate que a tendencia se defina e o alvo final seja alcancado.

### Filosofia

O mercado tende a definir uma direcao apos a abertura. A estrategia assume que, ao reverter a cada stop, eventualmente estara posicionada na direcao correta do fluxo dominante, capturando um movimento expressivo ate o alvo final.

### Principais Caracteristicas

- **Decisao inteligente da 1a entrada** via Cumulative Delta (pressao compradora vs vendedora)
- **Filtro ADX** para evitar operar em mercado consolidado (lateral)
- **Reversao automatica** a cada stop loss acionado
- **Saida parcial** para garantir lucro rapido + alvo final para capturar tendencia
- **Trailing Stop / Breakeven** configuravel — trailing dinamico ou breakeven apos parcial
- **Gerenciamento de risco** com Max DrawDown e Max Profit diarios
- **HUD no grafico** com status em tempo real

---

## 2. Regras da Estrategia

### 2.1 Condicoes de Entrada

| Regra | Detalhe |
|---|---|
| **Horario** | Somente opera entre 11:30 e 17:55 BRT (09:30-15:55 ET) |
| **1a Entrada** | Aguarda 1o candle de 5min apos 11:30 BRT |
| **Decisao antecipada** | 10 segundos antes do candle fechar, analisa Cumulative Delta |
| **Execucao** | No 1o tick do proximo candle de 5min |
| **Delta > 0** | Abre posicao **Long** (compra) |
| **Delta < 0** | Abre posicao **Short** (venda) |
| **Delta = 0** | Aguarda proximo candle |

### 2.2 Cumulative Delta

O Cumulative Delta e calculado tick-a-tick durante o 1o candle de 5min:

- **Uptick** (preco atual > preco anterior): soma volume ao delta → pressao compradora
- **Downtick** (preco atual < preco anterior): subtrai volume do delta → pressao vendedora
- O resultado acumulado indica a direcao dominante do fluxo

### 2.3 Gerenciamento de Ordens

| Parametro | Valor Padrao | Descricao |
|---|---|---|
| **Contratos** | 2 | Total de contratos por entrada |
| **Contratos Parcial** | 1 | Contratos para saida parcial |
| **Ticks Parcial** | 30 | Alvo da saida parcial (30 ticks) |
| **Ticks Alvo** | 200 | Alvo final (200 ticks) |
| **Stop Loss** | 80 | Stop loss em ticks |

A entrada e dividida em 2 sinais:
- **Sinal `_P` (Parcial):** `PartialContracts` contratos com alvo de 30 ticks
- **Sinal `_T` (Target):** `Contracts - PartialContracts` contratos com alvo de 200 ticks

### 2.4 Filtro ADX (Consolidacao)

O **ADX (Average Directional Index)** e um indicador nativo e gratuito do NinjaTrader que mede a forca da tendencia, independentemente da direcao.

| Parametro | Valor Padrao | Descricao |
|---|---|---|
| **Habilitar Filtro ADX** | Sim | Ativa/desativa o filtro |
| **Periodo ADX** | 14 | Periodo de calculo do indicador |
| **Limiar ADX** | 25 | Valor minimo para considerar tendencia |

**Funcionamento:**
- **ADX >= 25** → Mercado em tendencia → estrategia **opera normalmente**
- **ADX < 25** → Mercado consolidado (lateral) → estrategia **nao abre** a 1a entrada e aguarda o proximo candle
- O filtro e aplicado **apenas na decisao da 1a entrada**, nao afeta reversoes ja em andamento
- Quando desabilitado, a estrategia ignora o ADX e opera baseada apenas no Cumulative Delta

### 2.5 Reversao de Fluxo

Quando o stop loss e acionado em **todos os contratos ativos**, a estrategia automaticamente:

1. Detecta a direcao da posicao stopada
2. Agenda uma reversao na direcao **oposta**
3. No proximo tick, abre nova posicao com os mesmos parametros
4. Repete ate que o alvo final seja atingido ou o dia encerre

### 2.6 Trailing Stop / Breakeven

O modo de protecao do stop apos a parcial e **configuravel**:

| Parametro | Valor Padrao | Descricao |
|---|---|---|
| **Habilitar Trailing Stop** | Sim | Ativa trailing dinamico. Quando desabilitado, usa breakeven |
| **Trail Profit Trigger** | 4 ticks | Lucro minimo para ativar trailing |
| **Trail Frequency** | 4 ticks | Incremento de ajuste do stop |

#### Modo TRAILING (habilitado)
- Monitora o preco extremo (high para Long, low para Short)
- Quando o lucro em ticks >= `TrailProfitTrigger`, calcula novo stop
- Move o stop a cada `TrailFrequency` ticks de avanco
- Valida que o stop esta no lado correto do mercado antes de ajustar

#### Modo BREAKEVEN (trailing desabilitado)
- Apos a parcial ser preenchida, o stop e movido para o **preco de entrada**
- O contrato restante (alvo) opera sem risco a partir desse ponto
- Se o preco voltar ao preco de entrada, a saida e no zero-a-zero

### 2.7 Gerenciamento de Risco Diario

| Parametro | Valor Padrao | Condicao | Acao |
|---|---|---|---|
| **Max DrawDown** | $120 | `PnL Total <= -$120` | Fecha tudo, para o dia |
| **Max Profit** | $120 | `PnL Total >= +$120` | Fecha tudo, para o dia |

O PnL Total = PnL Realizado + PnL Nao Realizado (posicao aberta), calculado a cada tick.

### 2.8 Encerramento do Dia

A estrategia para de operar quando qualquer condicao abaixo e atendida:
- **Alvo final** atingido (200 ticks)
- **Max DrawDown** atingido
- **Max Profit** atingido
- **Fim da sessao** (17:55 BRT) — NinjaTrader fecha posicoes automaticamente 30s antes

---

## 3. Como Utilizar no NinjaTrader

### 3.1 Pre-requisitos

- NinjaTrader 8 instalado e configurado
- Fuso horario do NinjaTrader: **BRT (UTC-3)** ou horario local de Brasilia
- Conta com permissao para operar **MNQ** (Micro Nasdaq)
- Dados de mercado ativos (Level 1 minimo)

### 3.2 Importacao da Estrategia

1. Abra o NinjaTrader 8
2. Va em **Tools → Import → NinjaScript Add-On...**
3. Selecione o arquivo `FLOW_HFT_REVERSAL.cs`
4. Aguarde a compilacao (sem erros = sucesso)

> **Alternativa manual:** Copie o arquivo `.cs` para a pasta:  
> `Documents\NinjaTrader 8\bin\Custom\Strategies\`  
> Em seguida, va em **Tools → NinjaScript Editor → Compile (F5)**

### 3.3 Configuracao no Grafico

1. Abra um grafico do **MNQ** com periodicidade de **5 minutos**
2. Clique com botao direito no grafico → **Strategies...**
3. Na lista, localize **FLOW_HFT_REVERSAL** e clique em **Add**
4. Configure os parametros conforme desejado (veja secao 3.4)
5. Selecione o modo:
   - **Sim/Backtest:** para testar com dados historicos
   - **Sim/Realtime:** para testar em tempo real sem enviar ordens
   - **Live:** para operar com dinheiro real
6. Clique em **OK** para ativar

### 3.4 Parametros Configuraveis

#### Parametros de Operacao

| Parametro | Padrao | Faixa | Descricao |
|---|---|---|---|
| Contratos por Entrada | 2 | 1-10 | Total de contratos |
| Contratos Parcial | 1 | 1-50 | Contratos na saida parcial |
| Ticks Parcial | 30 | 1-500 | Alvo parcial em ticks |
| Ticks Alvo | 200 | 1-2000 | Alvo final em ticks |
| Ticks Stop Loss | 80 | 1-1000 | Stop loss em ticks |

#### Filtro ADX

| Parametro | Padrao | Faixa | Descricao |
|---|---|---|---|
| Habilitar Filtro ADX | Sim | Sim/Nao | Ativa filtro de consolidacao |
| Periodo ADX | 14 | 2-50 | Periodo do indicador ADX |
| Limiar ADX | 25 | 1-100 | Valor minimo para tendencia |

#### Trailing Stop

| Parametro | Padrao | Faixa | Descricao |
|---|---|---|---|
| Habilitar Trailing Stop | Sim | Sim/Nao | Ativa trailing. Desabilitado = breakeven |
| Trail Profit Trigger | 4 | 1-200 | Ticks para ativar trailing |
| Trail Frequency | 4 | 1-200 | Frequencia de ajuste |

#### Gerenciamento de Risco

| Parametro | Padrao | Faixa | Descricao |
|---|---|---|---|
| Max DrawDown ($) | 120 | 1-10000 | Perda maxima diaria |
| Max Profit ($) | 120 | 1-100000 | Ganho maximo diario |

### 3.5 HUD no Grafico

Ao ativar a estrategia, um painel aparece no canto superior esquerdo do grafico com:

```
=== FLOW HFT REVERSAL ===
 Status:     LONG
 Contratos:  2
 Entrada:    21450.25
 Reversoes:  1
-------------------------
 PnL Real.:  +$15.00
 PnL Aberto: +$8.50
 PnL Total:  +$23.50
-------------------------
 SL Mode:    TRAILING
 Trail SL:   21445.50
 Max DD:     $120
 Delta:      +3250
 ADX:        28.5 (TEND)
 SL:80t  Parcial:30t  Alvo:200t
```

**Status possiveis:**
- **AGUARDANDO 1a VELA** — antes da decisao
- **ANALISANDO (D:+1250)** — acumulando Cumulative Delta
- **LONG** — posicao comprada ativa
- **SHORT** — posicao vendida ativa
- **REVERTENDO...** — reversao em andamento
- **FLAT** — sem posicao
- **ALVO ATINGIDO** — meta de ticks alcancada
- **MAX DRAWDOWN** — perda maxima atingida
- **META ATINGIDA** — ganho maximo atingido

### 3.6 Monitoramento via Output Window

A estrategia imprime logs detalhados em **Tools → Output Window**:

```
[FLOW_HFT] Decisao antecipada @ 11:34:50 — Delta=+1520  Vol=8430  → COMPRA
[FLOW_HFT] Sinal COMPRA (Delta=+1520  Vol=8430  ADX=28.5)
[FLOW_HFT] EnterLong 2 contratos (LE_P=1 + LE_T=1)
[FLOW_HFT] Entrada: LE_P @ 21450.25  Qtd=1
[FLOW_HFT] Trail Stop -> 21447.50  (high=21455.00  +19t)
[FLOW_HFT] Parcial @ 21457.75 Qtd=1. Contratos restantes: 1
[FLOW_HFT] Stop preenchido #1/1 @ 21430.25  dir=1  mktPos=Flat
[FLOW_HFT] Reversao agendada: SHORT
```

Quando o filtro ADX bloqueia a entrada:
```
[FLOW_HFT] ADX=18.3 < 25 — mercado consolidado, aguardando proxima vela. (Delta=+1520  Vol=8430)
```

Quando o breakeven e ativado (trailing desabilitado):
```
[FLOW_HFT] Parcial @ 21457.75 Qtd=1. Contratos restantes: 1
[FLOW_HFT] BREAKEVEN ativado @ 21450.25
```

---

## 4. Fluxogramas da Estrategia

### 4.1 Fluxo Geral da Estrategia

```mermaid
%%{init: {'theme': 'dark', 'themeVariables': {'primaryColor': '#1a1a2e', 'primaryTextColor': '#e0e0e0', 'primaryBorderColor': '#00d4ff', 'lineColor': '#00d4ff', 'secondaryColor': '#16213e', 'tertiaryColor': '#0f3460', 'background': '#0d1117'}}}%%
flowchart TD
    A([Inicio da Sessao]):::start --> B{Primeira Barra\nda Sessao?}
    B -->|Sim| C[Reset de todas\nas variaveis diarias]:::reset
    B -->|Nao| D
    C --> D{Target ou DrawDown\nou MaxProfit\natingido?}
    D -->|Sim| E([Dia Encerrado]):::stop
    D -->|Nao| F{Horario entre\n11:30 - 17:55 BRT?}
    F -->|Nao| G([Aguarda Horario]):::wait
    F -->|Sim| H{Reversao\nPendente?}
    H -->|Sim| I[Executa Reversao\nna direcao oposta]:::reversal
    H -->|Nao| J{1a Vela\nja processada?}
    J -->|Nao| K[Fase 1:\nDelta + ADX]:::delta
    J -->|Sim| L[Atualiza\nTrailing/Breakeven]:::trail
    I --> M[Atualiza HUD]:::hud
    K --> M
    L --> M
    G --> M
    M --> N([Proximo Tick]):::start

    classDef start fill:#0f3460,stroke:#00d4ff,color:#e0e0e0
    classDef stop fill:#6b0000,stroke:#ff4444,color:#ffffff
    classDef wait fill:#1a1a2e,stroke:#666666,color:#999999
    classDef reset fill:#16213e,stroke:#00d4ff,color:#e0e0e0
    classDef reversal fill:#4a0080,stroke:#bb86fc,color:#ffffff
    classDef delta fill:#003300,stroke:#00ff88,color:#e0e0e0
    classDef trail fill:#333300,stroke:#ffcc00,color:#e0e0e0
    classDef hud fill:#1a1a2e,stroke:#00d4ff,color:#e0e0e0
```

### 4.2 Filtro ADX + Decisao da 1a Entrada

```mermaid
%%{init: {'theme': 'dark', 'themeVariables': {'primaryColor': '#1a1a2e', 'primaryTextColor': '#e0e0e0', 'primaryBorderColor': '#00d4ff', 'lineColor': '#00d4ff', 'secondaryColor': '#16213e', 'tertiaryColor': '#0f3460', 'background': '#0d1117'}}}%%
flowchart TD
    A([Mercado Abre\n11:30 BRT]):::start --> B[Inicia serie Tick 1:1]:::proc

    B --> C{Novo Tick\nrecebido}:::tick
    C --> D{Tick Price >\nTick Anterior?}

    D -->|Sim| E[Delta += Volume\nUPTICK - Compra]:::buy
    D -->|Nao| F{Tick Price <\nTick Anterior?}
    F -->|Sim| G[Delta -= Volume\nDOWNTICK - Venda]:::sell
    F -->|Nao| H[Delta inalterado]:::neutral

    E --> I[Acumula Volume Total]:::proc
    G --> I
    H --> I

    I --> J{Faltam 10s para\nfechar o candle?}
    J -->|Nao| C
    J -->|Sim| K{Delta > 0 ?}

    K -->|Sim| L[Decisao: COMPRA\nDirection = +1]:::buy
    K -->|Nao| M{Delta < 0 ?}
    M -->|Sim| N[Decisao: VENDA\nDirection = -1]:::sell
    M -->|Nao| O[Delta NEUTRO\nAguarda proximo candle]:::neutral

    L --> P([Aguarda 1o tick\ndo proximo candle]):::wait
    N --> P
    O --> C

    P --> Q{IsFirstTickOfBar?}
    Q -->|Nao| P
    Q -->|Sim| R{Filtro ADX\nhabilitado?}

    R -->|Nao| U[Executa Ordem]:::exec
    R -->|Sim| S{ADX >= 25\nLimiar?}

    S -->|Sim TEND| U
    S -->|Nao CONS| T[Mercado consolidado\nReset delta\nAguarda proximo candle]:::blocked

    T --> B

    classDef start fill:#0f3460,stroke:#00d4ff,color:#e0e0e0
    classDef proc fill:#16213e,stroke:#00d4ff,color:#e0e0e0
    classDef tick fill:#1a1a2e,stroke:#888888,color:#cccccc
    classDef buy fill:#003300,stroke:#00ff88,color:#00ff88
    classDef sell fill:#6b0000,stroke:#ff4444,color:#ff4444
    classDef neutral fill:#333333,stroke:#888888,color:#999999
    classDef wait fill:#333300,stroke:#ffcc00,color:#ffcc00
    classDef exec fill:#4a0080,stroke:#bb86fc,color:#ffffff
    classDef blocked fill:#6b0000,stroke:#ff4444,color:#ff4444
```

### 4.3 Ciclo de Reversao

```mermaid
%%{init: {'theme': 'dark', 'themeVariables': {'primaryColor': '#1a1a2e', 'primaryTextColor': '#e0e0e0', 'primaryBorderColor': '#00d4ff', 'lineColor': '#00d4ff', 'secondaryColor': '#16213e', 'tertiaryColor': '#0f3460', 'background': '#0d1117'}}}%%
flowchart TD
    A([Posicao Aberta\nEx: LONG 2 contratos]):::active --> B{Preco avanca\n+30 ticks?}

    B -->|Sim| C[PARCIAL executada\n1 contrato saiu\nContratos restantes: 1]:::partial
    B -->|Nao| D{Stop Loss\n-80 ticks?}

    C --> E{Preco avanca\n+200 ticks?}
    E -->|Sim| F([ALVO FINAL\nDia encerrado]):::target
    E -->|Nao| G{Stop Loss\nacionado?}
    G -->|Sim| H
    G -->|Nao| E

    D -->|Sim| H{Todos contratos\nstopados?}
    D -->|Nao| B

    H -->|Nao| I[Aguarda proximo\nstop fill]:::wait
    I --> H
    H -->|Sim| J[Agenda REVERSAO\nDirecao oposta]:::reversal

    J --> K{DrawDown ou\nMaxProfit?}
    K -->|Sim| L([DIA ENCERRADO]):::stop
    K -->|Nao| M[Abre posicao\nna direcao oposta\ncom mesmos parametros]:::entry

    M --> A

    classDef active fill:#003300,stroke:#00ff88,color:#00ff88
    classDef partial fill:#004400,stroke:#88ff88,color:#e0e0e0
    classDef target fill:#005500,stroke:#00ff00,color:#ffffff,stroke-width:3px
    classDef reversal fill:#4a0080,stroke:#bb86fc,color:#ffffff
    classDef entry fill:#0f3460,stroke:#00d4ff,color:#e0e0e0
    classDef wait fill:#1a1a2e,stroke:#888888,color:#999999
    classDef stop fill:#6b0000,stroke:#ff4444,color:#ffffff
```

### 4.4 Trailing Stop

```mermaid
%%{init: {'theme': 'dark', 'themeVariables': {'primaryColor': '#1a1a2e', 'primaryTextColor': '#e0e0e0', 'primaryBorderColor': '#00d4ff', 'lineColor': '#00d4ff', 'secondaryColor': '#16213e', 'tertiaryColor': '#0f3460', 'background': '#0d1117'}}}%%
flowchart TD
    A([Posicao Ativa]):::start --> B{Direcao?}

    B -->|Long| C{Preco atual >\nPreco extremo?}
    B -->|Short| D{Preco atual <\nPreco extremo?}

    C -->|Sim| E[Atualiza extremo\n= Preco atual HIGH]:::update
    C -->|Nao| F[Mantem extremo]:::keep
    D -->|Sim| G[Atualiza extremo\n= Preco atual LOW]:::update
    D -->|Nao| H[Mantem extremo]:::keep

    E --> I
    F --> I
    G --> I
    H --> I

    I{Lucro em ticks\n>= TrailProfitTrigger\n4 ticks ?}

    I -->|Nao| J([Sem ajuste]):::inactive
    I -->|Sim| K[Calcula novo stop:\nstopInicial +\ntotalSteps x TrailFreq]:::calc

    K --> L{Long: novo stop\n< preco atual?\nShort: novo stop\n> preco atual?}
    L -->|Nao| M([Stop invalido\nNao ajusta]):::invalid
    L -->|Sim| N{Novo stop melhor\nque o atual?}
    N -->|Nao| O([Mantem stop\natual]):::keep
    N -->|Sim| P[Atualiza SetStopLoss\ncom novo preco]:::exec

    P --> Q([Stop Atualizado]):::success

    classDef start fill:#0f3460,stroke:#00d4ff,color:#e0e0e0
    classDef update fill:#003300,stroke:#00ff88,color:#e0e0e0
    classDef keep fill:#1a1a2e,stroke:#888888,color:#999999
    classDef calc fill:#333300,stroke:#ffcc00,color:#e0e0e0
    classDef exec fill:#4a0080,stroke:#bb86fc,color:#ffffff
    classDef success fill:#005500,stroke:#00ff00,color:#ffffff
    classDef inactive fill:#1a1a2e,stroke:#666666,color:#666666
    classDef invalid fill:#6b0000,stroke:#ff4444,color:#ff4444
```

### 4.5 Gerenciamento de Risco Diario

```mermaid
%%{init: {'theme': 'dark', 'themeVariables': {'primaryColor': '#1a1a2e', 'primaryTextColor': '#e0e0e0', 'primaryBorderColor': '#00d4ff', 'lineColor': '#00d4ff', 'secondaryColor': '#16213e', 'tertiaryColor': '#0f3460', 'background': '#0d1117'}}}%%
flowchart TD
    A([A cada Tick]):::start --> B[Calcula PnL Total\n= Realizado + Nao Realizado]:::calc

    B --> C{PnL Total\n<= -MaxDrawDown\n-$120 ?}

    C -->|Sim| D[MAX DRAWDOWN]:::dd
    D --> E[Fecha todas\nas posicoes]:::exit
    E --> F[Status: Vermelho\nPara de operar]:::stopped

    C -->|Nao| G{PnL Total\n>= +MaxProfit\n+$120 ?}

    G -->|Sim| H[META DIARIA]:::profit
    H --> I[Fecha todas\nas posicoes]:::exit2
    I --> J[Status: Dourado\nPara de operar]:::achieved

    G -->|Nao| K([Continua\nOperando]):::active

    F --> L([Dia Encerrado]):::finished
    J --> L

    classDef start fill:#0f3460,stroke:#00d4ff,color:#e0e0e0
    classDef calc fill:#16213e,stroke:#00d4ff,color:#e0e0e0
    classDef dd fill:#6b0000,stroke:#ff4444,color:#ffffff,stroke-width:3px
    classDef exit fill:#4a0000,stroke:#ff4444,color:#ff4444
    classDef exit2 fill:#4a4a00,stroke:#ffcc00,color:#ffcc00
    classDef stopped fill:#330000,stroke:#ff0000,color:#ff4444
    classDef profit fill:#335500,stroke:#88ff00,color:#ffffff,stroke-width:3px
    classDef achieved fill:#334400,stroke:#ffcc00,color:#ffcc00
    classDef active fill:#003300,stroke:#00ff88,color:#00ff88
    classDef finished fill:#1a1a2e,stroke:#888888,color:#999999
```

### 4.6 Ciclo Completo do Dia (Visao Timeline)

```mermaid
%%{init: {'theme': 'dark', 'themeVariables': {'primaryColor': '#1a1a2e', 'primaryTextColor': '#e0e0e0', 'primaryBorderColor': '#00d4ff', 'lineColor': '#00d4ff', 'secondaryColor': '#16213e', 'tertiaryColor': '#0f3460', 'background': '#0d1117'}}}%%
flowchart LR
    A([11:30\nMercado Abre]):::time --> B[Acumula\nCumulative Delta\ntick-a-tick]:::delta

    B --> C([11:34:50\n10s antes]):::time
    C --> D{Delta?}:::decision

    D -->|Positivo| E[COMPRA]:::buy
    D -->|Negativo| F[VENDA]:::sell
    D -->|Neutro| G[Espera\nproximo candle]:::wait

    E --> H([11:35:00\n1o tick]):::time
    F --> H
    G --> B

    H --> I[Abre posicao\n2 contratos]:::entry

    I --> J{Resultado}:::check

    J -->|+30t| K[Parcial\n1 contrato]:::partial
    J -->|-80t| L[STOP\nReversao]:::stop

    K --> M{+200t?}
    M -->|Sim| N([ALVO\nDia encerrado]):::target
    M -->|Nao -80t| L

    L --> O{DD ou\nMeta?}
    O -->|Nao| I
    O -->|Sim| P([DIA\nENCERRADO]):::finished

    classDef time fill:#0f3460,stroke:#00d4ff,color:#00d4ff
    classDef delta fill:#16213e,stroke:#00ff88,color:#e0e0e0
    classDef decision fill:#1a1a2e,stroke:#ffcc00,color:#ffcc00
    classDef buy fill:#003300,stroke:#00ff88,color:#00ff88
    classDef sell fill:#6b0000,stroke:#ff4444,color:#ff4444
    classDef wait fill:#333333,stroke:#888888,color:#999999
    classDef entry fill:#4a0080,stroke:#bb86fc,color:#ffffff
    classDef partial fill:#004400,stroke:#88ff88,color:#e0e0e0
    classDef stop fill:#660000,stroke:#ff4444,color:#ff4444
    classDef target fill:#005500,stroke:#00ff00,color:#ffffff,stroke-width:3px
    classDef finished fill:#1a1a2e,stroke:#888888,color:#999999
    classDef check fill:#1a1a2e,stroke:#ffcc00,color:#e0e0e0
```

---

## 5. Exemplo de Cenario

### Dia com 2 reversoes antes do alvo

| Hora | Evento | Direcao | PnL |
|---|---|---|---|
| 11:30:00 | Mercado abre, inicia analise de delta | — | $0 |
| 11:34:50 | Delta = +2340 → decisao COMPRA | — | $0 |
| 11:35:00 | Abre LONG 2 contratos @ 21450.00 | LONG | $0 |
| 11:38:22 | Parcial +30t @ 21457.50 (1 contrato) | LONG | +$15.00 |
| 11:42:15 | Stop -80t @ 21430.00 (1 contrato) | FLAT | -$25.00 |
| 11:42:15 | Reversao → SHORT 2 contratos @ 21430.00 | SHORT | -$25.00 |
| 11:45:30 | Parcial +30t @ 21422.50 (1 contrato) | SHORT | -$10.00 |
| 11:52:10 | Stop -80t @ 21450.00 (1 contrato) | FLAT | -$50.00 |
| 11:52:10 | Reversao → LONG 2 contratos @ 21450.00 | LONG | -$50.00 |
| 11:55:00 | Parcial +30t @ 21457.50 (1 contrato) | LONG | -$35.00 |
| 12:18:45 | **ALVO +200t @ 21500.00** (1 contrato) | FLAT | **+$65.00** |

---

## 6. Avisos Importantes

- **Risco:** Day trade envolve risco significativo de perda. Esta estrategia nao garante lucro.
- **Slippage:** Em condicoes de alta volatilidade, o preco de execucao pode diferir do preco esperado.
- **Teste primeiro:** Sempre teste em modo simulado (Sim/Backtest e Sim/Realtime) antes de operar com dinheiro real.
- **Fuso horario:** Certifique-se de que o NinjaTrader esta configurado para BRT (UTC-3).
- **Conexao:** Perda de conexao com o broker pode resultar em posicoes abertas sem gerenciamento automatico.

---

> **Autor:** Gerado automaticamente  
> **Ultima atualizacao:** Marco 2026
