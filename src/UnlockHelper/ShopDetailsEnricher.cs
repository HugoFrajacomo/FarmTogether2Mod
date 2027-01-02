using System;
using System.Text;
using System.Text.RegularExpressions;
using Logic;
using Logic.Definition;
using Logic.Farm;
using UnityEngine;
using UnityEngine.UI;

namespace UnlockHelper;

public static class ShopDetailsEnricher
{
    private const double SeasonMinutes = 17.0;
    private static double? _growTimeSecondsScale;
    private static bool _unitLogged;

    public static void OnSetDetails(ShopFarmDetailsWidget widget, ShopItemDefinition item)
    {
        if (widget == null || item == null) return;

        bool showUnlockDetails = Plugin.EnableShopUnlockDetails == null || Plugin.EnableShopUnlockDetails.Value;
        bool showProfitPerHour = Plugin.EnableShopProfitPerHour == null || Plugin.EnableShopProfitPerHour.Value;
        bool showQuestAlerts = Plugin.EnableShopQuestAlerts == null || Plugin.EnableShopQuestAlerts.Value;

        var farm = FarmData.CurrentFarm;
        if (farm == null) return;

        bool isDlcPreviewItem = DlcPreviewCatalog.IsUnownedOrUnreleasedDlcItem(farm, item);
        if (!showUnlockDetails && !showProfitPerHour && !showQuestAlerts && !isDlcPreviewItem) return;

        var contentLabel = widget.ContentLabel;
        if (contentLabel == null) return;

        try
        {
            UnlockTracker.Refresh();
            QuestTracker.Refresh();

            string existing = contentLabel.text ?? string.Empty;
            if (existing.Contains("<!--UH-->")) return;

            bool usesAlignRight = existing.Contains("<align=right>", StringComparison.OrdinalIgnoreCase);
            string xpSprite = DetectXpSpriteTag(existing);

            var extra = new StringBuilder();
            var farmDef = item.TryCast<FarmItemDefinition>();

            // 0. Unowned / unreleased DLC preview notice (always shown when viewing a DLC preview item)
            if (isDlcPreviewItem)
            {
                string dlcName = DlcPreviewCatalog.GetDlcDisplayName(item.RequiredDLC);
                string dlcSnip = DlcPreviewCatalog.GetDlcSnippetSafe(item.RequiredDLC);
                string dlcVal = string.IsNullOrEmpty(dlcSnip)
                    ? $"<b>{dlcName}</b>"
                    : $"{dlcSnip} <b>{dlcName}</b>";

                AppendNativeRow(extra, "DLC", dlcVal, usesAlignRight);
                AppendWrappedBlock(extra, "Aviso", "<color=#B71C1C><b>Somente visualização (DLC não adquirida / não lançada)</b></color>");
            }

            // 1. Quest progress & "0 plantados" alert
            if (showQuestAlerts && QuestTracker.TryGetByHash(item.Hash, out var qInfo))
            {
                if (qInfo.IsZeroPlanted)
                {
                    AppendWrappedBlock(extra, "Missão", $"<color=#B71C1C><b>{qInfo.Progress}/{qInfo.Required} (0 plantados!)</b></color>");
                }
                else
                {
                    AppendNativeRow(extra, "Missão", $"<color=#1B5E20><b>{qInfo.Progress}/{qInfo.Required}</b></color>", usesAlignRight);
                }
            }

            // 2. Unlock target name (always 2 lines with auto word-wrap) + count currently planted on the farm
            if (showUnlockDetails)
            {
                if (UnlockTracker.TryGetByHash(item.Hash, out var unlockEntry) && unlockEntry.Targets.Count > 0)
                {
                    var first = unlockEntry.Targets[0];
                    string targetStr = $"{first.TargetName} (Nv.{first.RequiredLevel})";
                    if (unlockEntry.Targets.Count > 1)
                    {
                        targetStr += $" +{unlockEntry.Targets.Count - 1}";
                    }
                    AppendWrappedBlock(extra, "Desbloqueia", $"<b>{targetStr}</b>");
                }

                if (farmDef != null)
                {
                    int count = 0;
                    try { count = farm.CheckItemCount(farmDef); } catch { }
                    string countVal = count > 0
                        ? $"<b>{count:N0}</b>"
                        : "<color=#8D5524>0</color>";
                    AppendNativeRow(extra, "Na fazenda", countVal, usesAlignRight);
                }
            }

            // 3. Net Profit/hour & XP/hour for harvestable items
            if (showProfitPerHour)
            {
                var harvestDef = item.TryCast<HarvestItemDefinition>();
                if (harvestDef != null && TryComputeRatesPerHour(farm, harvestDef, out var profitPerHour, out bool isNegativeProfit, out double xpPerHour))
                {
                    string profitText = FormatMoneyPerHour(profitPerHour, isNegativeProfit);
                    if (!string.IsNullOrEmpty(profitText))
                    {
                        AppendNativeRow(extra, "Lucro/hora", profitText, usesAlignRight);
                    }

                    if (xpPerHour > 0.05)
                    {
                        string xpFormatted = xpPerHour >= 100
                            ? $"{Math.Round(xpPerHour):N0}"
                            : $"{xpPerHour:0.#}";
                        string xpVal = string.IsNullOrEmpty(xpSprite)
                            ? $"{xpFormatted} XP/h"
                            : $"{xpFormatted} {xpSprite}/h";
                        AppendNativeRow(extra, "XP/hora", xpVal, usesAlignRight);
                    }
                }
            }

            if (extra.Length > 0)
            {
                contentLabel.enableWordWrapping = true;
                contentLabel.text = existing.TrimEnd('\r', '\n') + extra.ToString();

                var selfRt = contentLabel.rectTransform;
                if (selfRt != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(selfRt);
                }

                var parentRt = contentLabel.transform != null && contentLabel.transform.parent != null
                    ? contentLabel.transform.parent.TryCast<RectTransform>()
                    : null;
                if (parentRt != null)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(parentRt);
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogDebug($"ShopDetailsEnricher erro: {ex.Message}");
        }
    }

    private static void AppendWrappedBlock(StringBuilder sb, string headerLabel, string valueLine)
    {
        sb.Append('\n');
        sb.Append(headerLabel);
        sb.Append("\n  ");
        sb.Append(valueLine);
    }

    private static void AppendNativeRow(StringBuilder sb, string leftLabel, string rightValue, bool usesAlignRight)
    {
        sb.Append('\n');
        if (usesAlignRight)
        {
            sb.Append(leftLabel);
            sb.Append("<line-height=0>\n<align=right>");
            sb.Append(rightValue);
            sb.Append("</align>\n<line-height=100%>");
        }
        else
        {
            sb.Append(leftLabel);
            sb.Append("<pos=48%>");
            sb.Append(rightValue);
        }
    }

    private static string DetectXpSpriteTag(string existingText)
    {
        if (string.IsNullOrEmpty(existingText)) return string.Empty;

        try
        {
            // Look for TMP <sprite ...> tags mentioning xp/exp/star/level in the existing Buy/Produces lines
            var matches = Regex.Matches(existingText, @"<sprite[^>]+>", RegexOptions.IgnoreCase);
            for (int i = 0; i < matches.Count; i++)
            {
                string tag = matches[i].Value;
                if (tag.IndexOf("xp", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    tag.IndexOf("exp", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return tag;
                }
            }
        }
        catch { }

        return string.Empty;
    }

    private static double GetGrowTimeSecondsMultiplier()
    {
        if (_growTimeSecondsScale.HasValue) return _growTimeSecondsScale.Value;

        // Calibrate against DefaultCrop (Lettuce = 10 min):
        // <= 60 => stored in minutes (x60s), >= 300 => stored in seconds (x1s)
        double mult = 1.0;
        try
        {
            var defCrop = ItemManager.GetDefaultCrop();
            if (defCrop != null && defCrop.GrowTime > 0)
            {
                mult = defCrop.GrowTime <= 60 ? 60.0 : 1.0;
                if (!_unitLogged)
                {
                    _unitLogged = true;
                    Plugin.Logger?.LogInfo($"ShopDetailsEnricher: DefaultCrop GrowTime={defCrop.GrowTime} -> escala={(mult > 1 ? "minutos" : "segundos")}.");
                }
            }
        }
        catch { }

        _growTimeSecondsScale = mult;
        return mult;
    }

    private static bool TryComputeRatesPerHour(
        FarmData farm,
        HarvestItemDefinition harvestDef,
        out FarmMoney netPerHour,
        out bool isNegative,
        out double xpPerHour)
    {
        netPerHour = default;
        isNegative = false;
        xpPerHour = 0;

        var levelable = harvestDef.TryCast<ILeveleableItem>();
        uint itemLevel = 1;
        PrestigeLevel prestige = default;
        if (levelable != null)
        {
            try { itemLevel = farm.GetItemLevel(levelable, out prestige); } catch { }
            if (itemLevel == 0) itemLevel = 1;
        }

        double secondsMult = GetGrowTimeSecondsMultiplier();
        double cycleHours = 0;
        FarmMoney harvestMoney = default;
        FarmMoney replantCost = default;
        double totalXp = 0;

        var crop = harvestDef.TryCast<CropDefinition>();
        if (crop != null && crop.GrowTime > 0)
        {
            cycleHours = (crop.GrowTime * secondsMult) / 3600.0;
            harvestMoney = crop.GetHarvestMoney(itemLevel, prestige, 1f);
            replantCost = farm.GetPrice(crop);
            totalXp = crop.BuyXp + crop.HarvestXp;
        }
        else
        {
            var herb = harvestDef.TryCast<HerbDefinition>();
            if (herb != null && herb.GrowTime > 0)
            {
                cycleHours = (herb.GrowTime * secondsMult) / 3600.0;
                harvestMoney = herb.GetHarvestMoney(itemLevel, prestige, 1f);
                replantCost = farm.GetPrice(herb);
                totalXp = herb.BuyXp + herb.HarvestXp;
            }
            else
            {
                var flower = harvestDef.TryCast<FlowerDefinition>();
                if (flower != null && flower.GrowTime > 0)
                {
                    cycleHours = (flower.GrowTime * secondsMult) / 3600.0;
                    harvestMoney = flower.GetHarvestMoney(itemLevel, prestige, 0u, 1f);
                    totalXp = flower.HarvestXp;
                }
                else
                {
                    var animal = harvestDef.TryCast<AnimalDefinition>();
                    if (animal != null && animal.HarvestTime > 0)
                    {
                        cycleHours = (animal.HarvestTime * secondsMult) / 3600.0;
                        harvestMoney = animal.GetHarvestMoney(itemLevel, prestige, 1f);
                        totalXp = animal.HarvestXp;
                    }
                    else
                    {
                        var tree = harvestDef.TryCast<TreeDefinition>();
                        if (tree != null)
                        {
                            int seasonsPerYear = Math.Max(1, SeasonsHelper.NumberOfSeasons(tree.HarvestSeasons));
                            cycleHours = (4.0 / seasonsPerYear) * (SeasonMinutes / 60.0);
                            harvestMoney = tree.GetHarvestMoney(itemLevel, prestige, 1f);
                            totalXp = tree.HarvestXp;
                        }
                        else
                        {
                            var pond = harvestDef.TryCast<PondDefinition>();
                            if (pond != null)
                            {
                                uint waitSeasons = Math.Max(1u, pond.HarvestWaitSeasons);
                                cycleHours = waitSeasons * (SeasonMinutes / 60.0);
                                harvestMoney = pond.GetHarvestMoney(itemLevel, prestige, 1f);
                                totalXp = pond.HarvestXp;
                            }
                        }
                    }
                }
            }
        }

        if (cycleHours <= 0.0001) return false;

        long netCoins = harvestMoney.Coins - replantCost.Coins;
        long netBills = harvestMoney.Bills - replantCost.Bills;
        long netMedals = harvestMoney.Medals - replantCost.Medals;

        long coinsH = (long)Math.Round(netCoins / cycleHours);
        long billsH = (long)Math.Round(netBills / cycleHours);
        long medalsH = (long)Math.Round(netMedals / cycleHours);

        if (coinsH < 0 || billsH < 0 || medalsH < 0)
        {
            // Only flag negative if primary currency is negative
            isNegative = (coinsH <= 0 && billsH <= 0 && medalsH <= 0) && (coinsH < 0 || billsH < 0 || medalsH < 0);
        }

        netPerHour = new FarmMoney(Math.Abs(coinsH), Math.Abs(billsH), Math.Abs(medalsH));
        xpPerHour = totalXp / cycleHours;
        return true;
    }

    private static string FormatMoneyPerHour(FarmMoney money, bool isNegative)
    {
        if (money.Coins == 0 && money.Bills == 0 && money.Medals == 0)
        {
            return "0/h";
        }

        try
        {
            var sb = new Il2CppSystem.Text.StringBuilder();
            money.ToString(sb, false, default);
            string formatted = sb.ToString();
            if (!string.IsNullOrWhiteSpace(formatted))
            {
                return isNegative
                    ? $"<color=#B71C1C>-{formatted}/h</color>"
                    : $"{formatted}/h";
            }
        }
        catch { }

        string prefix = isNegative ? "-" : "";
        string s = string.Empty;
        if (money.Coins > 0) s += $"{prefix}{money.Coins:N0} Ouro/h";
        if (money.Bills > 0) s += (s.Length > 0 ? " " : "") + $"{prefix}{money.Bills:N0} Diam./h";
        if (money.Medals > 0) s += (s.Length > 0 ? " " : "") + $"{prefix}{money.Medals:N0} Med./h";
        return isNegative ? $"<color=#B71C1C>{s}</color>" : s;
    }
}
