# Tutorial Completo — Farm Together 2 Unlock Helper & Area Copy-Paste Mod

Este guia explica passo a passo como **instalar**, **usar**, **configurar**, **compilar** e **desinstalar** o mod no **Farm Together 2 (PC / Steam)**.

---

## 📋 Pré-requisitos

- **Farm Together 2** instalado no Windows via Steam (versão x64 / Unity IL2CPP).
- Conexão com a internet apenas na primeira instalação (para baixar o **BepInEx 6 IL2CPP** e gerar os arquivos de interoperabilidade).

---

## ⚡ Método 1: Instalação Automática no Windows (Recomendado)

1. No GitHub, clique em **Code → Download ZIP** e extraia a pasta do repositório no seu PC.
2. Abra a pasta extraída e dê duplo clique em **`instalar.bat`**.
3. O instalador vai:
   - Procurar automaticamente a pasta do *Farm Together 2* em todas as suas bibliotecas da Steam (se não achar, basta colar o caminho da pasta do jogo).
   - Baixar e extrair a versão oficial mais recente do **BepInEx 6 (Unity IL2CPP win-x64)** caso ainda não esteja instalado.
   - Copiar `UnlockHelper.dll` para `BepInEx\plugins\UnlockHelper\` e a configuração padrão para `BepInEx\config\`.
4. **Abra o Farm Together 2 pela Steam.**
   - Na **primeira vez** que o jogo abrir com o BepInEx, o carregamento pode demorar cerca de **20 a 40 segundos a mais** enquanto o BepInEx gera a pasta `BepInEx\interop`. Nas próximas vezes, o jogo abre na velocidade normal.

---

## 🎮 Método 1B: Instalação 1-Clique no Steam Deck (`.AppImage`)

O *Farm Together 2* roda no Steam Deck via **Proton** e possui uma build dedicada **`v1.7.1-steamdeck`** (isolada da versão de Windows, com proteção extra para chamadas Win32 no Wine/Proton e fontes IMGUI ampliadas para a tela de 7" em `1280×800`).

1. Mude para o **Modo Desktop** no Steam Deck e abra o navegador.
2. Baixe **`FarmTogether2Mod-SteamDeck-x86_64.AppImage`** na página de [**Releases**](https://github.com/HugoFrajacomo/FarmTogether2Mod/releases).
3. Na primeira vez, clique com o botão direito (`L2`) no arquivo → **Propriedades → Permissões → marcar "É executável"** e dê duplo clique.
4. No menu nativo (`kdialog`), clique em **Instalar / Atualizar Mod**:
   - O instalador detecta automaticamente o jogo no **SSD interno** ou em qualquer **cartão microSD**.
   - Se o **BepInEx 6 (IL2CPP)** ainda não estiver instalado, ele é copiado diretamente do próprio `.AppImage` (**100% offline**, sem precisar baixar nada na hora).
   - Instala o `UnlockHelper.dll` (`v1.7.1-steamdeck`) preservando suas configurações e presets salvos.
   - **Copia automaticamente** o comando obrigatório do Proton para a área de transferência.
5. **Passo obrigatório na Steam (apenas na 1ª vez):** abra a Steam → **Farm Together 2 → Propriedades → Geral → Opções de Inicialização** e cole:
   ```text
   WINEDLLOVERRIDES="winhttp=n,b" %command%
   ```
6. Volte para o **Modo Jogo** e abra o *Farm Together 2*! (Na 1ª inicialização com BepInEx, aguarde ~30s extras.)

> 💡 O mesmo `.AppImage` também permite **atualizar** o mod com 1 clique, **desinstalar** (apenas o mod ou tudo incluindo BepInEx) ou copiar novamente o comando do Proton.

---

## 🛠️ Método 2: Instalação Manual

Caso prefira fazer tudo manualmente:

### Passo 1 — Localizar a pasta do jogo
1. Na Steam, clique com o botão direito em **Farm Together 2**.
2. Vá em **Gerenciar → Explorar arquivos locais**.
3. Você verá o arquivo `FarmTogether2.exe`. Essa é a **pasta raiz do jogo**.

### Passo 2 — Instalar o BepInEx 6 (IL2CPP win-x64)
1. Acesse o portal oficial de builds do BepInEx:  
   https://builds.bepinex.dev/projects/bepinex_be
2. Baixe o arquivo mais recente com o nome no formato:  
   `BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.XXX+XXXXXXX.zip`  
   > ⚠️ **Importante:** Não use o BepInEx 5 nem versões Mono. O *Farm Together 2* usa **Unity IL2CPP 64-bit**.
3. Extraia **todo o conteúdo** do ZIP diretamente dentro da **pasta raiz do jogo** (ao lado de `FarmTogether2.exe`).  
   Você deve ver `winhttp.dll`, `doorstop_config.ini`, `dotnet/` e `BepInEx/` na raiz.
4. Abra o jogo pela Steam uma vez até o menu principal e feche (isso cria a pasta `BepInEx\plugins` e `BepInEx\interop`).

### Passo 3 — Instalar o Mod
1. Copie a pasta `dist\BepInEx\plugins\UnlockHelper` deste repositório para dentro de:  
   `<Pasta do Jogo>\BepInEx\plugins\UnlockHelper\`
2. (Opcional) Copie `dist\BepInEx\config\com.unlockhelper.ft2.cfg` para:  
   `<Pasta do Jogo>\BepInEx\config\com.unlockhelper.ft2.cfg`
3. Abra o **Farm Together 2** pela Steam e aproveite!

---

## 🎮 Como Usar no Jogo

### 0. Mod Menu Nativo com Paginação (`ESC → Mods`)
- Dentro da fazenda, pressione **`ESC`** para abrir o Menu de Pausa e clique em **`Mods`**.
- As opções do menu de pausa são substituídas no próprio painel pelas **15 chaves independentes (`Ativado` / `Desativado`)**, paginadas em até **8 itens por página** com a barra **`[◀ Ant.] | [Voltar] | [Próx. ▶]`**:
  - `Indicadores na Loja`
  - `Ordenação na Loja`
  - `Aba "Desbloqueios"`
  - `Aba "Cores" na Loja`
  - `Detalhes de Desbloqueio`
  - `Lucro e XP por Hora`
  - `Alertas de Missão na Loja`
  - `Overlay Flutuante (F8)`
  - `Copiar e Colar Área (F6)`
  - `Replicar Placas (F5)`
  - `Presets de Blueprints`
  - `Alcance Aspersores/Peões`
  - `Reciclar Área (F4)`
  - `Terreno em Área`
  - `Áreas dos Ajudantes no Mapa`
- Todas as alterações têm **efeito imediato** e são salvas automaticamente. Clique em **`Voltar`** (ou pressione **`ESC`**) para retornar ao Menu de Pausa.

### 1. Loja, Progressão e Aba "Cores"
- Abra a **Loja da Fazenda** normalmente:
  - Todos os itens que ainda precisam subir de nível para desbloquear outro item exibem **`[Nv.Atual/Alvo]`** em **vermelho e negrito no canto superior direito** do card (ex.: `[Nv.17/20]`).
  - Itens pedidos em **missões ativas** exibem o progresso **`[120/250]`** no card e um **selo `!`** no canto inferior direito quando há **0 plantados**, subindo automaticamente para o topo da categoria (seguidos pelos itens de desbloqueio).
  - Na aba **`Desbloqueios`** (ícone de cadeado aberto com estrela), você vê todos os itens com desbloqueios pendentes **separados apenas por estação**.
  - Na aba **`Cores`** (ícone de paleta de tinta), você vê todos os itens desbloqueados que possuem variantes de cor:
    - Clique em qualquer **bolinha colorida** na barra superior (ou pressione **`V`** / botão **`[V] Cor: ...`** no rodapé) para filtrar por cor (**Vermelho, Laranja, Amarelo, Verde, Ciano, Azul, Roxo, Rosa, Branco, Cinza, Preto, Marrom**).
    - Todos os itens exibidos já ficam **automaticamente setados na variante da cor escolhida** (e você ainda pode apertar `X` em um item para alternar outros tons).
  - No **painel direito de detalhes** de qualquer item, você vê automaticamente **`Missão`** (quando ativo), **`Desbloqueia`** (em 2 linhas com quebra automática), **`Na fazenda`** (quantidade atual), **`Lucro/hora`** (lucro líquido descontando replantio) e **`XP/hora`**.

### 2. Overlay Flutuante de Desbloqueios (`F8`)
- Pressione **`F8`** dentro da fazenda para abrir ou fechar o painel flutuante.
- Pressione **`F9`** para minimizar o painel para uma barra fina.
- Arraste pela barra superior para posicionar onde preferir e use o scroll do mouse (ou `▲ Anterior` / `Próximo ▼`) para navegar.
- Filtre por categoria, **Estação atual**, **Já liberados** e alterne a ordenação entre **Mais perto de desbloquear** e **Não plantados primeiro**.

### 3. Copiar e Colar Áreas com Preview 3D (`F6` / Clique Esquerdo / `R`)
Todo o fluxo é integrado à HUD nativa do jogo (barra de atalhos no rodapé, banner no topo e card nativo de resumo/custo):
1. Na fazenda, o rodapé exibe **`[F6] Copiar Área`**. Vá até o **primeiro canto** da área que deseja copiar e pressione **`F6`**.
   - Um **perímetro tracejado azul** aparecerá no quadrado atual e o banner do topo exibirá `Modo Copiar Área`.
2. **Ande até o canto oposto** — o perímetro azul se expande em tempo real acompanhando a seleção (até `35×35` tiles).
3. Pressione **`F6` novamente** para copiar a área.
   - Um **flash verde 3D** + confirmação no banner nativo do topo confirmam a área salva e o modo **Preview 3D** abre automaticamente.
4. **Ande até o novo local** onde deseja reproduzir a construção:
   - O preview 3D acompanha seus passos mostrando os itens em **verde** (prontos para colar) ou **vermelho** (bloqueados por espaço, chunk travado, fora de estação ou sem saldo).
   - O card nativo da HUD exibe quantos itens estão prontos/bloqueados e o **custo total estimado** com os ícones oficiais de moedas do jogo.
   - Pressione **`R`** para rotacionar toda a área em 90° antes de colocar.
   - Dê **Clique Esquerdo do Mouse** para **colar** tudo automaticamente (plantações, árvores, flores, animais, peixes, estradas, construções/decorações, aspersores, cercas, pisos e solo arado).
   - O preview permanece ativo caso você queira "carimbar" várias cópias seguidas.
   - Pressione **`G`** no Preview 3D para salvar a área copiada em disco com um nome personalizado.
   - Pressione **`ESC`** quando terminar (fecha apenas o modo Copiar/Colar, sem abrir o menu de pausa). Se quiser reutilizar a última área copiada depois, pressione **`F7`** (`[F7] Colar Área` aparece no rodapé).

### 4. Biblioteca de Presets de Blueprints (`G` / `F10`)
- Durante o **Preview 3D**, pressione **`G`** para abrir o campo de texto nativo, digitar um nome (ex.: `"Bloco 6x6 irrigado"`, `"Estrada com postes"`) e salvar em `BepInEx\config\UnlockHelper\Blueprints\*.json`.
- A qualquer momento na fazenda (inclusive após fechar e reabrir o jogo ou em outras fazendas), pressione **`F10`** para abrir a biblioteca de presets:
  - Clique em **Carregar** para abrir o preset diretamente no Preview 3D pronto para posicionar/girar/colar.
  - Clique em **Excluir** para remover um preset com diálogo nativo de confirmação.
  - Pressione **`ESC`** ou **`F10`** novamente para fechar.

### 5. Sobreposição de Alcance de Aspersores e Peões
- Basta selecionar um **Aspersor** (`3×3`) ou um **Peão** (`13×13`) na loja da fazenda para posicionar:
  - A cobertura dos aspersores/peões já colocados próximos aparece em **ciano**;
  - A nova área coberta pela posição atual aparece em **verde-água**;
  - Tiles com **sobreposição (2 ou mais cobrindo o mesmo quadrado)** ficam destacados em **âmbar/laranja**, facilitando o alinhamento perfeito sem desperdício.

### 6. Reciclar Área Retangular (`F4`)
1. Vá até o primeiro canto da área que deseja limpar e pressione **`F4`** (perímetro vermelho tracejado + card nativo mostrando a quantidade de itens e o reembolso estimado).
2. Caminhe até o canto oposto e pressione **`F4`** novamente para abrir o diálogo nativo **Sim/Não** com o reembolso total normal do jogo.
3. Confirme (**Sim / Enter**) para reciclar plantações, árvores, flores, animais, lagos, estradas, aspersores, construções/decorações e cercas da quadra inteira (Casas, Minas, estruturas internas e construções parciais são protegidas automaticamente). Pressione **`ESC`** para cancelar a qualquer momento.

### 7. Terreno em Área (Colinas, Declives e Estilo de Borda)
Funciona automaticamente ao selecionar qualquer ferramenta de terreno na loja (Elevação/Declive ou Estilo de Borda):
1. Dê o **1º Clique Esquerdo** no **Ponto A** — um preview 3D colorido aparece (**verde** = Elevar, **laranja** = Rebaixar, **roxo** = Estilo de Borda, **vermelho** = Bloqueado).
2. Caminhe até o **Ponto B** (você pode apertar **`Z`** a qualquer momento para alternar **Elevar ↔ Rebaixar** ao vivo).
3. Dê o **2º Clique Esquerdo** para aplicar `+1`/`-1` nível ou a troca de rampa/parede em toda a área selecionada (para ajustar apenas 1 tile, basta dar 2 cliques no mesmo tile).
4. Pressione **`ESC`** 1 vez para cancelar apenas a seleção atual mantendo a ferramenta na mão, ou 2 vezes para sair do modo terreno.

### 8. Replicar Configuração em Placas de Área Idênticas (`F5` / `RB`)
Funciona com todas as placas delimitadoras de plantio (*Placa com Seta, Outdoor com Setas, Placa de Galinha com Seta, Placa de Morango com Seta, Letreiro Cibernético com Setas, Placa Zen com Luz, Placa Assustadora com Luz, Placa Fofa com Seta*, etc.):
1. Abra o menu **Configurar Área** em uma placa e ajuste **Largura**, **Profundidade**, **Plantar #1–#4**, **Exigir replantio** e **Apenas plantas de missões**.
2. Clique no botão **`[F5] Replicar (X)`** no rodapé do menu (ao lado de **Voltar | Copiar**), pressione **`F5`** no teclado ou **`RB`** no controle Xbox.
3. A configuração será enviada automaticamente para **todas as placas exatamente iguais** na fazenda (por exemplo, de *Placa Zen com Luz* para todas as outras *Placas Zen com Luz*, sem alterar nenhuma *Placa Assustadora com Luz* ou outro modelo).

### 9. Usando com Controle Xbox
Todos os mods funcionam nativamente no controle Xbox, trocando automaticamente os ícones da interface para os botões oficiais do Xbox assim que você usa o controle:
- **Na fazenda (modificador `LS` = clique no analógico esquerdo / L3):**
  - **`LS + X`**: iniciar **Copiar Área** (depois **`A`** confirma o Canto B e **`B`** cancela).
  - **`LS + Y`**: abrir Preview / **Colar última área**.
  - **`LS + RB`**: abrir a **Biblioteca de Presets** (`D-Pad/LS ↕` navega, **`A`** Carrega, **`X`** Exclui, **`Y`** Salva cópia atual, **`LB`/`RB`** troca página, **`B`** Fecha).
  - **`LS + B`**: iniciar **Reciclar Área** (depois **`A`** confirma o Canto B para abrir o diálogo Sim/Não, e **`B`** cancela).
  - **`LS + LB`** / **`LS + RS`**: Mostrar/Ocultar ou Minimizar o **Overlay Flutuante** (com ele aberto, **`LS + ↕`** rola, **`LS + ↔`** troca categoria e **`LS + A`** alterna filtros).
- **No Preview 3D de Colagem:** **`A`** Cola • **`X`** Gira 90° • **`Y`** Salva Preset • **`LS + X`** Nova Cópia • **`B`** Sai (`RB` continua livre para a câmera).
- **No Modo Terreno em Área:** **1º `A`** marca Canto A • **2º `A`** aplica na área • **`RS` (`R3`)** alterna Elevar/Rebaixar • **`B`** cancela seleção.
- **Na Aba `"Cores"` da Loja:** clique em **`RS` (`R3`)** ou mova o **Analógico Direito `◄ / ►`** para filtrar por cor.
- **No Menu `Start → Mods`:** navegue com `D-Pad/LS`, confirme com **`A`**, troque de página com **`LB`/`RB`** e volte com **`B`**.

---

## ⚙️ Configuração (`com.unlockhelper.ft2.cfg`)

Após rodar o jogo uma vez, você pode editar as opções em:  
`<Pasta do Jogo>\BepInEx\config\com.unlockhelper.ft2.cfg`

```ini
[Filtros]
OnlyCurrentSeason = true
OnlyUnlockedSources = true

[Loja]
EnableShopBadges = true
EnableShopSortPriority = true
EnableShopUnlocksTab = true
EnableShopColorsTab = true
EnableShopUnlockDetails = true
EnableShopProfitPerHour = true
EnableShopQuestAlerts = true

[Mods]
EnableUnlockOverlay = true
EnableAreaCopyPaste = true
EnableSignSync = true
EnableBlueprintPresets = true
EnableCoverageOverlay = true
EnableAreaRecycle = true
EnableAreaTerraform = true
EnableFarmhandMapOverlay = true

[Overlay]
ShowOnStart = false
```

---

## 💻 Compilando a partir do Código-Fonte (Opcional)

Se quiser modificar e recompilar o mod você mesmo:

1. Instale o [.NET 6.0 SDK](https://dotnet.microsoft.com/download/dotnet/6.0).
2. Certifique-se de que o **BepInEx 6 IL2CPP** já foi inicializado pelo menos uma vez no jogo (para que as DLLs existam em `BepInEx\core` e `BepInEx\interop`).
3. No PowerShell, dentro da pasta `src\UnlockHelper`, execute:

```powershell
dotnet build -c Release -p:GameDir="C:\Program Files (x86)\Steam\steamapps\common\Farm Together 2"
```

*(Substitua o caminho em `GameDir` pela pasta onde o seu Farm Together 2 está instalado.)*

A DLL compilada será gerada em `src\UnlockHelper\bin\Release\UnlockHelper.dll` — copie-a para `<Pasta do Jogo>\BepInEx\plugins\UnlockHelper\UnlockHelper.dll` com o jogo fechado.

---

## 🧹 Como Desinstalar

- **Remover apenas este mod:** apague a pasta `<Pasta do Jogo>\BepInEx\plugins\UnlockHelper`.
- **Remover completamente o BepInEx e todos os mods:** apague da pasta raiz do jogo os itens:
  - `BepInEx/`
  - `dotnet/`
  - `winhttp.dll`
  - `doorstop_config.ini`
  - `.doorstop_version`
  - `changelog.txt`

---

## ❓ Solução de Problemas

- **O jogo fechou ou o mod não carregou após uma atualização do Farm Together 2:** apague a pasta `BepInEx\interop` e abra o jogo novamente para o BepInEx regenerar as referências da nova versão.
- **Erro ao copiar `UnlockHelper.dll`:** certifique-se de que o *Farm Together 2* está totalmente fechado antes de substituir a DLL.
- **Consultar logs de erro:** verifique o arquivo `<Pasta do Jogo>\BepInEx\LogOutput.log`.
