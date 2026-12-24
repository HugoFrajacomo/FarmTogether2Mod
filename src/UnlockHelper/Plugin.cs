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
    public const string PluginVersion = "1.0.0";

    internal static ManualLogSource Logger;
    internal static ConfigEntry<bool> ShowOnStart;
    internal static ConfigEntry<bool> EnableShopBadges;
    internal static ConfigEntry<bool> DefaultOnlyCurrentSeason;
    internal static ConfigEntry<bool> DefaultOnlyUnlockedSources;

    private Harmony _harmony;

    public override void Load()
    {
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
            "Mostrar indicador de nível necessário diretamente nos itens da loja.");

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

        try
        {
            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll(typeof(ShopBadgePatch));
            int patchCount = 0;
            foreach (var _ in _harmony.GetPatchedMethods()) patchCount++;
            Logger.LogInfo($"Patches da loja aplicados com sucesso ({patchCount} métodos).");
        }
        catch (Exception ex)
        {
            Logger.LogWarning($"Não foi possível aplicar o patch da loja (o overlay continuará funcionando): {ex}");
        }

        Logger.LogInfo($"{PluginName} v{PluginVersion} carregado! Use F8 para mostrar/ocultar e F9 para minimizar.");
    }
}
