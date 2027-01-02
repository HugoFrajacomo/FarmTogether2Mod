using System;
using System.Collections.Generic;
using Core;
using Logic;
using Logic.Definition;
using Logic.Farm;

namespace UnlockHelper;

public sealed class DlcGroupInfo
{
    public GameDLCs Dlc;
    public string Name;
    public int ItemCount;
}

/// <summary>
/// Scans Logic.ItemManager for all FarmItemDefinitions belonging to DLCs that the player
/// does NOT currently own (or that are not yet enabled/released), grouped 1 card per item family
/// (BaseVariant) for preview-only browsing inside the custom "DLCs" shop tab.
/// Strictly respects DLC ownership — never bypasses FarmData.CheckDLC.
/// </summary>
public static class DlcPreviewCatalog
{
    private static readonly List<DlcGroupInfo> _availableDlcs = new();
    private static readonly Dictionary<GameDLCs, List<ItemDefinition>> _itemsByDlc = new();
    private static readonly List<ItemDefinition> _allUnownedItems = new();
    private static float _lastRefreshTime = -999f;

    public static IReadOnlyList<DlcGroupInfo> AvailableDlcs => _availableDlcs;
    public static int TotalCount => _allUnownedItems.Count;

    public static void EnsureRefreshed(FarmData farm, bool force = false)
    {
        if (!force && _lastRefreshTime > 0f && UnityEngine.Time.unscaledTime - _lastRefreshTime < 4.0f)
        {
            return;
        }
        Refresh(farm);
    }

    public static void Refresh(FarmData farm)
    {
        _availableDlcs.Clear();
        _itemsByDlc.Clear();
        _allUnownedItems.Clear();
        _lastRefreshTime = UnityEngine.Time.unscaledTime;

        try
        {
            // Collect all FarmItemDefinitions from ItemManager (including unowned/disabled DLC items)
            var candidates = new List<FarmItemDefinition>(128);
            var seenHashes = new HashSet<int>();

            var shopLists = ItemManager.shopItemsList;
            if (shopLists != null)
            {
                for (int i = 0; i < shopLists.Length; i++)
                {
                    var list = shopLists[i];
                    if (list == null) continue;
                    for (int j = 0; j < list.Count; j++)
                    {
                        var def = list[j]?.TryCast<FarmItemDefinition>();
                        if (def != null && seenHashes.Add(def.Hash))
                        {
                            candidates.Add(def);
                        }
                    }
                }
            }

            // Fallback / supplement from ItemManager.ItemDictionary in case unreleased DLC items aren't in shopItemsList
            try
            {
                var dict = ItemManager.ItemDictionary;
                if (dict != null)
                {
                    foreach (var kvp in dict)
                    {
                        var def = kvp.Value?.TryCast<FarmItemDefinition>();
                        if (def != null && seenHashes.Add(def.Hash))
                        {
                            candidates.Add(def);
                        }
                    }
                }
            }
            catch { }

            // Filter to unowned or not-yet-enabled DLC items, deduplicated to 1 card per family (BaseVariant)
            var familySeen = new HashSet<int>();
            var familyRep = new Dictionary<int, FarmItemDefinition>();

            for (int i = 0; i < candidates.Count; i++)
            {
                var def = candidates[i];
                if (!IsUnownedOrUnreleasedDlcItem(farm, def)) continue;

                int familyKey = GetFamilyKey(def, out FarmItemDefinition baseRep);
                if (!familySeen.Contains(familyKey))
                {
                    familySeen.Add(familyKey);
                    familyRep[familyKey] = baseRep ?? def;
                }
                else if (baseRep != null && baseRep.Hash == def.Hash)
                {
                    // Prefer the canonical BaseVariant when present
                    familyRep[familyKey] = def;
                }
            }

            foreach (var def in familyRep.Values)
            {
                if (def == null) continue;
                var dlc = def.RequiredDLC;
                if (dlc == GameDLCs.None) continue;

                _allUnownedItems.Add(def);
                if (!_itemsByDlc.TryGetValue(dlc, out var list))
                {
                    list = new List<ItemDefinition>();
                    _itemsByDlc[dlc] = list;
                }
                list.Add(def);
            }

            foreach (var kvp in _itemsByDlc)
            {
                _availableDlcs.Add(new DlcGroupInfo
                {
                    Dlc = kvp.Key,
                    Name = GetDlcDisplayName(kvp.Key),
                    ItemCount = kvp.Value.Count
                });
            }

            _availableDlcs.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

            Plugin.Logger?.LogInfo($"DlcPreviewCatalog: {_allUnownedItems.Count} itens de {_availableDlcs.Count} DLC(s) não adquirida(s)/não lançada(s) encontrados.");
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"DlcPreviewCatalog Refresh erro: {ex.Message}");
        }
    }

    public static Il2CppSystem.Collections.Generic.List<ItemDefinition> GetItemsForDlc(FarmData farm, GameDLCs filter)
    {
        EnsureRefreshed(farm);

        var result = new Il2CppSystem.Collections.Generic.List<ItemDefinition>();
        List<ItemDefinition> src = filter == GameDLCs.None
            ? _allUnownedItems
            : (_itemsByDlc.TryGetValue(filter, out var byDlc) ? byDlc : null);

        if (src == null) return result;

        for (int i = 0; i < src.Count; i++)
        {
            if (src[i] != null) result.Add(src[i]);
        }
        return result;
    }

    public static int GetCountForDlc(GameDLCs filter)
    {
        if (filter == GameDLCs.None) return _allUnownedItems.Count;
        return _itemsByDlc.TryGetValue(filter, out var list) ? list.Count : 0;
    }

    /// <summary>
    /// Returns true if the item requires a DLC that the player does NOT own on this farm
    /// OR if the DLC item is currently disabled/unreleased in the game files.
    /// </summary>
    public static bool IsUnownedOrUnreleasedDlcItem(FarmData farm, ItemDefinition def)
    {
        if (def == null) return false;

        try
        {
            if (!def.RequiresDLC || def.RequiredDLC == GameDLCs.None) return false;

            if (!def.IsEnabled) return true;

            if (farm != null)
            {
                return !farm.CheckDLC(def.RequiredDLC);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    public static string GetDlcDisplayName(GameDLCs dlc)
    {
        if (dlc == GameDLCs.None) return "Todas";

        try
        {
            var dlcObj = DLCManager.GetDLC(dlc);
            if (dlcObj != null)
            {
                if (!string.IsNullOrWhiteSpace(dlcObj.Name)) return dlcObj.Name.Trim();
                if (!string.IsNullOrWhiteSpace(dlcObj.SimpleName)) return dlcObj.SimpleName.Trim();
            }
        }
        catch { }

        return dlc switch
        {
            GameDLCs.Explorer   => "Explorador",
            GameDLCs.Meadow     => "Pradaria",
            GameDLCs.Gothic     => "Gótico",
            GameDLCs.Arctic     => "Ártico",
            GameDLCs.Scifi      => "Ficção Científica",
            GameDLCs.Japan      => "Japão",
            GameDLCs.ArmyOfRuin => "Army of Ruin",
            GameDLCs.Fantasy    => "Fantasia",
            _                   => dlc.ToString()
        };
    }

    public static string GetDlcSnippetSafe(GameDLCs dlc)
    {
        if (dlc == GameDLCs.None) return string.Empty;
        try
        {
            string snip = DLC.GetDLCSnippet(dlc);
            if (!string.IsNullOrWhiteSpace(snip)) return snip;
        }
        catch { }
        return string.Empty;
    }

    private static int GetFamilyKey(FarmItemDefinition def, out FarmItemDefinition baseRep)
    {
        baseRep = def;
        try
        {
            var cust = def.TryCast<ICustomizableItem>();
            if (cust != null)
            {
                var bv = cust.BaseVariant;
                if (bv != null)
                {
                    var bvFarm = bv.TryCast<FarmItemDefinition>();
                    if (bvFarm != null)
                    {
                        baseRep = bvFarm;
                        return bvFarm.Hash;
                    }
                    var bvItem = bv.TryCast<ItemDefinition>();
                    if (bvItem != null)
                    {
                        return bvItem.Hash;
                    }
                }
            }
        }
        catch { }

        return def.Hash;
    }
}
