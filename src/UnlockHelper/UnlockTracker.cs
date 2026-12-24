using System;
using System.Collections.Generic;
using Core;
using Logic;
using Logic.Definition;
using Logic.Farm;

namespace UnlockHelper;

public sealed class UnlockTarget
{
    public string TargetName { get; set; }
    public uint RequiredLevel { get; set; }
    public uint TargetFarmMinLevel { get; set; }
    public bool MeetsFarmLevel { get; set; }
    public string CategoryLabel { get; set; }
}

public sealed class UnlockEntry
{
    public int SourceHash { get; set; }
    public string SourceId { get; set; }
    public string SourceName { get; set; }
    public ShopItemType Category { get; set; }
    public bool IsFarmItem { get; set; }
    public FarmItemDefinition FarmDefinition { get; set; }
    public uint CurrentLevel { get; set; }
    public float XpProgress { get; set; }
    public int PlantedCount { get; set; }
    public bool IsSourceUnlocked { get; set; }
    public bool CanPlantNow { get; set; }
    public SeasonMask PlantSeasonMask { get; set; }
    public List<UnlockTarget> Targets { get; } = new();

    public uint NextRequiredLevel => Targets.Count > 0 ? Targets[0].RequiredLevel : 0;
    public int LevelsRemaining => Targets.Count > 0 ? Math.Max(0, (int)Targets[0].RequiredLevel - (int)CurrentLevel) : 0;
}

public static class UnlockTracker
{
    private static readonly ShopItemType[] FarmShopTypes =
    {
        ShopItemType.Crop,
        ShopItemType.Tree,
        ShopItemType.Flower,
        ShopItemType.Animal,
        ShopItemType.Pond,
        ShopItemType.Herb,
        ShopItemType.Building,
        ShopItemType.Decoration,
        ShopItemType.Fence,
        ShopItemType.Road,
        ShopItemType.Floor,
        ShopItemType.TileMod,
        ShopItemType.House,
        ShopItemType.Mine
    };

    private static readonly List<UnlockEntry> _entries = new();
    private static readonly Dictionary<int, UnlockEntry> _byHash = new();

    public static IReadOnlyList<UnlockEntry> Entries => _entries;
    public static Season CurrentSeason { get; private set; } = Season.Spring;
    public static uint CurrentFarmLevel { get; private set; }
    public static bool HasActiveFarm { get; private set; }

    public static bool TryGetByHash(int hash, out UnlockEntry entry)
    {
        return _byHash.TryGetValue(hash, out entry);
    }

    public static void Refresh()
    {
        _entries.Clear();
        _byHash.Clear();

        FarmData farm;
        try
        {
            farm = FarmData.CurrentFarm;
        }
        catch
        {
            HasActiveFarm = false;
            return;
        }

        if (farm == null)
        {
            HasActiveFarm = false;
            return;
        }

        HasActiveFarm = true;
        CurrentSeason = farm.CurrentSeason;
        CurrentFarmLevel = farm.Experience != null ? farm.Experience.Level : 1u;

        var visitedTargetHashes = new HashSet<int>();

        // 1. Farm items (Crops, Trees, Flowers, Animals, Ponds, Herbs, Buildings, etc.)
        foreach (var shopType in FarmShopTypes)
        {
            try
            {
                var list = ItemManager.GetFarmItemList(shopType);
                if (list == null) continue;
                for (int i = 0; i < list.Count; i++)
                {
                    ProcessTarget(farm, list[i], visitedTargetHashes);
                }
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogDebug($"Erro lendo lista {shopType}: {ex.Message}");
            }
        }

        // 2. Recipes
        try
        {
            var recipes = ItemManager.RecipeList;
            if (recipes != null)
            {
                for (int i = 0; i < recipes.Count; i++)
                {
                    ProcessTarget(farm, recipes[i], visitedTargetHashes);
                }
            }
        }
        catch { }

        // 3. Town items
        try
        {
            var townItems = ItemManager.TownItemList;
            if (townItems != null)
            {
                for (int i = 0; i < townItems.Count; i++)
                {
                    ProcessTarget(farm, townItems[i], visitedTargetHashes);
                }
            }
        }
        catch { }

        // 4. Mine items
        try
        {
            var mineDict = ItemManager.MineItemDictionary;
            if (mineDict != null)
            {
                foreach (var kvp in mineDict)
                {
                    ProcessTarget(farm, kvp.Value, visitedTargetHashes);
                }
            }
        }
        catch { }

        // 5. House items
        try
        {
            var houseDict = ItemManager.HouseItemDictionary;
            if (houseDict != null)
            {
                foreach (var kvp in houseDict)
                {
                    ProcessTarget(farm, kvp.Value, visitedTargetHashes);
                }
            }
        }
        catch { }

        // Sort targets inside each entry by RequiredLevel ascending
        foreach (var entry in _entries)
        {
            entry.Targets.Sort((a, b) =>
            {
                int cmp = a.RequiredLevel.CompareTo(b.RequiredLevel);
                if (cmp != 0) return cmp;
                return string.Compare(a.TargetName, b.TargetName, StringComparison.OrdinalIgnoreCase);
            });
        }
    }

    private static void ProcessTarget(FarmData farm, ShopItemDefinition target, HashSet<int> visitedTargetHashes)
    {
        if (target == null) return;

        int targetHash = target.Hash;
        if (!visitedTargetHashes.Add(targetHash)) return;

        if (!target.IsEnabled) return;
        if (target.IsSecret) return;

        // Skip items requiring DLC the farm owner does not have
        if (target.RequiresDLC && !farm.CheckOwnerDLC(target.RequiredDLC)) return;

        // Skip inactive event items
        if (target.IsEventItem && !farm.CheckEventItem(target)) return;

        // Skip items already unlocked
        var unlockState = farm.IsUnlocked(target);
        if (unlockState == UnlockState.Unlocked ||
            unlockState == UnlockState.Locked_DLC ||
            unlockState == UnlockState.Locked_Event ||
            unlockState == UnlockState.Locked_Secret)
        {
            return;
        }

        var reqs = target.ItemLevelRequirements;
        if (reqs == null || reqs.Count == 0) return;

        string targetName = SafeGetItemName(target);
        string targetCategory = GetTargetCategoryLabel(target);
        uint targetMinLevel = target.MinLevel;
        bool meetsFarmLevel = CurrentFarmLevel >= targetMinLevel;

        for (int i = 0; i < reqs.Count; i++)
        {
            var req = reqs[i];
            if (req == null) continue;

            var sourceLevelable = req.Item;
            if (sourceLevelable == null) continue;

            uint reqLevel = req.Level;
            if (reqLevel == 0) continue;

            // Use the game's own exact check (handles prestige properly)
            if (farm.HasItemLevel(sourceLevelable, reqLevel)) continue;

            int sourceHash = sourceLevelable.Hash;
            if (!_byHash.TryGetValue(sourceHash, out var entry))
            {
                entry = CreateEntry(farm, sourceLevelable, req.itemDef);
                if (entry == null) continue;
                _byHash[sourceHash] = entry;
                _entries.Add(entry);
            }

            // Avoid duplicate target under the same source
            bool exists = false;
            for (int t = 0; t < entry.Targets.Count; t++)
            {
                if (entry.Targets[t].TargetName == targetName && entry.Targets[t].RequiredLevel == reqLevel)
                {
                    exists = true;
                    break;
                }
            }

            if (!exists)
            {
                entry.Targets.Add(new UnlockTarget
                {
                    TargetName = targetName,
                    RequiredLevel = reqLevel,
                    TargetFarmMinLevel = targetMinLevel,
                    MeetsFarmLevel = meetsFarmLevel,
                    CategoryLabel = targetCategory
                });
            }
        }
    }

    private static UnlockEntry CreateEntry(FarmData farm, ILeveleableItem sourceLevelable, ItemDefinition fallbackDef)
    {
        var itemDef = fallbackDef ?? sourceLevelable.TryCast<ItemDefinition>();
        var shopDef = itemDef != null ? itemDef.TryCast<ShopItemDefinition>() : sourceLevelable.TryCast<ShopItemDefinition>();
        var farmDef = itemDef != null ? itemDef.TryCast<FarmItemDefinition>() : sourceLevelable.TryCast<FarmItemDefinition>();
        var plantable = itemDef != null ? itemDef.TryCast<PlantableItemDefinition>() : sourceLevelable.TryCast<PlantableItemDefinition>();

        uint currentLevel = farm.GetItemLevel(sourceLevelable, out _);
        float progress = farm.GetItemLevelProgress(sourceLevelable);

        bool isSourceUnlocked = shopDef == null || farm.IsUnlocked(shopDef) == UnlockState.Unlocked;

        SeasonMask mask = SeasonMask.Any;
        bool canPlantNow = true;
        if (plantable != null)
        {
            mask = plantable.PlantSeasonMask;
            canPlantNow = SeasonsHelper.MatchesMask(farm.CurrentSeason, mask);
        }

        int plantedCount = 0;
        if (farmDef != null)
        {
            try
            {
                plantedCount = farm.CheckItemCount(farmDef);
            }
            catch { }
        }

        return new UnlockEntry
        {
            SourceHash = sourceLevelable.Hash,
            SourceId = sourceLevelable.Id ?? string.Empty,
            SourceName = itemDef != null ? SafeGetItemName(itemDef) : (sourceLevelable.Name ?? sourceLevelable.Id ?? "Item"),
            Category = farmDef != null ? farmDef.Category : ShopItemType.None,
            IsFarmItem = farmDef != null,
            FarmDefinition = farmDef,
            CurrentLevel = currentLevel,
            XpProgress = Math.Clamp(progress, 0f, 1f),
            PlantedCount = plantedCount,
            IsSourceUnlocked = isSourceUnlocked,
            CanPlantNow = canPlantNow,
            PlantSeasonMask = mask
        };
    }

    private static string SafeGetItemName(ItemDefinition def)
    {
        try
        {
            var n = def.Name;
            if (!string.IsNullOrWhiteSpace(n)) return n;
        }
        catch { }

        try
        {
            var sn = def.SimpleName;
            if (!string.IsNullOrWhiteSpace(sn)) return sn;
        }
        catch { }

        return def.Id ?? def.name ?? "Desconhecido";
    }

    private static string GetTargetCategoryLabel(ShopItemDefinition target)
    {
        var farmDef = target.TryCast<FarmItemDefinition>();
        if (farmDef != null)
        {
            return GetCategoryShortName(farmDef.Category);
        }

        if (target.TryCast<RecipeDefinition>() != null) return "Receita";
        return "Outro";
    }

    public static string GetCategoryShortName(ShopItemType cat)
    {
        return cat switch
        {
            ShopItemType.Crop => "Plantação",
            ShopItemType.Tree => "Árvore",
            ShopItemType.Flower => "Flor",
            ShopItemType.Animal => "Animal",
            ShopItemType.Pond => "Peixe",
            ShopItemType.Herb => "Erva",
            ShopItemType.Building => "Construção",
            ShopItemType.House => "Casa",
            ShopItemType.Mine => "Mina",
            ShopItemType.Decoration => "Decoração",
            _ => "Outro"
        };
    }

    public static string GetSeasonName(Season s)
    {
        return s switch
        {
            Season.Spring => "Primavera",
            Season.Summer => "Verão",
            Season.Fall => "Outono",
            Season.Winter => "Inverno",
            _ => s.ToString()
        };
    }

    public static string FormatSeasonMask(SeasonMask mask)
    {
        if (mask == SeasonMask.Any) return "Todas";
        var parts = new List<string>(4);
        if ((mask & SeasonMask.Spring) != 0) parts.Add("Pri");
        if ((mask & SeasonMask.Summer) != 0) parts.Add("Ver");
        if ((mask & SeasonMask.Fall) != 0) parts.Add("Out");
        if ((mask & SeasonMask.Winter) != 0) parts.Add("Inv");
        return parts.Count > 0 ? string.Join("/", parts) : "-";
    }
}
