using System;
using System.Collections.Generic;
using HarmonyLib;
using Logic;
using Logic.Definition;
using Logic.Farm;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UnlockHelper;

[HarmonyPatch]
public static class ShopBadgePatch
{
    // Tracks the custom "Desbloqueios", "Cores", and "DLCs" tab indices + true active tab per ShopFarmScreen instance
    private static readonly Dictionary<IntPtr, int> _unlockTabIndices = new();
    private static readonly Dictionary<IntPtr, int> _colorsTabIndices = new();
    private static readonly Dictionary<IntPtr, int> _dlcTabIndices = new();
    private static readonly Dictionary<IntPtr, int> _activeTabByShop = new();
    private static ShopSortHelper.SortBy _colorsTabSortMethod = ShopSortHelper.SortBy.Category;
    private static ShopSortHelper.SortBy _dlcTabSortMethod = ShopSortHelper.SortBy.Category;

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

    internal static bool IsColorsTab(ShopFarmScreen screen, int categoryIndex)
    {
        if (Plugin.EnableShopColorsTab != null && !Plugin.EnableShopColorsTab.Value) return false;
        if (screen == null) return false;
        if (screen.ShopMode != ShopFarmScreen.ShopModes.Standard) return false;
        return _colorsTabIndices.TryGetValue(screen.Pointer, out int colorsIdx) && categoryIndex == colorsIdx;
    }

    internal static bool TryGetColorsTabIndex(ShopFarmScreen screen, out int colorsIdx)
    {
        colorsIdx = -1;
        if (Plugin.EnableShopColorsTab != null && !Plugin.EnableShopColorsTab.Value) return false;
        if (screen == null || screen.ShopMode != ShopFarmScreen.ShopModes.Standard) return false;
        return _colorsTabIndices.TryGetValue(screen.Pointer, out colorsIdx);
    }

    internal static bool IsShopOnColorsTab(ShopFarmScreen screen)
    {
        if (!TryGetColorsTabIndex(screen, out int colorsIdx)) return false;
        if (_activeTabByShop.TryGetValue(screen.Pointer, out int activeTab))
        {
            return activeTab == colorsIdx;
        }
        return screen.currentCategory == colorsIdx;
    }

    internal static bool IsDlcTab(ShopFarmScreen screen, int categoryIndex)
    {
        if (Plugin.EnableShopDlcPreviewTab != null && !Plugin.EnableShopDlcPreviewTab.Value) return false;
        if (screen == null) return false;
        if (screen.ShopMode != ShopFarmScreen.ShopModes.Standard) return false;
        return _dlcTabIndices.TryGetValue(screen.Pointer, out int dlcIdx) && categoryIndex == dlcIdx;
    }

    internal static bool TryGetDlcTabIndex(ShopFarmScreen screen, out int dlcIdx)
    {
        dlcIdx = -1;
        if (Plugin.EnableShopDlcPreviewTab != null && !Plugin.EnableShopDlcPreviewTab.Value) return false;
        if (screen == null || screen.ShopMode != ShopFarmScreen.ShopModes.Standard) return false;
        return _dlcTabIndices.TryGetValue(screen.Pointer, out dlcIdx);
    }

    internal static bool IsShopOnDlcTab(ShopFarmScreen screen)
    {
        if (!TryGetDlcTabIndex(screen, out int dlcIdx)) return false;
        if (_activeTabByShop.TryGetValue(screen.Pointer, out int activeTab))
        {
            return activeTab == dlcIdx;
        }
        return screen.currentCategory == dlcIdx;
    }

    internal static bool IsAnyShopOnDlcTab()
    {
        if (Plugin.EnableShopDlcPreviewTab != null && !Plugin.EnableShopDlcPreviewTab.Value) return false;
        foreach (var kvp in _dlcTabIndices)
        {
            if (_activeTabByShop.TryGetValue(kvp.Key, out int activeTab) && activeTab == kvp.Value)
            {
                return true;
            }
        }
        return false;
    }

    private const string LevelBadgeName = "UnlockHelper_LevelBadge";
    private const string QuestAlertBadgeName = "UnlockHelper_QuestZeroBadge";

    // 1. Add bold red [Nv.X/Y] badge in top-right + Quest progress & bottom-right "0 planted" visual alert badge on shop item cards
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.SetupItemButton))]
    [HarmonyPostfix]
    public static void SetupItemButton_Postfix(ItemListButton button)
    {
        if (button == null || button.Definition == null) return;

        try
        {
            int hash = button.Definition.Hash;
            var label = button.Label;

            bool showBadges = Plugin.EnableShopBadges == null || Plugin.EnableShopBadges.Value;
            bool showQuestAlerts = Plugin.EnableShopQuestAlerts == null || Plugin.EnableShopQuestAlerts.Value;

            bool hasQuestZeroAlert = false;
            string levelBadgeText = null;
            string bottomExtraTags = string.Empty;

            if (showBadges && UnlockTracker.TryGetByHash(hash, out var entry) && entry.Targets.Count > 0)
            {
                levelBadgeText = $"<color=#C62828><b>[Nv.{entry.CurrentLevel}/{entry.NextRequiredLevel}]</b></color>";
            }

            if (showQuestAlerts && QuestTracker.TryGetByHash(hash, out var qInfo))
            {
                hasQuestZeroAlert = qInfo.IsZeroPlanted;
                string qColor = qInfo.IsZeroPlanted ? "#B71C1C" : "#1B5E20";
                bottomExtraTags = $" <color={qColor}><b>[{qInfo.Progress}/{qInfo.Required}]</b></color>";
            }

            if (label != null && bottomExtraTags.Length > 0)
            {
                string current = label.text ?? string.Empty;
                string marker = "/" + (QuestTracker.TryGetByHash(hash, out var qCheck) ? qCheck.Required.ToString() : "__NONE__") + "]";
                if (!current.Contains(marker))
                {
                    label.text = current + bottomExtraTags;
                }
            }

            UpdateLevelBadge(button, levelBadgeText);
            UpdateQuestAlertIcon(button, hasQuestZeroAlert);

            // On the "DLCs" preview tab, display the card icon in real full color instead of gray silhouette
            if (IsAnyShopOnDlcTab() && DlcPreviewCatalog.IsUnownedOrUnreleasedDlcItem(FarmData.CurrentFarm, button.Definition))
            {
                try { button.SetAppearance(true, true); } catch { }
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogDebug($"SetupItemButton_Postfix erro: {ex.Message}");
        }
    }

    private static void UpdateLevelBadge(ItemListButton button, string text)
    {
        if (button == null || button.transform == null) return;

        var existing = button.transform.Find(LevelBadgeName);
        if (string.IsNullOrEmpty(text))
        {
            if (existing != null && existing.gameObject.activeSelf)
            {
                existing.gameObject.SetActive(false);
            }
            return;
        }

        GameObject badgeObj;
        TextMeshProUGUI tmp;
        if (existing != null)
        {
            badgeObj = existing.gameObject;
            tmp = badgeObj.GetComponent<TextMeshProUGUI>();
        }
        else
        {
            var srcLabel = button.Label;
            if (srcLabel != null)
            {
                badgeObj = UnityEngine.Object.Instantiate(srcLabel.gameObject, button.transform);
                badgeObj.name = LevelBadgeName;
                tmp = badgeObj.GetComponent<TextMeshProUGUI>();
            }
            else
            {
                badgeObj = new GameObject(LevelBadgeName);
                badgeObj.SetActive(false);
                badgeObj.transform.SetParent(button.transform, false);
                tmp = badgeObj.AddComponent<TextMeshProUGUI>();
            }

            var rt = badgeObj.GetComponent<RectTransform>() ?? badgeObj.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.30f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(1f, 1f);
            rt.anchoredPosition = new Vector2(-5f, -4f);
            rt.sizeDelta = new Vector2(0f, 22f);

            if (tmp != null)
            {
                tmp.alignment = TextAlignmentOptions.TopRight;
                tmp.enableAutoSizing = true;
                tmp.fontSizeMin = 9.5f;
                tmp.fontSizeMax = 14f;
                tmp.enableWordWrapping = false;
                tmp.overflowMode = TextOverflowModes.Overflow;
                tmp.raycastTarget = false;
            }
        }

        if (tmp != null)
        {
            tmp.text = text;
        }

        badgeObj.transform.SetAsLastSibling();
        if (!badgeObj.activeSelf) badgeObj.SetActive(true);
    }

    private static void UpdateQuestAlertIcon(ItemListButton button, bool showAlert)
    {
        if (button == null || button.transform == null) return;

        var existing = button.transform.Find(QuestAlertBadgeName);
        if (!showAlert)
        {
            if (existing != null && existing.gameObject.activeSelf)
            {
                existing.gameObject.SetActive(false);
            }
            return;
        }

        var sprite = CustomIcons.QuestZeroAlertSprite;
        if (sprite == null) return;

        GameObject badgeObj;
        RectTransform rt;
        if (existing != null)
        {
            badgeObj = existing.gameObject;
            rt = badgeObj.GetComponent<RectTransform>();
        }
        else
        {
            badgeObj = new GameObject(QuestAlertBadgeName);
            badgeObj.transform.SetParent(button.transform, false);

            rt = badgeObj.AddComponent<RectTransform>();

            var img = badgeObj.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
        }

        if (rt != null)
        {
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-4f, 22f);
            rt.sizeDelta = new Vector2(24f, 24f);
        }

        badgeObj.transform.SetAsLastSibling();
        if (!badgeObj.activeSelf) badgeObj.SetActive(true);
    }

    // 2. Add custom category tabs ("Desbloqueios", "Cores", and/or "DLCs") in Standard shop mode
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.GetCategoryCount))]
    [HarmonyPostfix]
    public static void GetCategoryCount_Postfix(ShopFarmScreen __instance, ref int __result)
    {
        if (__instance == null) return;
        if (__instance.ShopMode != ShopFarmScreen.ShopModes.Standard)
        {
            _unlockTabIndices.Remove(__instance.Pointer);
            _colorsTabIndices.Remove(__instance.Pointer);
            _dlcTabIndices.Remove(__instance.Pointer);
            return;
        }

        if (Plugin.EnableShopUnlocksTab == null || Plugin.EnableShopUnlocksTab.Value)
        {
            _unlockTabIndices[__instance.Pointer] = __result;
            __result++;
        }
        else
        {
            _unlockTabIndices.Remove(__instance.Pointer);
        }

        if (Plugin.EnableShopColorsTab == null || Plugin.EnableShopColorsTab.Value)
        {
            _colorsTabIndices[__instance.Pointer] = __result;
            __result++;
        }
        else
        {
            _colorsTabIndices.Remove(__instance.Pointer);
        }

        if (Plugin.EnableShopDlcPreviewTab == null || Plugin.EnableShopDlcPreviewTab.Value)
        {
            _dlcTabIndices[__instance.Pointer] = __result;
            __result++;
        }
        else
        {
            _dlcTabIndices.Remove(__instance.Pointer);
        }
    }

    // 3. Name for custom tabs
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.GetCategoryName), new[] { typeof(int) })]
    [HarmonyPrefix]
    public static bool GetCategoryName_Prefix(ShopFarmScreen __instance, int categoryIndex, ref string __result)
    {
        if (IsUnlockTab(__instance, categoryIndex))
        {
            __result = "Desbloqueios";
            return false;
        }

        if (IsColorsTab(__instance, categoryIndex))
        {
            __result = "Cores";
            return false;
        }

        if (IsDlcTab(__instance, categoryIndex))
        {
            __result = "DLCs";
            return false;
        }

        return true;
    }

    // 4. Icon for custom tabs (custom flat white silhouettes matching FT2 tab icons)
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.GetCategoryIcon), new[] { typeof(int) })]
    [HarmonyPrefix]
    public static bool GetCategoryIcon_Prefix(ShopFarmScreen __instance, int categoryIndex, ref Sprite __result)
    {
        if (IsUnlockTab(__instance, categoryIndex))
        {
            try
            {
                var customIcon = CustomIcons.UnlocksTabSprite;
                if (customIcon != null)
                {
                    __result = customIcon;
                    return false;
                }

                foreach (var spriteName in PreferredTabSprites)
                {
                    var sp = SpriteLibrary.GetSprite(spriteName);
                    if (sp != null)
                    {
                        __result = sp;
                        return false;
                    }
                }

                __result = __instance.GetCategoryIcon(0);
                return false;
            }
            catch
            {
                return true;
            }
        }

        if (IsColorsTab(__instance, categoryIndex))
        {
            try
            {
                var colorIcon = CustomIcons.ColorsTabSprite;
                if (colorIcon != null)
                {
                    __result = colorIcon;
                    return false;
                }

                // Fallback to Decorations category icon
                __result = __instance.GetCategoryIcon(__instance.ToCategoryIndex(ShopFarmScreen.ShopCategories.Decoration));
                return false;
            }
            catch
            {
                return true;
            }
        }

        if (IsDlcTab(__instance, categoryIndex))
        {
            try
            {
                var dlcIcon = CustomIcons.DlcTabSprite;
                if (dlcIcon != null)
                {
                    __result = dlcIcon;
                    return false;
                }

                __result = __instance.GetCategoryIcon(__instance.ToCategoryIndex(ShopFarmScreen.ShopCategories.Decoration));
                return false;
            }
            catch
            {
                return true;
            }
        }

        return true;
    }

    // 5. Safe ShopCategories mapping for custom tabs
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.ToShopCategory), new[] { typeof(int) })]
    [HarmonyPrefix]
    public static bool ToShopCategory_Prefix(ShopFarmScreen __instance, int categoryIndex, ref ShopFarmScreen.ShopCategories __result)
    {
        if (IsUnlockTab(__instance, categoryIndex))
        {
            __result = ShopFarmScreen.ShopCategories.Crop;
            return false;
        }

        if (IsColorsTab(__instance, categoryIndex) || IsDlcTab(__instance, categoryIndex))
        {
            __result = ShopFarmScreen.ShopCategories.Decoration;
            return false;
        }

        return true;
    }

    // 6. Items inside custom tabs ("Desbloqueios" and "Cores")
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.GetItemEnum), new[] { typeof(int) })]
    [HarmonyPrefix]
    public static bool GetItemEnum_Prefix(ShopFarmScreen __instance, int categoryIndex, ref Il2CppSystem.Collections.Generic.IEnumerable<ItemDefinition> __result)
    {
        if (IsUnlockTab(__instance, categoryIndex))
        {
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
                Plugin.Logger?.LogError($"GetItemEnum_Prefix (Desbloqueios) erro: {ex}");
                return true;
            }
        }

        if (IsColorsTab(__instance, categoryIndex))
        {
            try
            {
                var list = ColorVariantCatalog.GetItemsForFilter(FarmData.CurrentFarm, ShopColorFilterUI.CurrentFilter);
                __result = list.Cast<Il2CppSystem.Collections.Generic.IEnumerable<ItemDefinition>>();
                return false;
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogError($"GetItemEnum_Prefix (Cores) erro: {ex}");
                return true;
            }
        }

        if (IsDlcTab(__instance, categoryIndex))
        {
            try
            {
                var list = DlcPreviewCatalog.GetItemsForDlc(FarmData.CurrentFarm, ShopDlcFilterUI.CurrentFilter);
                __result = list.Cast<Il2CppSystem.Collections.Generic.IEnumerable<ItemDefinition>>();
                return false;
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogError($"GetItemEnum_Prefix (DLCs) erro: {ex}");
                return true;
            }
        }

        return true;
    }

    // 7. Sort methods for custom tabs
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.UpdateSortMethodList), new[] { typeof(int) })]
    [HarmonyPrefix]
    public static bool UpdateSortMethodList_Prefix(ShopFarmScreen __instance, int categoryIndex)
    {
        if (IsUnlockTab(__instance, categoryIndex))
        {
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

        if (IsColorsTab(__instance, categoryIndex))
        {
            try
            {
                var sortList = __instance.sortMethodList;
                if (sortList != null)
                {
                    sortList.Clear();
                    sortList.Add(ShopSortHelper.SortBy.Category);
                    sortList.Add(ShopSortHelper.SortBy.Available);
                    sortList.Add(ShopSortHelper.SortBy.UnlockLevelAsc);
                }
                return false;
            }
            catch
            {
                return true;
            }
        }

        if (IsDlcTab(__instance, categoryIndex))
        {
            try
            {
                var sortList = __instance.sortMethodList;
                if (sortList != null)
                {
                    sortList.Clear();
                    sortList.Add(ShopSortHelper.SortBy.Category);
                    sortList.Add(ShopSortHelper.SortBy.UnlockLevelAsc);
                }
                return false;
            }
            catch
            {
                return true;
            }
        }

        return true;
    }

    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.GetSortMethod), new[] { typeof(int) })]
    [HarmonyPrefix]
    public static bool GetSortMethod_Prefix(ShopFarmScreen __instance, int categoryIndex, ref ShopSortHelper.SortBy __result)
    {
        if (IsUnlockTab(__instance, categoryIndex))
        {
            __result = ShopSortHelper.SortBy.Seasons;
            return false;
        }

        if (IsColorsTab(__instance, categoryIndex))
        {
            __result = _colorsTabSortMethod;
            return false;
        }

        if (IsDlcTab(__instance, categoryIndex))
        {
            __result = _dlcTabSortMethod;
            return false;
        }

        return true;
    }

    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.SetSortMethod), new[] { typeof(ShopSortHelper.SortBy), typeof(int) })]
    [HarmonyPrefix]
    public static bool SetSortMethod_Prefix(ShopFarmScreen __instance, ShopSortHelper.SortBy sortMethod, int categoryIndex)
    {
        if (IsUnlockTab(__instance, categoryIndex)) return false;

        if (IsColorsTab(__instance, categoryIndex))
        {
            _colorsTabSortMethod = sortMethod;
            return false;
        }

        if (IsDlcTab(__instance, categoryIndex))
        {
            _dlcTabSortMethod = sortMethod;
            return false;
        }

        return true;
    }

    // 7b. Prevent favorite variant from overriding the chosen color filter inside the "Cores" tab
    [HarmonyPatch(typeof(ShopBaseScreen), nameof(ShopBaseScreen.CheckFavoriteVariant))]
    [HarmonyPrefix]
    public static bool ShopBaseScreen_CheckFavoriteVariant_Prefix(ShopBaseScreen __instance, ItemDefinition item, ref ItemDefinition __result)
    {
        if (__instance == null || item == null) return true;
        var farmScreen = __instance.TryCast<ShopFarmScreen>();
        if (farmScreen != null &&
            IsShopOnColorsTab(farmScreen) &&
            ShopColorFilterUI.CurrentFilter != ShopColorFilter.All)
        {
            __result = item;
            return false;
        }
        return true;
    }

    // 7c. Track the true tab index requested by the user (since FT2 may overwrite currentCategory via ToShopCategory)
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.setCategory), new[] { typeof(int), typeof(bool) })]
    [HarmonyPrefix]
    public static void ShopFarmScreen_SetCategory_Prefix(ShopFarmScreen __instance, int cat)
    {
        if (__instance != null)
        {
            _activeTabByShop[__instance.Pointer] = cat;
        }
    }

    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.setCategory), new[] { typeof(int), typeof(bool) })]
    [HarmonyPostfix]
    public static void ShopFarmScreen_SetCategory_Postfix(ShopFarmScreen __instance, int cat)
    {
        if (__instance != null)
        {
            _activeTabByShop[__instance.Pointer] = cat;
            ShopColorFilterUI.OnShopCategoryChanged(__instance);
            ShopDlcFilterUI.OnShopCategoryChanged(__instance);
        }
    }

    // 7d. Allow ItemListBaseScreen to render DLC preview cards on our "DLCs" tab.
    //     Use a Prefix that skips the tiny native base getter (which always returns false) to avoid Il2CppInterop trampoline NREs.
    [HarmonyPatch(typeof(ItemListBaseScreen), nameof(ItemListBaseScreen.SkipDLCCheck), MethodType.Getter)]
    [HarmonyPrefix]
    public static bool ItemListBaseScreen_SkipDLCCheck_Prefix(ItemListBaseScreen __instance, ref bool __result)
    {
        try
        {
            if (__instance != null && IsAnyShopOnDlcTab())
            {
                var farmScreen = __instance.TryCast<ShopFarmScreen>();
                if (farmScreen != null && IsShopOnDlcTab(farmScreen))
                {
                    __result = true;
                    return false;
                }
            }
        }
        catch { }

        __result = false;
        return false;
    }

    [HarmonyPatch(typeof(ItemListBaseScreen), nameof(ItemListBaseScreen.GetUnlockState))]
    [HarmonyPostfix]
    public static void ItemListBaseScreen_GetUnlockState_Postfix(ItemListBaseScreen __instance, ItemDefinition item, ref Core.UnlockState __result)
    {
        if (__instance == null || item == null) return;
        if (__result != Core.UnlockState.Unlocked)
        {
            try
            {
                var farmScreen = __instance.TryCast<ShopFarmScreen>();
                if (farmScreen != null && IsShopOnDlcTab(farmScreen))
                {
                    __result = Core.UnlockState.Unlocked;
                }
            }
            catch { }
        }
    }

    // 7d2. Keep the right-side 3D preview model in real full color (skip dark silhouette shader) on the "DLCs" preview tab
    [HarmonyPatch(typeof(_UI.Game.ShopBase3DPreview), nameof(_UI.Game.ShopBase3DPreview.disable3DPreview))]
    [HarmonyPrefix]
    public static bool ShopBase3DPreview_Disable3DPreview_Prefix()
    {
        if (IsAnyShopOnDlcTab())
        {
            return false;
        }
        return true;
    }

    // 7d3. Show real item name & details instead of "???" on the right panel when previewing an unowned/unreleased DLC item
    [HarmonyPatch(typeof(ShopBaseDetailsWidget), nameof(ShopBaseDetailsWidget.SetLockedDetails))]
    [HarmonyPrefix]
    public static bool ShopBaseDetailsWidget_SetLockedDetails_Prefix(ShopBaseDetailsWidget __instance, ShopItemDefinition item)
    {
        if (__instance == null || item == null) return true;
        if (IsAnyShopOnDlcTab() && DlcPreviewCatalog.IsUnownedOrUnreleasedDlcItem(FarmData.CurrentFarm, item))
        {
            try
            {
                __instance.SetDetails(item);
                return false;
            }
            catch { }
        }
        return true;
    }

    // 7e. Strict preview-only enforcement: NEVER allow buying, equipping, or building unowned / unreleased DLC items.
    //     (Vanilla CanBuy already enforces FarmData.CheckDLC; we avoid patching CanBuy directly because its 'out FailedAction'
    //      reference parameter crashes Il2CppInterop trampolines.)
    [HarmonyPatch(typeof(ShopFarmScreen), nameof(ShopFarmScreen.SubmitItem))]
    [HarmonyPrefix]
    public static bool ShopFarmScreen_SubmitItem_Prefix(ShopFarmScreen __instance, ItemDefinition itemDef, ref bool __result)
    {
        if (__instance != null && (IsShopOnDlcTab(__instance) || DlcPreviewCatalog.IsUnownedOrUnreleasedDlcItem(FarmData.CurrentFarm, itemDef)))
        {
            string dlcName = itemDef != null && itemDef.RequiresDLC
                ? DlcPreviewCatalog.GetDlcDisplayName(itemDef.RequiredDLC)
                : "DLC";
            BlueprintBehaviour.ShowExternalBanner($"Somente visualização — requer a DLC \"{dlcName}\"", 2.5f);
            __result = false;
            return false;
        }
        return true;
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
            QuestTracker.Refresh();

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
            else if (IsShopOnColorsTab(farmScreen) || IsShopOnDlcTab(farmScreen))
            {
                // Keep clean game sorting (Category / Available / Level) inside the "Cores" and "DLCs" tabs
                return;
            }
            else
            {
                bool promoteQuests = Plugin.EnableShopQuestAlerts == null || Plugin.EnableShopQuestAlerts.Value;
                bool promoteUnlocks = Plugin.EnableShopSortPriority == null || Plugin.EnableShopSortPriority.Value;
                if (!promoteQuests && !promoteUnlocks) return;

                PromotePriorityItemsToFront(managed, promoteQuests, promoteUnlocks);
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

    // 9. Block normal farm left-click interact/plant while in Blueprint Paste Preview, Area Recycle, Preset Library, or Area Terraform
    [HarmonyPatch(typeof(LocalPlayer), nameof(LocalPlayer.ContextualAction))]
    [HarmonyPrefix]
    public static bool LocalPlayer_ContextualAction_Prefix(LocalPlayer __instance, bool pressed, bool isAutoTractor, ref bool __result)
    {
        if (!isAutoTractor)
        {
            bool blockCopyPaste = (Plugin.EnableAreaCopyPaste == null || Plugin.EnableAreaCopyPaste.Value) &&
                                  BlueprintBehaviour.IsActiveMode;
            bool blockRecycle = (Plugin.EnableAreaRecycle == null || Plugin.EnableAreaRecycle.Value) &&
                                AreaRecycleBehaviour.IsActive;
            bool blockLibrary = BlueprintLibraryUI.IsOpen || EventUnlockerUI.IsOpen;
            bool blockPadChord = GamepadHelper.IsSuppressingVanillaInput;

            if (blockCopyPaste || blockRecycle || blockLibrary || blockPadChord)
            {
                __result = false;
                return false;
            }

            if (AreaTerraformBehaviour.ShouldInterceptClick(__instance, isAutoTractor))
            {
                if (pressed)
                {
                    AreaTerraformBehaviour.OnPrimaryClick(__instance);
                }
                __result = false;
                return false;
            }
        }
        return true;
    }

    // 9c. 1st ESC / CancelTerraform cancels only Point A->B selection, keeping the Terraform tool equipped
    [HarmonyPatch(typeof(LocalPlayer), nameof(LocalPlayer.CancelTerraform))]
    [HarmonyPrefix]
    public static bool LocalPlayer_CancelTerraform_Prefix()
    {
        if (AreaTerraformBehaviour.TryConsumeCancel())
        {
            return false;
        }
        return true;
    }

    // 9b. Block game's own R-key item rotation while rotating a Blueprint in Paste Preview
    [HarmonyPatch(typeof(LocalPlayer), nameof(LocalPlayer.RotateItemBeingPlaced))]
    [HarmonyPrefix]
    public static bool LocalPlayer_RotateItemBeingPlaced_Prefix()
    {
        if ((Plugin.EnableAreaCopyPaste == null || Plugin.EnableAreaCopyPaste.Value) &&
            BlueprintBehaviour.IsInPastePreview)
        {
            return false;
        }
        return true;
    }

    // 9d. Prevent vanilla Xbox controller farm binds (Shop=Y, Recycle=X, Cancel=B, Inventory=LB, Camera=RB, MoveItem=RS, Emotes=DPad)
    //     from firing while holding the LS (L3) mod chord modifier or while using single-button controls in Copy/Paste/Recycle modes
    private static bool ShouldSuppressPlayerInputAction(bool allowDuringActiveTool = false)
    {
        if (GamepadHelper.IsSuppressingVanillaInput || BlueprintLibraryUI.IsOpen || EventUnlockerUI.IsOpen)
        {
            return true;
        }

        if (!allowDuringActiveTool)
        {
            bool copyActive = (Plugin.EnableAreaCopyPaste == null || Plugin.EnableAreaCopyPaste.Value) &&
                              BlueprintBehaviour.IsActiveMode;
            bool recycleSelecting = (Plugin.EnableAreaRecycle == null || Plugin.EnableAreaRecycle.Value) &&
                                    AreaRecycleBehaviour.IsSelecting;
            if (copyActive || recycleSelecting)
            {
                return true;
            }
        }

        return false;
    }

    [HarmonyPatch(typeof(PlayerInput), nameof(PlayerInput.Recycle), MethodType.Getter)]
    [HarmonyPrefix]
    public static bool PlayerInput_Recycle_Prefix(ref bool __result)
    {
        if (ShouldSuppressPlayerInputAction()) { __result = false; return false; }
        return true;
    }

    [HarmonyPatch(typeof(PlayerInput), nameof(PlayerInput.Shop), MethodType.Getter)]
    [HarmonyPrefix]
    public static bool PlayerInput_Shop_Prefix(ref bool __result)
    {
        if (ShouldSuppressPlayerInputAction()) { __result = false; return false; }
        return true;
    }

    [HarmonyPatch(typeof(PlayerInput), nameof(PlayerInput.Cancel), MethodType.Getter)]
    [HarmonyPrefix]
    public static bool PlayerInput_Cancel_Prefix(ref bool __result)
    {
        if (ShouldSuppressPlayerInputAction() || MultiplayerSyncQueue.ShouldBlockPause) { __result = false; return false; }
        return true;
    }

    [HarmonyPatch(typeof(PlayerInput), nameof(PlayerInput.CancelPressed), MethodType.Getter)]
    [HarmonyPrefix]
    public static bool PlayerInput_CancelPressed_Prefix(ref bool __result)
    {
        if (ShouldSuppressPlayerInputAction() || MultiplayerSyncQueue.ShouldBlockPause) { __result = false; return false; }
        return true;
    }

    [HarmonyPatch(typeof(PlayerInput), nameof(PlayerInput.MoveItem), MethodType.Getter)]
    [HarmonyPrefix]
    public static bool PlayerInput_MoveItem_Prefix(ref bool __result)
    {
        if (ShouldSuppressPlayerInputAction()) { __result = false; return false; }
        return true;
    }

    [HarmonyPatch(typeof(PlayerInput), nameof(PlayerInput.InventoryPressed), MethodType.Getter)]
    [HarmonyPrefix]
    public static bool PlayerInput_InventoryPressed_Prefix(ref bool __result)
    {
        if (ShouldSuppressPlayerInputAction(allowDuringActiveTool: true)) { __result = false; return false; }
        return true;
    }

    [HarmonyPatch(typeof(PlayerInput), nameof(PlayerInput.InventoryReleased), MethodType.Getter)]
    [HarmonyPrefix]
    public static bool PlayerInput_InventoryReleased_Prefix(ref bool __result)
    {
        if (ShouldSuppressPlayerInputAction(allowDuringActiveTool: true)) { __result = false; return false; }
        return true;
    }

    [HarmonyPatch(typeof(PlayerInput), nameof(PlayerInput.Camera), MethodType.Getter)]
    [HarmonyPrefix]
    public static bool PlayerInput_Camera_Prefix(ref bool __result)
    {
        // Keep RB camera switching working normally during Copy/Paste/Recycle, suppress only during LS+RB chord
        if (ShouldSuppressPlayerInputAction(allowDuringActiveTool: true)) { __result = false; return false; }
        return true;
    }

    [HarmonyPatch(typeof(PlayerInput), nameof(PlayerInput.Map), MethodType.Getter)]
    [HarmonyPrefix]
    public static bool PlayerInput_Map_Prefix(ref bool __result)
    {
        // Prevent LS + View/Back chord (Event Unlocker) from opening the Farm Map simultaneously
        if (ShouldSuppressPlayerInputAction(allowDuringActiveTool: true)) { __result = false; return false; }
        return true;
    }

    [HarmonyPatch(typeof(PlayerInput), nameof(PlayerInput.Gesture))]
    [HarmonyPrefix]
    public static bool PlayerInput_Gesture_Prefix(ref bool __result)
    {
        if (ShouldSuppressPlayerInputAction(allowDuringActiveTool: true)) { __result = false; return false; }
        return true;
    }

    // 9e. Ensure event items unlocked via EventUnlockerUI (including seasonal AvailableItems) remain unlocked outside event dates
    [HarmonyPatch(typeof(Core.SaveManager), nameof(Core.SaveManager.IsLockedEvent))]
    [HarmonyPrefix]
    public static bool SaveManager_IsLockedEvent_Prefix(Core.SaveManager __instance, ItemDefinition item, ref bool __result)
    {
        if (item == null || __instance == null) return true;
        if (Plugin.EnableEventUnlocker != null && !Plugin.EnableEventUnlocker.Value) return true;

        try
        {
            var set = __instance.unlockedEventRewardsHash;
            if (set != null && set.Contains(item.Hash))
            {
                __result = false;
                return false;
            }
        }
        catch { }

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

    // 13. Consume ESC when Sync Queue, Preset Library, Area Terraform, Area Recycle, or Copy-Paste is active without opening Pause Menu
    [HarmonyPatch(typeof(LocalPlayer), nameof(LocalPlayer.Pause))]
    [HarmonyPrefix]
    public static bool LocalPlayer_Pause_Prefix()
    {
        if (MultiplayerSyncQueue.ShouldBlockPause)
        {
            MultiplayerSyncQueue.CancelActiveJob(true);
            return false;
        }
        if (BlueprintLibraryUI.ShouldBlockPause)
        {
            BlueprintLibraryUI.Close();
            return false;
        }
        if (EventUnlockerUI.ShouldBlockPause)
        {
            EventUnlockerUI.Close();
            return false;
        }
        if (AreaTerraformBehaviour.ShouldBlockPause)
        {
            AreaTerraformBehaviour.TryConsumeCancel();
            return false;
        }
        if (AreaRecycleBehaviour.ShouldBlockPause)
        {
            AreaRecycleBehaviour.CancelFromPauseKey();
            return false;
        }
        if (BlueprintBehaviour.ShouldBlockPause)
        {
            BlueprintBehaviour.CancelFromPauseKey();
            return false;
        }
        return true;
    }

    // 14. Enrich ShopFarmDetailsWidget right panel AFTER ShopBaseDetailsWidget.Set finalizes ContentLabel.text
    [HarmonyPatch(typeof(ShopBaseDetailsWidget), nameof(ShopBaseDetailsWidget.Set))]
    [HarmonyPostfix]
    public static void ShopBaseDetailsWidget_Set_Postfix(ShopBaseDetailsWidget __instance, ShopItemDefinition item)
    {
        if (__instance == null || item == null) return;
        var farmWidget = __instance.TryCast<ShopFarmDetailsWidget>();
        if (farmWidget != null)
        {
            ShopDetailsEnricher.OnSetDetails(farmWidget, item);
        }
    }

    private static void PromotePriorityItemsToFront(List<ItemDefinition> items, bool promoteZeroPlantedQuests, bool promoteUnlocks)
    {
        var questZeroNow = new List<ItemDefinition>();
        var questZeroOtherSeason = new List<ItemDefinition>();
        var unlockNow = new List<ItemDefinition>();
        var unlockOtherSeason = new List<ItemDefinition>();
        var rest = new List<ItemDefinition>();

        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item == null)
            {
                rest.Add(item);
                continue;
            }

            if (promoteZeroPlantedQuests &&
                QuestTracker.TryGetByHash(item.Hash, out var qInfo) &&
                qInfo.IsUnlocked &&
                qInfo.IsZeroPlanted)
            {
                if (qInfo.CanPlantNow)
                    questZeroNow.Add(item);
                else
                    questZeroOtherSeason.Add(item);
                continue;
            }

            if (promoteUnlocks &&
                UnlockTracker.TryGetByHash(item.Hash, out var entry) &&
                entry.IsSourceUnlocked &&
                entry.Targets.Count > 0)
            {
                if (entry.CanPlantNow)
                    unlockNow.Add(item);
                else
                    unlockOtherSeason.Add(item);
                continue;
            }

            rest.Add(item);
        }

        items.Clear();
        items.AddRange(questZeroNow);
        items.AddRange(questZeroOtherSeason);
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
