using System;
using System.Collections.Generic;
using HarmonyLib;
using Logic;
using Logic.Definition;
using Logic.Farm;
using UnityEngine;

namespace UnlockHelper;

[HarmonyPatch]
public static class ShopBadgePatch
{
    // Tracks the custom "Desbloqueios" tab index per active ShopFarmScreen instance
    private static readonly Dictionary<IntPtr, int> _unlockTabIndices = new();

    private static readonly string[] PreferredTabSprites =
    {
        "Icon_Unlock",
        "Unlock",
        "Icon_Level",
        "Level",
        "Experience",
        "Star",
        "Quest"
    };

    internal static bool IsUnlockTab(ShopFarmScreen screen, int categoryIndex)
    {
        if (Plugin.EnableShopUnlocksTab != null && !Plugin.EnableShopUnlocksTab.Value) return false;
        if (screen == null) return false;
        if (screen.ShopMode != ShopFarmScreen.ShopModes.Standard) return false;
        return _unlockTabIndices.TryGetValue(screen.Pointer, out int unlockIdx) && categoryIndex == unlockIdx;
    }

    // 1. Add black [Nv.X/Y] badge on shop item buttons
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.SetupItemButton))]
    [HarmonyPostfix]
    public static void SetupItemButton_Postfix(ItemListButton button)
    {
        if (Plugin.EnableShopBadges != null && !Plugin.EnableShopBadges.Value) return;
        if (button == null || button.Definition == null) return;

        try
        {
            int hash = button.Definition.Hash;
            if (!UnlockTracker.TryGetByHash(hash, out var entry)) return;
            if (entry.Targets.Count == 0) return;

            var label = button.Label;
            if (label == null) return;

            string current = label.text ?? string.Empty;
            string badge = $" <color=#000000><b>[Nv.{entry.CurrentLevel}/{entry.NextRequiredLevel}]</b></color>";
            if (!current.Contains("[Nv."))
            {
                label.text = current + badge;
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogDebug($"SetupItemButton_Postfix erro: {ex.Message}");
        }
    }

    // 2. Add +1 category tab ("Desbloqueios") in Standard shop mode
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.GetCategoryCount))]
    [HarmonyPostfix]
    public static void GetCategoryCount_Postfix(ShopFarmScreen __instance, ref int __result)
    {
        if (__instance == null) return;
        if (Plugin.EnableShopUnlocksTab != null && !Plugin.EnableShopUnlocksTab.Value)
        {
            _unlockTabIndices.Remove(__instance.Pointer);
            return;
        }
        if (__instance.ShopMode != ShopFarmScreen.ShopModes.Standard) return;

        int unlockIdx = __result;
        _unlockTabIndices[__instance.Pointer] = unlockIdx;
        __result = unlockIdx + 1;
    }

    // 3. Name for the new tab
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.GetCategoryName), new[] { typeof(int) })]
    [HarmonyPrefix]
    public static bool GetCategoryName_Prefix(ShopFarmScreen __instance, int categoryIndex, ref string __result)
    {
        if (!IsUnlockTab(__instance, categoryIndex)) return true;

        __result = "Desbloqueios";
        return false;
    }

    // 4. Icon for the new tab
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.GetCategoryIcon), new[] { typeof(int) })]
    [HarmonyPrefix]
    public static bool GetCategoryIcon_Prefix(ShopFarmScreen __instance, int categoryIndex, ref Sprite __result)
    {
        if (!IsUnlockTab(__instance, categoryIndex)) return true;

        try
        {
            foreach (var spriteName in PreferredTabSprites)
            {
                var sp = SpriteLibrary.GetSprite(spriteName);
                if (sp != null)
                {
                    __result = sp;
                    return false;
                }
            }

            // Fallback to first category icon (Crops)
            __result = __instance.GetCategoryIcon(0);
            return false;
        }
        catch
        {
            return true;
        }
    }

    // 5. Safe ShopCategories mapping for the custom tab
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.ToShopCategory), new[] { typeof(int) })]
    [HarmonyPrefix]
    public static bool ToShopCategory_Prefix(ShopFarmScreen __instance, int categoryIndex, ref ShopFarmScreen.ShopCategories __result)
    {
        if (!IsUnlockTab(__instance, categoryIndex)) return true;

        __result = ShopFarmScreen.ShopCategories.Crop;
        return false;
    }

    // 6. Items inside the new "Desbloqueios" tab (all unlocked farm items that unlock other items)
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.GetItemEnum), new[] { typeof(int) })]
    [HarmonyPrefix]
    public static bool GetItemEnum_Prefix(ShopFarmScreen __instance, int categoryIndex, ref Il2CppSystem.Collections.Generic.IEnumerable<ItemDefinition> __result)
    {
        if (!IsUnlockTab(__instance, categoryIndex)) return true;

        try
        {
            UnlockTracker.Refresh();

            var list = new Il2CppSystem.Collections.Generic.List<ItemDefinition>();
            var entries = UnlockTracker.Entries;
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (!entry.IsFarmItem || entry.FarmDefinition == null) continue;
                if (!entry.IsSourceUnlocked) continue;
                list.Add(entry.FarmDefinition);
            }

            __result = list.Cast<Il2CppSystem.Collections.Generic.IEnumerable<ItemDefinition>>();
            return false;
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogError($"GetItemEnum_Prefix erro: {ex}");
            return true;
        }
    }

    // 7. Keep only Seasons sort method inside the new "Desbloqueios" tab
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.UpdateSortMethodList), new[] { typeof(int) })]
    [HarmonyPrefix]
    public static bool UpdateSortMethodList_Prefix(ShopFarmScreen __instance, int categoryIndex)
    {
        if (!IsUnlockTab(__instance, categoryIndex)) return true;

        try
        {
            var sortList = __instance.sortMethodList;
            if (sortList != null)
            {
                sortList.Clear();
                sortList.Add(ShopSortHelper.SortBy.Seasons);
            }
            return false;
        }
        catch
        {
            return true;
        }
    }

    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.GetSortMethod), new[] { typeof(int) })]
    [HarmonyPrefix]
    public static bool GetSortMethod_Prefix(ShopFarmScreen __instance, int categoryIndex, ref ShopSortHelper.SortBy __result)
    {
        if (!IsUnlockTab(__instance, categoryIndex)) return true;

        __result = ShopSortHelper.SortBy.Seasons;
        return false;
    }

    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.SetSortMethod), new[] { typeof(ShopSortHelper.SortBy), typeof(int) })]
    [HarmonyPrefix]
    public static bool SetSortMethod_Prefix(ShopFarmScreen __instance, int categoryIndex)
    {
        if (!IsUnlockTab(__instance, categoryIndex)) return true;
        return false;
    }

    // 8. Sort logic for BOTH:
    //    - New "Desbloqueios" tab: separated ONLY by seasons (no grouping by item category)
    //    - All normal categories: items that unlock other items appear FIRST
    [HarmonyPatch(typeof(ShopBaseScreen), nameof(ShopBaseScreen.Sort))]
    [HarmonyPostfix]
    public static void Sort_Postfix(ShopBaseScreen __instance, Il2CppSystem.Collections.Generic.List<ItemDefinition> itemList)
    {
        if (__instance == null || itemList == null || itemList.Count <= 1) return;

        var farmScreen = __instance.TryCast<ShopFarmScreen>();
        if (farmScreen == null) return;

        try
        {
            UnlockTracker.Refresh();

            int count = itemList.Count;
            var managed = new List<ItemDefinition>(count);
            for (int i = 0; i < count; i++)
            {
                managed.Add(itemList[i]);
            }

            if (IsUnlockTab(farmScreen, farmScreen.currentCategory))
            {
                SortUnlockTabBySeasonOnly(managed);
            }
            else if (Plugin.EnableShopSortPriority == null || Plugin.EnableShopSortPriority.Value)
            {
                PromoteUnlockItemsToFront(managed);
            }
            else
            {
                return;
            }

            itemList.Clear();
            for (int i = 0; i < managed.Count; i++)
            {
                itemList.Add(managed[i]);
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogError($"Sort_Postfix erro: {ex}");
        }
    }

    // 9. Block normal farm left-click interact/plant while in Blueprint Paste Preview mode
    [HarmonyPatch(typeof(LocalPlayer), nameof(LocalPlayer.ContextualAction))]
    [HarmonyPrefix]
    public static bool LocalPlayer_ContextualAction_Prefix(bool isAutoTractor, ref bool __result)
    {
        if (!isAutoTractor &&
            (Plugin.EnableAreaCopyPaste == null || Plugin.EnableAreaCopyPaste.Value) &&
            BlueprintBehaviour.IsInPastePreview)
        {
            __result = false;
            return false;
        }
        return true;
    }

    // 10. Track open LimitCropsBuildingPanel ("Configurar Área" on signs) for identical-sign sync
    [HarmonyPatch(typeof(_UI.Game.LimitCropsBuildingPanel), nameof(_UI.Game.LimitCropsBuildingPanel.Init))]
    [HarmonyPostfix]
    public static void LimitCropsPanel_Init_Postfix(_UI.Game.LimitCropsBuildingPanel __instance)
    {
        SignSyncBehaviour.ActivePanel = __instance;
    }

    [HarmonyPatch(typeof(_UI.Game.LimitCropsBuildingPanel), nameof(_UI.Game.LimitCropsBuildingPanel.ActionBack))]
    [HarmonyPostfix]
    public static void LimitCropsPanel_ActionBack_Postfix(_UI.Game.LimitCropsBuildingPanel __instance)
    {
        if (SignSyncBehaviour.ActivePanel == __instance)
        {
            SignSyncBehaviour.ActivePanel = null;
        }
    }

    // 11. PauseScreen hooks for native "Mods" button and wooden Mod Menu
    [HarmonyPatch(typeof(PauseScreen), nameof(PauseScreen.Awake))]
    [HarmonyPostfix]
    public static void PauseScreen_Awake_Postfix(PauseScreen __instance)
    {
        ModMenuBehaviour.ActivePauseScreen = __instance;
    }

    [HarmonyPatch(typeof(PauseScreen), nameof(PauseScreen.OnInteractable))]
    [HarmonyPostfix]
    public static void PauseScreen_OnInteractable_Postfix(PauseScreen __instance, bool value)
    {
        if (value)
        {
            ModMenuBehaviour.ActivePauseScreen = __instance;
            ModMenuBehaviour.Instance?.EnsurePauseModsButton(__instance);
        }
    }

    [HarmonyPatch(typeof(PauseScreen), nameof(PauseScreen.ActionBack))]
    [HarmonyPrefix]
    public static bool PauseScreen_ActionBack_Prefix()
    {
        if (ModMenuBehaviour.ShouldBlockPauseBack)
        {
            ModMenuBehaviour.Close();
            return false;
        }
        return true;
    }

    // 12. Native HUD integration hooks for Area Copy-Paste (WidgetPlayerMode, WidgetCurrentItem, WidgetActions)
    [HarmonyPatch(typeof(WidgetPlayerMode), nameof(WidgetPlayerMode.refresh))]
    [HarmonyPostfix]
    public static void WidgetPlayerMode_Refresh_Postfix(WidgetPlayerMode __instance)
    {
        BlueprintHudBridge.OnPlayerModeRefresh(__instance);
    }

    [HarmonyPatch(typeof(WidgetCurrentItem), nameof(WidgetCurrentItem.RefreshWidget))]
    [HarmonyPrefix]
    public static bool WidgetCurrentItem_RefreshWidget_Prefix(WidgetCurrentItem __instance)
    {
        return BlueprintHudBridge.OnCurrentItemRefresh(__instance);
    }

    [HarmonyPatch(typeof(WidgetActions), nameof(WidgetActions.RefreshWidget))]
    [HarmonyPostfix]
    public static void WidgetActions_RefreshWidget_Postfix(WidgetActions __instance)
    {
        BlueprintHudBridge.OnActionsRefresh(__instance);
    }

    // 13. Consume ESC when Copy-Paste is active so ESC exits Copy-Paste without also opening the Pause Menu
    [HarmonyPatch(typeof(LocalPlayer), nameof(LocalPlayer.Pause))]
    [HarmonyPrefix]
    public static bool LocalPlayer_Pause_Prefix()
    {
        if (BlueprintBehaviour.ShouldBlockPause)
        {
            BlueprintBehaviour.CancelFromPauseKey();
            return false;
        }
        return true;
    }

    private static void PromoteUnlockItemsToFront(List<ItemDefinition> items)
    {
        var unlockNow = new List<ItemDefinition>();
        var unlockOtherSeason = new List<ItemDefinition>();
        var rest = new List<ItemDefinition>();

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item != null &&
                UnlockTracker.TryGetByHash(item.Hash, out var entry) &&
                entry.IsSourceUnlocked &&
                entry.Targets.Count > 0)
            {
                if (entry.CanPlantNow)
                    unlockNow.Add(item);
                else
                    unlockOtherSeason.Add(item);
            }
            else
            {
                rest.Add(item);
            }
        }

        items.Clear();
        items.AddRange(unlockNow);
        items.AddRange(unlockOtherSeason);
        items.AddRange(rest);
    }

    private static void SortUnlockTabBySeasonOnly(List<ItemDefinition> items)
    {
        var farm = FarmData.CurrentFarm;
        Season currentSeason = farm != null ? farm.CurrentSeason : Season.Spring;

        items.Sort((a, b) =>
        {
            if (a == null && b == null) return 0;
            if (a == null) return 1;
            if (b == null) return -1;

            int bucketA = GetSeasonBucket(a, currentSeason);
            int bucketB = GetSeasonBucket(b, currentSeason);
            int cmp = bucketA.CompareTo(bucketB);
            if (cmp != 0) return cmp;

            // Within the same season bucket: closest to unlocking first
            bool hasA = UnlockTracker.TryGetByHash(a.Hash, out var entryA);
            bool hasB = UnlockTracker.TryGetByHash(b.Hash, out var entryB);
            if (hasA && hasB)
            {
                cmp = entryA.LevelsRemaining.CompareTo(entryB.LevelsRemaining);
                if (cmp != 0) return cmp;

                cmp = entryB.XpProgress.CompareTo(entryA.XpProgress);
                if (cmp != 0) return cmp;
            }

            return string.Compare(a.Name ?? a.Id, b.Name ?? b.Id, StringComparison.OrdinalIgnoreCase);
        });
    }

    /// <summary>
    /// Separates items strictly by season (ignoring Crop/Tree/Flower/Animal category):
    /// 0 = Specific to Current Season (plantable now, limited seasons)
    /// 1 = All Seasons (plantable now in any season: all-season crops, trees, flowers, animals, fish)
    /// 2 = Next Season (+1)
    /// 3 = +2 Seasons
    /// 4 = +3 Seasons
    /// </summary>
    private static int GetSeasonBucket(ItemDefinition item, Season currentSeason)
    {
        var plantable = item.TryCast<PlantableItemDefinition>();
        if (plantable == null)
        {
            // Trees, Flowers, Animals, Ponds can be placed in any season
            return 1;
        }

        SeasonMask mask = plantable.PlantSeasonMask;
        if (mask == SeasonMask.Any || mask == SeasonMask.None)
        {
            return 1;
        }

        if (SeasonsHelper.MatchesMask(currentSeason, mask))
        {
            return 0;
        }

        Season next1 = SeasonsHelper.NextSeason(currentSeason);
        if (SeasonsHelper.MatchesMask(next1, mask)) return 2;

        Season next2 = SeasonsHelper.NextSeason(next1);
        if (SeasonsHelper.MatchesMask(next2, mask)) return 3;

        return 4;
    }
}
