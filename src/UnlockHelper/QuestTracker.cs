using System;
using System.Collections.Generic;
using Core;
using Logic;
using Logic.Definition;
using Logic.Farm;

namespace UnlockHelper;

public sealed class QuestNeedInfo
{
    public int ItemHash { get; set; }
    public uint Progress { get; set; }
    public uint Required { get; set; }
    public int PlantedCount { get; set; }
    public bool CanPlantNow { get; set; }
    public bool IsUnlocked { get; set; }
    public bool IsZeroPlanted => PlantedCount == 0;
    public uint Remaining => Required > Progress ? Required - Progress : 0;
}

public static class QuestTracker
{
    private static readonly Dictionary<int, QuestNeedInfo> _byHash = new();

    public static bool TryGetByHash(int hash, out QuestNeedInfo info)
    {
        return _byHash.TryGetValue(hash, out info);
    }

    public static void Refresh()
    {
        _byHash.Clear();

        FarmData farm;
        try
        {
            farm = FarmData.CurrentFarm;
        }
        catch
        {
            return;
        }

        if (farm == null) return;

        var activeQuests = farm.ActiveQuests;
        if (activeQuests == null || activeQuests.Count == 0) return;

        for (int q = 0; q < activeQuests.Count; q++)
        {
            var quest = activeQuests[q];
            if (quest == null || quest.Complete) continue;

            var items = quest.QuestItems;
            if (items == null) continue;

            for (int i = 0; i < items.Count; i++)
            {
                var qi = items[i];
                if (qi == null || qi.Complete) continue;

                var harvestable = qi.Item;
                if (harvestable == null) continue;

                ItemDefinition itemDef;
                try
                {
                    itemDef = harvestable.Item;
                }
                catch
                {
                    itemDef = harvestable.TryCast<ItemDefinition>();
                }
                if (itemDef == null) continue;

                int hash = itemDef.Hash;
                if (!_byHash.TryGetValue(hash, out var info))
                {
                    var farmDef = itemDef.TryCast<FarmItemDefinition>();
                    var shopDef = itemDef.TryCast<ShopItemDefinition>();
                    var plantable = itemDef.TryCast<PlantableItemDefinition>();

                    int planted = 0;
                    if (farmDef != null)
                    {
                        try { planted = farm.CheckItemCount(farmDef); } catch { }
                    }

                    bool unlocked = shopDef == null || farm.IsUnlocked(shopDef) == UnlockState.Unlocked;
                    bool canPlantNow = true;
                    if (plantable != null)
                    {
                        canPlantNow = SeasonsHelper.MatchesMask(farm.CurrentSeason, plantable.PlantSeasonMask);
                    }

                    info = new QuestNeedInfo
                    {
                        ItemHash = hash,
                        PlantedCount = planted,
                        CanPlantNow = canPlantNow,
                        IsUnlocked = unlocked
                    };
                    _byHash[hash] = info;
                }

                info.Progress += qi.Progress;
                info.Required += qi.RequiredAmount;
            }
        }
    }
}
