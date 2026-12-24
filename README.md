# Farm Together 2 — Unlock Helper & Area Copy-Paste Mod

Mod para **Farm Together 2** (BepInEx 6 IL2CPP) focado em qualidade de vida para progressão de desbloqueios e construção rápida na fazenda.

> 📖 **Quer o guia completo passo a passo?** Leia o [TUTORIAL.md](TUTORIAL.md).

---

## ✨ Recursos

### 1. Auxiliar de Desbloqueios na Loja e Overlay
- **Indicador `[Nv.X/Y]` em preto e negrito** diretamente nos cards da loja para todos os itens que ainda precisam subir de nível para desbloquear novos itens.
- **Ordenação inteligente nas categorias da loja:** em cada categoria (Plantações, Árvores, Flores, Animais, Peixes, Ervas), os itens já liberados que desbloqueiam outros itens sobem automaticamente para o **início da lista**.
- **Nova aba `"Desbloqueios"` na loja da fazenda:** reúne em um único lugar todos os itens liberados que ainda desbloqueiam novos itens, **separados apenas por estações** (estação atual → todas as estações → próximas estações).
- **Overlay flutuante opcional (`F8`):** mostra nível atual/alvo, barra de XP, quantos já estão plantados na fazenda e exatamente qual item será desbloqueado.

### 2. Copiar e Colar Áreas com Preview 3D
- **Seleção visual no mapa (`F6`):** marca o 1º vértice com um **perímetro tracejado azul** que se expande em tempo real conforme você anda até o vértice oposto.
- **Feedback visual ao salvar:** ao pressionar `F6` no 2º vértice, um **flash verde** confirma a área salva e abre o preview 3D.
- **Preview 3D ao vivo:** acompanha seus passos mostrando modelos 3D translúcidos e perímetro tracejado (**verde** = válido, **vermelho** = bloqueado/sem saldo/fora de estação), além do custo estimado antes de colocar.
- **Suporte completo:** reproduz plantações, ervas, árvores, flores, animais, peixes, estradas, decorações/construções (com rotação), aspersores, cercas, pisos e solo arado.
- **Rotação em 90° (`R`)** e **colar com clique esquerdo do mouse** (bloqueando temporariamente a ação normal do clique para não plantar itens acidentalmente).

### 3. Replicar Configuração em Placas de Área Idênticas (`F5`)
- Adiciona um **botão nativo `[F5] Replicar (X)`** diretamente no rodapé do menu **Configurar Área** (ao lado de **Voltar | Copiar**) em todas as placas delimitadoras (*Placa com Seta, Outdoor com Setas, Placa de Galinha com Seta, Placa de Morango com Seta, Letreiro Cibernético com Setas, Placa Zen com Luz, Placa Assustadora com Luz, Placa Fofa com Seta*, etc.).
- Replica **Largura, Profundidade, Plantar #1–#4, Exigir replantio e Apenas plantas de missões** para **todas as placas idênticas** da fazenda, sem afetar placas de outros modelos.

---

## ⌨️ Atalhos no Jogo

| Tecla / Ação | Função |
|---|---|
| **`F5`** (no menu da placa) | Replica a configuração atual para todas as placas idênticas na fazenda |
| **`F6`** (1ª vez) | Marca o 1º canto da área a copiar (perímetro tracejado azul) |
| **`F6`** (2ª vez) | Salva a área copiada (flash verde) e ativa o **Preview 3D** |
| **Clique Esquerdo** | Confirma e cola os itens no local do Preview 3D |
| **`R`** | Gira o blueprint em 90° no Preview 3D |
| **`F7`** | Reabre o preview da última área salva (ou cola) |
| **`ESC`** | Sai do modo seleção / preview |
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
│       │   └── UnlockHelper.dll               # Mod já compilado pronto para uso
│       └── config/
│           └── com.unlockhelper.ft2.cfg       # Configuração padrão
└── src/
    └── UnlockHelper/                          # Código-fonte completo em C# (.NET 6 / BepInEx 6 IL2CPP)
```

---

## ⚠️ Aviso

Este mod não inclui nenhum arquivo proprietário do *Farm Together 2*. O carregador **BepInEx 6 (IL2CPP)** é baixado diretamente do portal oficial [builds.bepinex.dev](https://builds.bepinex.dev/projects/bepinex_be).
