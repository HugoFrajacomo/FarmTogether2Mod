using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Core;
using Logic;
using Logic.Definition;
using Logic.Farm;
using UnityEngine;

namespace UnlockHelper;

public enum ShopColorFilter
{
    All = 0,
    Red,
    Orange,
    Yellow,
    Green,
    Cyan,
    Blue,
    Purple,
    Pink,
    White,
    Gray,
    Black,
    Brown
}

public readonly struct ColorSwatchInfo
{
    public ShopColorFilter Filter { get; }
    public string Label { get; }
    public Color SwatchColor { get; }

    public ColorSwatchInfo(ShopColorFilter filter, string label, Color swatchColor)
    {
        Filter = filter;
        Label = label;
        SwatchColor = swatchColor;
    }
}

public static class ColorVariantCatalog
{
    public static readonly ColorSwatchInfo[] Swatches =
    {
        new(ShopColorFilter.All,    "Todas",    new Color(0.95f, 0.87f, 0.68f, 1f)),
        new(ShopColorFilter.Red,    "Vermelho", new Color(0.86f, 0.17f, 0.18f, 1f)),
        new(ShopColorFilter.Orange, "Laranja",  new Color(0.96f, 0.50f, 0.12f, 1f)),
        new(ShopColorFilter.Yellow, "Amarelo",  new Color(0.98f, 0.84f, 0.16f, 1f)),
        new(ShopColorFilter.Green,  "Verde",    new Color(0.20f, 0.72f, 0.28f, 1f)),
        new(ShopColorFilter.Cyan,   "Ciano",    new Color(0.14f, 0.78f, 0.84f, 1f)),
        new(ShopColorFilter.Blue,   "Azul",     new Color(0.18f, 0.44f, 0.92f, 1f)),
        new(ShopColorFilter.Purple, "Roxo",     new Color(0.58f, 0.26f, 0.86f, 1f)),
        new(ShopColorFilter.Pink,   "Rosa",     new Color(0.96f, 0.44f, 0.70f, 1f)),
        new(ShopColorFilter.White,  "Branco",   new Color(0.96f, 0.96f, 0.94f, 1f)),
        new(ShopColorFilter.Gray,   "Cinza",    new Color(0.56f, 0.58f, 0.60f, 1f)),
        new(ShopColorFilter.Black,  "Preto",    new Color(0.14f, 0.14f, 0.16f, 1f)),
        new(ShopColorFilter.Brown,  "Marrom",   new Color(0.54f, 0.32f, 0.16f, 1f))
    };

    private static readonly ShopItemType[] VariantShopTypes =
    {
        ShopItemType.Decoration,
        ShopItemType.Building,
        ShopItemType.Fence,
        ShopItemType.Road,
        ShopItemType.Floor,
        ShopItemType.TileMod,
        ShopItemType.House
    };

    private sealed class VariantFamily
    {
        public FarmItemDefinition BaseItem;
        public readonly Dictionary<ShopColorFilter, FarmItemDefinition> ByColor = new();
    }

    private static readonly List<VariantFamily> _families = new();
    private static readonly Dictionary<ShopColorFilter, int> _counts = new();
    private static float _lastRefreshTime = -100f;
    private static IntPtr _lastFarmPtr = IntPtr.Zero;
    private static bool _loggedSummary;

    public static ColorSwatchInfo GetSwatchInfo(ShopColorFilter filter)
    {
        for (int i = 0; i < Swatches.Length; i++)
        {
            if (Swatches[i].Filter == filter) return Swatches[i];
        }
        return Swatches[0];
    }

    public static void Invalidate()
    {
        _lastRefreshTime = -100f;
    }

    public static void EnsureRefreshed(FarmData farm)
    {
        if (farm == null) return;
        if (_lastFarmPtr == farm.Pointer && Time.unscaledTime - _lastRefreshTime < 2.0f && _families.Count > 0)
        {
            return;
        }
        Refresh(farm);
    }

    public static void Refresh(FarmData farm)
    {
        _families.Clear();
        _counts.Clear();
        foreach (var sw in Swatches) _counts[sw.Filter] = 0;

        if (farm == null) return;

        _lastFarmPtr = farm.Pointer;
        _lastRefreshTime = Time.unscaledTime;

        var seenBaseHashes = new HashSet<int>();

        for (int t = 0; t < VariantShopTypes.Length; t++)
        {
            var shopType = VariantShopTypes[t];
            try
            {
                var list = ItemManager.GetFarmItemList(shopType);
                if (list == null) continue;

                for (int i = 0; i < list.Count; i++)
                {
                    var def = list[i];
                    if (def == null) continue;
                    if (!IsItemAvailableAndUnlocked(farm, def)) continue;

                    var cust = def.TryCast<ICustomizableItem>();
                    if (cust == null || !cust.HasVariants) continue;

                    var baseCust = cust.BaseVariant ?? cust;
                    var baseFarm = baseCust.TryCast<FarmItemDefinition>() ?? def;
                    if (baseFarm == null || !seenBaseHashes.Add(baseFarm.Hash)) continue;
                    if (!IsItemAvailableAndUnlocked(farm, baseFarm)) continue;

                    var variants = CollectFamilyVariants(farm, baseFarm, baseCust);
                    if (variants.Count < 2) continue;

                    var family = new VariantFamily { BaseItem = baseFarm };

                    for (int v = 0; v < variants.Count; v++)
                    {
                        var vDef = variants[v];
                        var detected = ClassifyVariantColor(vDef);
                        if (detected != ShopColorFilter.All && !family.ByColor.ContainsKey(detected))
                        {
                            family.ByColor[detected] = vDef;
                        }
                    }

                    // Keep only families where at least 1 variant maps to a color (or any customizable color set)
                    if (family.ByColor.Count == 0) continue;

                    _families.Add(family);
                    _counts[ShopColorFilter.All]++;

                    foreach (var kvp in family.ByColor)
                    {
                        _counts[kvp.Key] = _counts.TryGetValue(kvp.Key, out int cur) ? cur + 1 : 1;
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogDebug($"ColorVariantCatalog erro em {shopType}: {ex.Message}");
            }
        }

        if (!_loggedSummary && _families.Count > 0)
        {
            _loggedSummary = true;
            var sb = new StringBuilder();
            sb.Append($"ColorVariantCatalog: {_families.Count} famílias com variantes de cor -> ");
            for (int i = 1; i < Swatches.Length; i++)
            {
                var sw = Swatches[i];
                int c = _counts.TryGetValue(sw.Filter, out int cnt) ? cnt : 0;
                if (c > 0) sb.Append($"{sw.Label}={c} ");
            }
            Plugin.Logger?.LogInfo(sb.ToString().TrimEnd());
        }
    }

    public static int GetCountForFilter(ShopColorFilter filter)
    {
        return _counts.TryGetValue(filter, out int c) ? c : 0;
    }

    public static Il2CppSystem.Collections.Generic.List<ItemDefinition> GetItemsForFilter(FarmData farm, ShopColorFilter filter)
    {
        EnsureRefreshed(farm);

        var result = new Il2CppSystem.Collections.Generic.List<ItemDefinition>();
        for (int i = 0; i < _families.Count; i++)
        {
            var fam = _families[i];
            if (filter == ShopColorFilter.All)
            {
                if (fam.BaseItem != null) result.Add(fam.BaseItem);
            }
            else if (fam.ByColor.TryGetValue(filter, out var variantItem) && variantItem != null)
            {
                result.Add(variantItem);
            }
        }
        return result;
    }

    private static bool IsItemAvailableAndUnlocked(FarmData farm, FarmItemDefinition def)
    {
        if (def == null) return false;
        if (!def.IsEnabled || def.IsSecret) return false;
        if (def.RequiresDLC && !farm.CheckOwnerDLC(def.RequiredDLC)) return false;
        if (def.IsEventItem && !farm.CheckEventItem(def)) return false;
        try
        {
            return farm.IsUnlocked(def) == UnlockState.Unlocked;
        }
        catch
        {
            return false;
        }
    }

    private static List<FarmItemDefinition> CollectFamilyVariants(FarmData farm, FarmItemDefinition baseFarm, ICustomizableItem baseCust)
    {
        var variants = new List<FarmItemDefinition>();
        var seen = new HashSet<int>();

        void AddIfValid(FarmItemDefinition candidate)
        {
            if (candidate == null) return;
            if (!seen.Add(candidate.Hash)) return;
            if (!IsItemAvailableAndUnlocked(farm, candidate)) return;
            variants.Add(candidate);
        }

        AddIfValid(baseFarm);

        try
        {
            int vc = baseCust.VariantCount;
            for (int i = 0; i < vc; i++)
            {
                var vCust = baseCust.GetVariant(i);
                var vFarm = vCust?.TryCast<FarmItemDefinition>();
                AddIfValid(vFarm);
            }
        }
        catch { }

        // Belt-and-suspenders: also check concrete Variants list on CustomizableFarmItemDefinition / TileModDefinition
        try
        {
            var custFarm = baseFarm.TryCast<CustomizableFarmItemDefinition>();
            if (custFarm != null && custFarm.Variants != null)
            {
                for (int i = 0; i < custFarm.Variants.Count; i++)
                {
                    AddIfValid(custFarm.Variants[i]);
                }
            }
            else
            {
                var tileMod = baseFarm.TryCast<TileModDefinition>();
                if (tileMod != null && tileMod.Variants != null)
                {
                    for (int i = 0; i < tileMod.Variants.Count; i++)
                    {
                        AddIfValid(tileMod.Variants[i]);
                    }
                }
            }
        }
        catch { }

        return variants;
    }

    private static ShopColorFilter ClassifyVariantColor(FarmItemDefinition def)
    {
        if (def == null) return ShopColorFilter.All;

        // 1. Direct IColorVariant RGB color (TileModDefinition, etc.)
        try
        {
            var colorVar = def.TryCast<IColorVariant>();
            if (colorVar != null && colorVar.HasVariantColor)
            {
                var byRgb = ClassifyRgbColor(colorVar.VariantColor);
                if (byRgb != ShopColorFilter.All) return byRgb;
            }
        }
        catch { }

        // 2. Specific variant label / sprite id / id suffix matching (PT-BR + EN)
        var cust = def.TryCast<ICustomizableItem>();
        if (cust != null)
        {
            try
            {
                var byVariantName = MatchColorKeywords(cust.VariantName);
                if (byVariantName != ShopColorFilter.All) return byVariantName;
            }
            catch { }
        }

        try
        {
            var custFarm = def.TryCast<CustomizableFarmItemDefinition>();
            if (custFarm != null)
            {
                var bySprite = MatchColorKeywords(custFarm.VariantSpriteId);
                if (bySprite != ShopColorFilter.All) return bySprite;
            }
            else
            {
                var tm = def.TryCast<TileModDefinition>();
                if (tm != null)
                {
                    var bySprite = MatchColorKeywords(tm.VariantSpriteId);
                    if (bySprite != ShopColorFilter.All) return bySprite;
                }
            }
        }
        catch { }

        // Check ID suffix (e.g. DecorationBench_Blue -> "Blue") before full ID so base item names don't shadow variants
        string id = def.Id ?? string.Empty;
        int underIdx = id.LastIndexOf('_');
        if (underIdx >= 0 && underIdx + 1 < id.Length)
        {
            var bySuffix = MatchColorKeywords(id.Substring(underIdx + 1));
            if (bySuffix != ShopColorFilter.All) return bySuffix;
        }

        var byFullId = MatchColorKeywords(id);
        if (byFullId != ShopColorFilter.All) return byFullId;

        try
        {
            var byName = MatchColorKeywords(def.Name);
            if (byName != ShopColorFilter.All) return byName;
        }
        catch { }

        // 3. Fallback: HueShiftValue (if item uses HueShift with a meaningful hue offset)
        if (cust != null)
        {
            try
            {
                if (cust.UseHueShift)
                {
                    Vector3 hsv = cust.HueShiftValue;
                    if (hsv.sqrMagnitude > 0.0001f)
                    {
                        float h = ((hsv.x % 1f) + 1f) % 1f;
                        // FT2 HueShiftValue.x can be in [0..1] or degrees [0..360]
                        if (Mathf.Abs(hsv.x) > 1.05f) h = (((hsv.x / 360f) % 1f) + 1f) % 1f;
                        float s = hsv.y <= 0f ? 0.8f : Mathf.Clamp01(hsv.y);
                        float v = hsv.z <= 0f ? 0.8f : Mathf.Clamp01(hsv.z);
                        return ClassifyHsv(h, s, v);
                    }
                }
            }
            catch { }
        }

        return ShopColorFilter.All;
    }

    private static ShopColorFilter ClassifyRgbColor(Color c)
    {
        Color.RGBToHSV(c, out float h, out float s, out float v);
        return ClassifyHsv(h, s, v);
    }

    private static ShopColorFilter ClassifyHsv(float h, float s, float v)
    {
        // Achromatic colors (Black / Gray / White)
        if (v < 0.17f) return ShopColorFilter.Black;
        if (s < 0.16f)
        {
            if (v > 0.82f) return ShopColorFilter.White;
            if (v < 0.28f) return ShopColorFilter.Black;
            return ShopColorFilter.Gray;
        }

        float deg = h * 360f;

        // Brown is low-value / desaturated orange-red-yellow
        if (deg >= 12f && deg < 48f && v < 0.56f) return ShopColorFilter.Brown;
        if (deg >= 16f && deg < 44f && s < 0.55f && v < 0.72f) return ShopColorFilter.Brown;

        // Chromatic hue buckets
        if (deg < 14f || deg >= 342f)
        {
            // Light desaturated red is Pink
            if (s < 0.55f && v > 0.75f) return ShopColorFilter.Pink;
            return ShopColorFilter.Red;
        }
        if (deg < 44f) return ShopColorFilter.Orange;
        if (deg < 72f) return ShopColorFilter.Yellow;
        if (deg < 162f) return ShopColorFilter.Green;
        if (deg < 200f) return ShopColorFilter.Cyan;
        if (deg < 252f) return ShopColorFilter.Blue;
        if (deg < 296f) return ShopColorFilter.Purple;
        return ShopColorFilter.Pink;
    }

    private static ShopColorFilter MatchColorKeywords(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return ShopColorFilter.All;

        string s = NormalizeToken(raw);
        if (string.IsNullOrEmpty(s)) return ShopColorFilter.All;

        // Order matters slightly for compound names (e.g. "light blue" -> Blue, "rose" -> Pink, "turquoise" -> Cyan)
        if (HasAny(s, "ciano", "cyan", "turques", "turquoise", "aqua", "teal", "petroleo")) return ShopColorFilter.Cyan;
        if (HasAny(s, "rosa", "pink", "magent", "fucs", "fuchsia", "salmao", "salmon", "coral", "pastelpink")) return ShopColorFilter.Pink;
        if (HasAny(s, "roxo", "roxa", "purple", "violet", "lilas", "lilac", "lavand", "lavender", "ameixa", "plum", "indigo", "magenta")) return ShopColorFilter.Purple;
        if (HasAny(s, "vermelh", "red", "crimson", "scarlet", "rubi", "ruby", "vinho", "burgundy", "maroon", "bordo", "carmim")) return ShopColorFilter.Red;
        if (HasAny(s, "laranj", "orange", "ambar", "amber", "pesseg", "peach", "tangerin", "abobor")) return ShopColorFilter.Orange;
        if (HasAny(s, "amarel", "yellow", "dourad", "gold", "golden", "ouro", "limao", "mostard", "mustard", "ocre")) return ShopColorFilter.Yellow;
        if (HasAny(s, "verde", "green", "esmerald", "emerald", "menta", "mint", "lime", "lima", "oliv", "olive", "jade", "musgo")) return ShopColorFilter.Green;
        if (HasAny(s, "azul", "blue", "marinho", "navy", "celeste", "sky", "cobalto", "cobalt", "safir", "sapphire")) return ShopColorFilter.Blue;
        if (HasAny(s, "marrom", "brown", "castanh", "chocolat", "madeir", "wood", "carvalh", "oak", "bege", "beige", "creme", "cream", "tan", "caramel", "bronze", "cobre", "copper", "terracot", "nogueir", "walnut")) return ShopColorFilter.Brown;
        if (HasAny(s, "branc", "white", "neve", "snow", "marfim", "ivory", "perola", "pearl")) return ShopColorFilter.White;
        if (HasAny(s, "cinz", "gray", "grey", "prat", "silver", "chumbo", "grafite", "stone", "pedra")) return ShopColorFilter.Gray;
        if (HasAny(s, "pret", "negr", "black", "ebano", "ebony", "obsidian", "escuro", "dark", "carvao", "charcoal")) return ShopColorFilter.Black;

        return ShopColorFilter.All;
    }

    private static bool HasAny(string normalized, params string[] keywords)
    {
        for (int i = 0; i < keywords.Length; i++)
        {
            if (normalized.IndexOf(keywords[i], StringComparison.Ordinal) >= 0) return true;
        }
        return false;
    }

    private static string NormalizeToken(string input)
    {
        string formD = input.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        for (int i = 0; i < formD.Length; i++)
        {
            char ch = formD[i];
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }
        return sb.ToString();
    }
}
