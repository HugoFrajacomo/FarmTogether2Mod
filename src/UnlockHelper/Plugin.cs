using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace UnlockHelper;

[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
public class Plugin : BasePlugin
{
    public const string PluginGuid = "com.unlockhelper.ft2";
    public const string PluginName = "Farm Together 2 Unlock Helper";
#if STEAMDECK
    public const string PluginVersion = "1.7.1-steamdeck";
#else
    public const string PluginVersion = "1.9.0";
#endif

    internal static Plugin Instance;
    internal static ManualLogSource Logger;

    // 15 independent feature toggles managed by the native Mod Menu (Pause -> Mods)
    internal static ConfigEntry<bool> EnableShopBadges;
    internal static ConfigEntry<bool> EnableShopSortPriority;
    internal static ConfigEntry<bool> EnableShopUnlocksTab;
    internal static ConfigEntry<bool> EnableShopColorsTab;
    internal static ConfigEntry<bool> EnableShopDlcPreviewTab;
    internal static ConfigEntry<bool> EnableShopUnlockDetails;
    internal static ConfigEntry<bool> EnableShopProfitPerHour;
    internal static ConfigEntry<bool> EnableShopQuestAlerts;
    internal static ConfigEntry<bool> EnableUnlockOverlay;
    internal static ConfigEntry<bool> EnableAreaCopyPaste;
    internal static ConfigEntry<bool> EnableSignSync;
    internal static ConfigEntry<bool> EnableBlueprintPresets;
    internal static ConfigEntry<bool> EnableCoverageOverlay;
    internal static ConfigEntry<bool> EnableAreaRecycle;
    internal static ConfigEntry<bool> EnableAreaTerraform;
    internal static ConfigEntry<bool> EnableFarmhandMapOverlay;
    internal static ConfigEntry<bool> EnableEventUnlocker;

    // Extra overlay default preferences
    internal static ConfigEntry<bool> ShowOnStart;
    internal static ConfigEntry<bool> DefaultOnlyCurrentSeason;
    internal static ConfigEntry<bool> DefaultOnlyUnlockedSources;

    private Harmony _harmony;

    public override void Load()
    {
        Instance = this;
        Logger = Log;

        ShowOnStart = Config.Bind(
            "Overlay",
            "ShowOnStart",
            false,
            "Mostrar o overlay flutuante (F8) automaticamente ao entrar em uma fazenda.");

        EnableShopBadges = Config.Bind(
            "Loja",
            "EnableShopBadges",
            true,
            "Mostrar indicador de nível [Nv.X/Y] nos itens da loja.");

        EnableShopSortPriority = Config.Bind(
            "Loja",
            "EnableShopSortPriority",
            true,
            "Colocar itens que desbloqueiam outros no início de suas categorias na loja.");

        EnableShopUnlocksTab = Config.Bind(
            "Loja",
            "EnableShopUnlocksTab",
            true,
            "Adicionar a aba 'Desbloqueios' na loja da fazenda.");

        EnableShopColorsTab = Config.Bind(
            "Loja",
            "EnableShopColorsTab",
            true,
            "Adicionar a aba 'Cores' na loja com filtro visual por cor e pré-seleção automática das variantes.");

        EnableShopDlcPreviewTab = Config.Bind(
            "Loja",
            "EnableShopDlcPreviewTab",
            true,
            "Adicionar a aba 'DLCs' (somente visualização) na loja para inspecionar itens de DLCs não adquiridas ou não lançadas.");

        EnableShopUnlockDetails = Config.Bind(
            "Loja",
            "EnableShopUnlockDetails",
            true,
            "Mostrar qual item será desbloqueado e quantos já estão na fazenda nos detalhes da loja.");

        EnableShopProfitPerHour = Config.Bind(
            "Loja",
            "EnableShopProfitPerHour",
            true,
            "Mostrar Lucro Líquido/h e XP/h nos detalhes da loja.");

        EnableShopQuestAlerts = Config.Bind(
            "Loja",
            "EnableShopQuestAlerts",
            true,
            "Mostrar progresso da missão, selo de 0 plantados e priorizar missões sem plantio na loja.");

        EnableUnlockOverlay = Config.Bind(
            "Mods",
            "EnableUnlockOverlay",
            true,
            "Habilitar o overlay flutuante de desbloqueios (F8 / F9).");

        EnableAreaCopyPaste = Config.Bind(
            "Mods",
            "EnableAreaCopyPaste",
            true,
            "Habilitar a ferramenta de Copiar e Colar Área com Preview 3D (F6 / Clique Esq. / R).");

        EnableSignSync = Config.Bind(
            "Mods",
            "EnableSignSync",
            true,
            "Habilitar o botão [F5] Replicar em placas de área idênticas.");

        EnableBlueprintPresets = Config.Bind(
            "Mods",
            "EnableBlueprintPresets",
            true,
            "Habilitar a biblioteca de Presets de Blueprints salvos em disco (G no Preview / F10 na fazenda).");

        EnableCoverageOverlay = Config.Bind(
            "Mods",
            "EnableCoverageOverlay",
            true,
            "Mostrar sobreposição de alcance ao segurar Aspersores ou Peões para posicionar.");

        EnableAreaRecycle = Config.Bind(
            "Mods",
            "EnableAreaRecycle",
            true,
            "Habilitar a ferramenta de Reciclar Área Retangular com preview e confirmação (F4).");

        EnableAreaTerraform = Config.Bind(
            "Mods",
            "EnableAreaTerraform",
            true,
            "Habilitar seleção de área (Ponto A -> Ponto B com Clique Esq.) ao ajustar colinas, declives e bordas do terreno.");

        EnableFarmhandMapOverlay = Config.Bind(
            "Mods",
            "EnableFarmhandMapOverlay",
            true,
            "Destacar no mapa da fazenda (M) a área de atuação de cada Barraca do Ajudante.");

        EnableEventUnlocker = Config.Bind(
            "Mods",
            "EnableEventUnlocker",
            true,
            "Habilitar o menu de desbloqueio individual de Itens de Evento (F11 / LS+View).");

        DefaultOnlyCurrentSeason = Config.Bind(
            "Filtros",
            "OnlyCurrentSeason",
            true,
            "Filtrar inicialmente apenas itens que podem ser plantados na estação atual.");

        DefaultOnlyUnlockedSources = Config.Bind(
            "Filtros",
            "OnlyUnlockedSources",
            true,
            "Mostrar inicialmente apenas itens que você já desbloqueou para plantar.");

        AddComponent<GamepadHelper>();
        AddComponent<MultiplayerSyncQueue>();
        AddComponent<OverlayBehaviour>();
        AddComponent<BlueprintBehaviour>();
        AddComponent<BlueprintLibraryUI>();
        AddComponent<EventUnlockerUI>();
        AddComponent<CoverageOverlayBehaviour>();
        AddComponent<AreaRecycleBehaviour>();
        AddComponent<AreaTerraformBehaviour>();
        AddComponent<SignSyncBehaviour>();
        AddComponent<ShopColorFilterUI>();
        AddComponent<ShopDlcFilterUI>();
        AddComponent<ModMenuBehaviour>();

        try
        {
            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll(typeof(ShopBadgePatch));
            _harmony.PatchAll(typeof(FarmhandMapOverlay));
            int patchCount = 0;
            foreach (var _ in _harmony.GetPatchedMethods()) patchCount++;
            Logger.LogInfo($"Patches aplicados com sucesso ({patchCount} métodos).");
        }
        catch (Exception ex)
        {
            Logger.LogWarning($"Não foi possível aplicar alguns patches: {ex}");
        }

        Logger.LogInfo($"{PluginName} v{PluginVersion} carregado! Abra o Menu de Pausa (ESC) -> Mods para gerenciar os recursos.");
    }
}
