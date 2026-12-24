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
    public const string PluginVersion = "1.1.0";

    internal static Plugin Instance;
    internal static ManualLogSource Logger;

    // 6 independent feature toggles managed by the native Mod Menu (Pause -> Mods)
    internal static ConfigEntry<bool> EnableShopBadges;
    internal static ConfigEntry<bool> EnableShopSortPriority;
    internal static ConfigEntry<bool> EnableShopUnlocksTab;
    internal static ConfigEntry<bool> EnableUnlockOverlay;
    internal static ConfigEntry<bool> EnableAreaCopyPaste;
    internal static ConfigEntry<bool> EnableSignSync;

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

        AddComponent<OverlayBehaviour>();
        AddComponent<BlueprintBehaviour>();
        AddComponent<SignSyncBehaviour>();
        AddComponent<ModMenuBehaviour>();

        try
        {
            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll(typeof(ShopBadgePatch));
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
