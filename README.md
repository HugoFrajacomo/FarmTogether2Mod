# Farm Together 2 — Unlock Helper & Construction Suite Mod

Mod para **Farm Together 2** (BepInEx 6 IL2CPP) totalmente integrado à interface nativa do jogo — com **suporte completo a Teclado/Mouse e Controle Xbox** — para auxiliar na progressão de desbloqueios, rentabilidade, missões, construção rápida (Copiar/Colar, Presets salvos, alcance de Aspersores/Peões, Reciclar Área, Terreno em Área) e gerenciamento de placas de área.

> 📖 **Quer o guia completo passo a passo?** Leia o [TUTORIAL.md](TUTORIAL.md).

---

## ✨ Recursos

### 1. Mod Menu Nativo com Paginação no Menu de Pausa (`ESC → Mods`)
- Botão nativo **`Mods`** integrado diretamente no **Menu de Pausa (`ESC`)** com troca *in-place* no próprio painel (perfeitamente alinhado em 16:9 e Ultrawide) e paginação de até **8 mods por página** (`[◀ Ant.] | [Voltar] | [Próx. ▶]`).
- **17 chaves independentes (`Ativado` / `Desativado`)** com efeito imediato em tempo real e salvamento automático:
  - Indicadores na Loja `[Nv.X/Y]`
  - Ordenação na Loja
  - Aba `"Desbloqueios"`
  - Aba `"Cores"` na Loja (filtro visual de variantes por cor)
  - Aba `"DLCs"` (Preview — somente visualização de DLCs não adquiridas/não lançadas)
  - Detalhes de Desbloqueio (nome do item + quantidade na fazenda)
  - Lucro e XP por Hora
  - Alertas de Missão na Loja
  - Overlay Flutuante (`F8`)
  - Copiar e Colar Área (`F6`)
  - Replicar Placas (`F5`)
  - Presets de Blueprints (`G` / `F10`)
  - Alcance Aspersores/Peões
  - Reciclar Área (`F4`)
  - Terreno em Área (Colinas/Declives/Bordas)
  - Áreas dos Ajudantes no Mapa (`M`)
  - Itens de Evento (`F11` / `LS + View`)

### 2. Loja, Progressão e Variantes de Cor (100% Integrado à UI do Jogo)
- **Indicador `[Nv.X/Y]` em vermelho e negrito no canto superior direito** dos cards da loja para itens que ainda desbloqueiam novos itens (mantendo o preço/tempo na parte inferior limpo).
- **Nova aba `"Desbloqueios"` com ícone próprio** (silhueta branca de cadeado aberto com estrela no estilo oficial do jogo), reunindo todos os itens liberados que ainda desbloqueiam novos itens, **separados apenas por estações**.
- **Nova aba `"Cores"` com filtro visual de variantes:**
  - Ícone próprio de **paleta de tinta** reunindo todos os itens desbloqueados que possuem variantes de cor (Decorações, Construções, Cercas, Estradas, Pisos, Marcadores e Casas).
  - **Barra nativa de bolinhas de cor clicáveis** (`Todas` + 12 cores: Vermelho, Laranja, Amarelo, Verde, Ciano, Azul, Roxo, Rosa, Branco, Cinza, Preto, Marrom) + botão **`[V] Cor: ...`** no rodapé.
  - Ao selecionar uma cor, filtra e exibe os itens **já pré-selecionados naquela cor** (no card, no preview 3D lateral e ao posicionar na fazenda), mantendo a tecla `X` funcional para alternar outros tons.
- **Nova aba `"DLCs"` (Somente Visualização — v1.9.0):**
  - Ícone próprio de **caixa de presente** reunindo os itens de DLCs presentes nos arquivos do jogo que você **ainda não possui** ou que **ainda não foram lançadas** (1 card por família, mantendo `X` para ver variantes de cor).
  - **Barra superior nativa de filtro por DLC** (`Todas` + nome de cada DLC encontrada) + botão **`[V]` / `[RS]`** no rodapé, preview 3D e cards na **cor real**, nome/detalhes completos e **bloqueio estrito de compra/construção** até a DLC ser adquirida/lançada.
- **Detalhes enriquecidos no painel direito da loja (`ShopFarmDetailsWidget`):**
  - **`Desbloqueia`**: exibido em 2 linhas com quebra automática (sem sobreposição), mostrando o nome exato do próximo item + nível necessário.
  - **`Na fazenda`**: mostra quantos daquele item já estão plantados/colocados na fazenda atual.
  - **`Lucro/hora` e `XP/hora`**: calcula o **Lucro Líquido/h** (descontando custo de replantio em plantações/ervas) e **XP/h** com os ícones nativos de moedas e XP do jogo.
  - **`Missão`**: exibe o progresso atual da missão e alerta quando há `0 plantados`.
- **Alertas e prioridade de Missões na loja:** cards de itens pedidos em missões ativas exibem o progresso **`[120/250]`** + **selo visual `!`** no canto inferior direito quando há **0 plantados**, subindo automaticamente para o topo da categoria.
- **Overlay flutuante opcional (`F8`):** mostra nível atual/alvo, barra de XP, quantos já estão plantados e o que será desbloqueado.

### 3. Suíte de Construção e Organização (100% HUD Nativa)
- **Copiar e Colar Áreas com Preview 3D (`F6` / Clique Esq. / `R`):**
  - **Totalmente integrado à HUD oficial do jogo:** `WidgetActions` no rodapé, `WidgetPlayerMode` no topo e `WidgetCurrentItem` com dimensões, itens prontos/bloqueados e custo estimado em `FarmMoney`.
  - **Seleção e Preview 3D no mapa:** perímetro tracejado azul expansível (`F6`), flash verde ao salvar e modelos 3D fantasmas (**verde** = válido, **vermelho** = bloqueado).
  - **Reproduz tudo automaticamente:** plantações, ervas, árvores, flores, animais, peixes, estradas, decorações/construções (com rotação alinhada em 90° com `R`), aspersores, cercas, pisos e solo arado.
- **Biblioteca de Blueprints Salvos em Disco (`G` / `F10`):**
  - Pressione **`G`** durante o Preview 3D para dar um nome e salvar a área copiada em JSON (`BepInEx\config\UnlockHelper\Blueprints\*.json`).
  - Pressione **`F10`** na fazenda para abrir a biblioteca paginada de presets salvos (reutilizáveis mesmo após fechar o jogo ou em outras fazendas), carregar direto para o Preview 3D ou excluir com confirmação nativa.
- **Sobreposição de Alcance de Aspersores e Peões:**
  - Ativa automaticamente ao segurar um **Aspersor** (`3×3`) ou **Peão** (`13×13`) na loja para posicionar: mostra a cobertura dos já colocados em **ciano**, a nova área em **verde-água** e sobreposições (2+ coberturas) em **âmbar/laranja**.
- **Reciclar Área Retangular (`F4`):**
  - `F4` no Canto A → caminhe até o Canto B (preview vermelho tracejado + quantidade de itens e reembolso normal do jogo no HUD nativo) → `F4` novamente abre o diálogo nativo **Sim/Não** antes de limpar toda a quadra (incluindo cercas, aspersores, itens e construções/decorações).
  - **Segurança:** Casas, Minas, estruturas internas e construções parcialmente selecionadas são ignoradas automaticamente.
- **Terreno em Área (Colinas, Declives e Estilo de Borda):**
  - Sempre que você seleciona a ferramenta nativa de terreno do jogo, o **Clique Esquerdo** marca **Ponto A → Ponto B** (até `35×35` tiles) com preview 3D colorido em tempo real (**verde** = Elevar, **laranja** = Rebaixar, **roxo** = Estilo de Borda, **vermelho** = Bloqueado).
  - Pressione **`Z`** ao vivo durante a seleção para alternar **Elevar ↔ Rebaixar**; no 2º clique toda a área sobe/desce `+1`/`-1` nível (em passadas ordenadas por altura) ou troca o estilo de rampa/parede. 1º `ESC` limpa só a seleção mantendo a ferramenta na mão; 2º `ESC` sai do modo terreno.

### 4. Replicar Configuração em Placas de Área Idênticas (`F5` / `RB`)
- Adiciona o **botão nativo `[F5] Replicar (X)`** (ou **`[RB] Replicar (X)`** no controle Xbox) diretamente no rodapé do menu **Configurar Área** (ao lado de **Voltar | Copiar**) em todas as placas delimitadoras (*Placa com Seta, Outdoor com Setas, Placa de Galinha com Seta, Placa de Morango com Seta, Letreiro Cibernético com Setas, Placa Zen com Luz, Placa Assustadora com Luz, Placa Fofa com Seta*, etc.).
- Replica **Largura, Profundidade, Plantar #1–#4, Exigir replantio e Apenas plantas de missões** para **todas as placas idênticas** da fazenda, sem afetar placas de outros modelos.

### 5. Menu de Desbloqueio Individual de Itens de Evento (`F11` / `LS + View` — v1.8.0)
- Janela dedicada de **2 colunas** no estilo madeira/pergaminho aberta diretamente na fazenda:
  - **Esquerda:** lista todos os 12 eventos sazonais pelo nome traduzido com contador de progresso (`liberados/total`).
  - **Direita:** lista paginada de todas as **Recompensas Permanentes (`Rewards`)** e **Itens Exclusivos do Evento (`AvailableItems`)** com botão individual **`Liberar`** (somente liberar, grava permanentemente no `SaveManager` oficial do jogo).
- Suporte completo a **Mouse** e **Controle Xbox** (`LB`/`RB` troca evento, `D-Pad/LS ↕` navega itens, `LT`/`RT` páginas, `A` libera, `B` fecha).

### 6. Suporte Completo a Controle Xbox (v1.7.0)
- **Troca automática de ícones em tempo real:** ao usar o controle Xbox (ou voltar para teclado/mouse), o HUD (`WidgetActions`, `WidgetCurrentItem`), o menu **`Start → Mods`**, a aba **`Cores`**, as placas **`Configurar Área`**, a **Biblioteca de Presets** e o **Overlay Flutuante** alternam automaticamente para os **ícones nativos do controle Xbox** do jogo (`A`, `B`, `X`, `Y`, `LB`, `RB`, `LS`, `RS`, `D-Pad`).
- **Sem conflito com os controles originais:** usa **`LS` (`L3` — clique no analógico esquerdo)** como modificador universal na fazenda (suprimindo ações conflitantes durante a combinação) e botões simples (`A`, `B`, `X`, `Y`) dentro de cada modo ativo.
- **Navegação 100% no controle:** a Biblioteca de Presets (D-Pad/LS + `A`/`X`/`Y`/`LB`/`RB`/`B`), o menu `Start → Mods` (`LB`/`RB` para páginas), a aba `Cores` (`RS` ou `◄ RS ►`) e o Overlay Flutuante funcionam sem precisar tocar no mouse.

---

## ⌨️🎮 Atalhos no Jogo (Teclado/Mouse e Controle Xbox)

| Teclado / Mouse | Controle Xbox | Função |
|---|---|---|
| **`ESC → Mods`** | **`Menu (Start) → Mods`** (`LB`/`RB` páginas) | Abre o Mod Menu nativo paginado (17 chaves independentes) |
| **`V`** (nas abas `Cores` / `DLCs`) | **`RS` (`R3`)** ou **`◄ RS ►`** | Alterna a cor (aba `Cores`) ou a DLC (aba `DLCs`) |
| **`F11`** (na fazenda) | **`LS + View (Back)`** | Abre o **Menu de Itens de Evento** para liberar itens individualmente |
| **Clique Esq.** (no modo Terreno) | **`A`** (`RS` alterna Elevar/Rebaixar, **`B`** cancela) | Marca Ponto A → Ponto B para elevar, rebaixar ou trocar estilo de borda em área |
| **`F4`** (1ª / 2ª vez) | **`LS + B`** (Canto A) → **`A`** (Confirmar) | Seleciona Canto A → Canto B para **Reciclar Área** (preview vermelho + diálogo nativo) |
| **`F5`** (no menu da placa) | **`RB`** | Replica a configuração atual para todas as placas idênticas na fazenda |
| **`F6`** (1ª / 2ª vez) | **`LS + X`** (Canto A) → **`A`** (Salvar) | Copia a área selecionada (perímetro azul → flash verde) e abre o **Preview 3D** |
| **Clique Esquerdo** (Preview 3D) | **`A`** | Confirma e cola os itens no local do Preview 3D |
| **`R`** (Preview 3D) | **`X`** | Gira o blueprint em 90° no Preview 3D |
| **`G`** (Preview 3D) | **`Y`** | Salva a área copiada atual como Preset permanente em disco |
| **`F7`** | **`LS + Y`** | Reabre o preview da última área salva (ou cola) |
| **`F10`** | **`LS + RB`** (`D-Pad ↕`, `A`, `X`, `Y`, `LB`/`RB`, `B`) | Abre e navega pela biblioteca de Presets de Blueprints salvos em disco |
| **`ESC`** | **`B`** | Sai do modo seleção / preview / reciclagem / presets (sem abrir pausa junto) |
| **`F8`** / **`F9`** | **`LS + LB`** / **`LS + RS`** (`LS + ↕/↔/A` aberto) | Mostra/oculta, minimiza e navega pelo overlay flutuante de desbloqueios |

---

## 🚀 Instalação Rápida

1. Baixe este repositório (**Code → Download ZIP**) e extraia em qualquer pasta.
2. Dê duplo clique em **`instalar.bat`** (ele detecta a pasta do *Farm Together 2* na Steam, instala o **BepInEx 6 IL2CPP** oficial se ainda não estiver instalado e copia o mod pronto).
3. Abra o **Farm Together 2** pela Steam.

Para instalação manual, configuração ou compilação a partir do código-fonte, consulte o [TUTORIAL.md](TUTORIAL.md).

---

## 📁 Estrutura do Repositório

```text
FarmTogether2Mod/
├── README.md                                  # Visão geral do projeto
├── TUTORIAL.md                                # Tutorial detalhado de instalação, uso e compilação
├── instalar.bat                               # Instalador automático (duplo clique)
├── instalar.ps1                               # Script PowerShell do instalador automático
├── dist/
│   └── BepInEx/
│       ├── plugins/UnlockHelper/
│       │   └── UnlockHelper.dll               # Mod já compilado pronto para uso (v1.9.0)
│       └── config/
│           └── com.unlockhelper.ft2.cfg       # Configuração padrão
└── src/
    └── UnlockHelper/                          # Código-fonte completo em C# (.NET 6 / BepInEx 6 IL2CPP) + Assets PNG
```

---

## ⚠️ Aviso

Este mod não inclui nenhum arquivo proprietário do *Farm Together 2*. O carregador **BepInEx 6 (IL2CPP)** é baixado diretamente do portal oficial [builds.bepinex.dev](https://builds.bepinex.dev/projects/bepinex_be).
