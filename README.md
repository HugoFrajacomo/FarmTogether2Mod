# Farm Together 2 — Unlock Helper & Area Copy-Paste Mod

Mod para **Farm Together 2** (BepInEx 6 IL2CPP) totalmente integrado à interface nativa do jogo para auxiliar na progressão de desbloqueios, rentabilidade, missões, construção rápida e gerenciamento de placas de área.

> 📖 **Quer o guia completo passo a passo?** Leia o [TUTORIAL.md](TUTORIAL.md).

---

## ✨ Recursos

### 1. Mod Menu Nativo com Paginação no Menu de Pausa (`ESC → Mods`)
- Botão nativo **`Mods`** integrado diretamente no **Menu de Pausa (`ESC`)** com troca *in-place* no próprio painel (perfeitamente alinhado em 16:9 e Ultrawide) e paginação de até **8 mods por página** (`[◀ Ant.] | [Voltar] | [Próx. ▶]`).
- **9 chaves independentes (`Ativado` / `Desativado`)** com efeito imediato em tempo real e salvamento automático:
  - Indicadores na Loja `[Nv.X/Y]`
  - Ordenação na Loja
  - Aba `"Desbloqueios"`
  - Detalhes de Desbloqueio (nome do item + quantidade na fazenda)
  - Lucro e XP por Hora
  - Alertas de Missão na Loja
  - Overlay Flutuante (`F8`)
  - Copiar e Colar Área (`F6`)
  - Replicar Placas (`F5`)

### 2. Loja e Progressão (100% Integrado à UI do Jogo)
- **Indicador `[Nv.X/Y]` em preto e negrito** diretamente nos cards da loja para itens que ainda desbloqueiam novos itens.
- **Nova aba `"Desbloqueios"` com ícone próprio** (silhueta branca de cadeado aberto com estrela no estilo oficial do jogo), reunindo todos os itens liberados que ainda desbloqueiam novos itens, **separados apenas por estações**.
- **Detalhes enriquecidos no painel direito da loja (`ShopFarmDetailsWidget`):**
  - **`Desbloqueia`**: mostra o nome exato do próximo item + nível necessário.
  - **`Na fazenda`**: mostra quantos daquele item já estão plantados/colocados na fazenda atual.
  - **`Lucro/hora` e `XP/hora`**: calcula o **Lucro Líquido/h** (descontando custo de replantio em plantações/ervas) e **XP/h** com os ícones nativos de moedas e XP do jogo.
  - **`Missão`**: exibe o progresso atual da missão e alerta quando há `0 plantados`.
- **Alertas e prioridade de Missões na loja:** cards de itens pedidos em missões ativas exibem o progresso **`[120/250]`** + **selo visual `!`** no canto superior direito quando há **0 plantados**, subindo automaticamente para o topo da categoria.
- **Overlay flutuante opcional (`F8`):** mostra nível atual/alvo, barra de XP, quantos já estão plantados e o que será desbloqueado.

### 3. Copiar e Colar Áreas com Preview 3D (100% HUD Nativa)
- **Totalmente integrado à HUD oficial do jogo** (zero janelas escuras):
  - **Barra de ações nativa no rodapé (`WidgetActions`):** exibe `[F6] Copiar Área` (e `[F7] Colar Área` quando há cópia salva) na fazenda e troca automaticamente para `[Clique Esq.] Colar`, `[R] Girar 90°`, `[F6] Nova Cópia` e `[ESC] Cancelar` durante o uso.
  - **Banner de modo no topo (`WidgetPlayerMode`):** mostra `Modo Copiar Área` / `Modo Colar Área` e confirmações rápidas ao salvar ou colar.
  - **Card de resumo nativo (`WidgetCurrentItem`):** mostra dimensões, itens prontos/bloqueados e custo estimado com os ícones nativos de moedas, diamantes e medalhas.
- **Seleção e Preview 3D no mapa:** perímetro tracejado azul expansível ao selecionar (`F6`), flash verde de confirmação ao salvar, e modelos 3D fantasmas (**verde** = válido, **vermelho** = bloqueado).
- **Reproduz tudo automaticamente:** plantações, ervas, árvores, flores, animais, peixes, estradas, decorações/construções (com rotação), aspersores, cercas, pisos e solo arado.
- **Rotação em 90° (`R`)** e **colar com clique esquerdo do mouse** (sem acionar o plantio normal do clique enquanto o preview está ativo).

### 4. Replicar Configuração em Placas de Área Idênticas (`F5`)
- Adiciona o **botão nativo `[F5] Replicar (X)`** diretamente no rodapé do menu **Configurar Área** (ao lado de **Voltar | Copiar**) em todas as placas delimitadoras (*Placa com Seta, Outdoor com Setas, Placa de Galinha com Seta, Placa de Morango com Seta, Letreiro Cibernético com Setas, Placa Zen com Luz, Placa Assustadora com Luz, Placa Fofa com Seta*, etc.).
- Replica **Largura, Profundidade, Plantar #1–#4, Exigir replantio e Apenas plantas de missões** para **todas as placas idênticas** da fazenda, sem afetar placas de outros modelos.

---

## ⌨️ Atalhos no Jogo

| Tecla / Ação | Função |
|---|---|
| **`ESC → Mods`** | Abre o Mod Menu nativo paginado (9 chaves independentes) |
| **`F5`** (no menu da placa) | Replica a configuração atual para todas as placas idênticas na fazenda |
| **`F6`** (1ª vez) | Marca o 1º canto da área a copiar (perímetro tracejado azul) |
| **`F6`** (2ª vez) | Salva a área copiada (flash verde) e ativa o **Preview 3D** |
| **Clique Esquerdo** | Confirma e cola os itens no local do Preview 3D |
| **`R`** | Gira o blueprint em 90° no Preview 3D |
| **`F7`** | Reabre o preview da última área salva (ou cola) |
| **`ESC`** | Sai do modo seleção / preview (sem abrir o menu de pausa junto) |
| **`F8`** | Mostra / oculta o overlay flutuante de desbloqueios |
| **`F9`** | Minimiza / restaura o overlay flutuante |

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
│       │   └── UnlockHelper.dll               # Mod já compilado pronto para uso (v1.2.0)
│       └── config/
│           └── com.unlockhelper.ft2.cfg       # Configuração padrão
└── src/
    └── UnlockHelper/                          # Código-fonte completo em C# (.NET 6 / BepInEx 6 IL2CPP) + Assets PNG
```

---

## ⚠️ Aviso

Este mod não inclui nenhum arquivo proprietário do *Farm Together 2*. O carregador **BepInEx 6 (IL2CPP)** é baixado diretamente do portal oficial [builds.bepinex.dev](https://builds.bepinex.dev/projects/bepinex_be).
