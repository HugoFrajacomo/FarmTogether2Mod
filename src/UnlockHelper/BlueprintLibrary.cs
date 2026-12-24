using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using BepInEx;

namespace UnlockHelper;

public sealed class PresetTileDto
{
    public int Dx { get; set; }
    public int Dy { get; set; }
    public string ContentId { get; set; }
    public int ContentCategory { get; set; }
    public string TileModId { get; set; }
    public int FloorType { get; set; }
    public bool IsEmptyPlowed { get; set; }
}

public sealed class PresetBuildingDto
{
    public string ItemId { get; set; }
    public int Rotation { get; set; }
    public List<int> FootprintX { get; set; } = new();
    public List<int> FootprintY { get; set; } = new();
}

public sealed class PresetFenceDto
{
    public int Dx { get; set; }
    public int Dy { get; set; }
    public int Border { get; set; }
    public bool Flip { get; set; }
    public string ItemId { get; set; }
}

public sealed class BlueprintPresetData
{
    public string Name { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public string SavedAtUtc { get; set; }
    public List<PresetTileDto> Tiles { get; set; } = new();
    public List<PresetBuildingDto> Buildings { get; set; } = new();
    public List<PresetFenceDto> Fences { get; set; } = new();

    public int ItemSummaryCount()
    {
        int c = Buildings.Count + Fences.Count;
        for (int i = 0; i < Tiles.Count; i++)
        {
            if (!string.IsNullOrEmpty(Tiles[i].ContentId)) c++;
            if (!string.IsNullOrEmpty(Tiles[i].TileModId)) c++;
        }
        return c;
    }
}

public sealed class BlueprintPresetSummary
{
    public string FilePath { get; set; }
    public string Name { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int ItemCount { get; set; }
}

public static class BlueprintLibrary
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true
    };

    public static string PresetsDirectory
    {
        get
        {
            string dir = Path.Combine(Paths.ConfigPath, "UnlockHelper", "Blueprints");
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            return dir;
        }
    }

    public static bool HasAnyPreset()
    {
        try
        {
            string dir = Path.Combine(Paths.ConfigPath, "UnlockHelper", "Blueprints");
            if (!Directory.Exists(dir)) return false;
            return Directory.GetFiles(dir, "*.json").Length > 0;
        }
        catch
        {
            return false;
        }
    }

    public static List<BlueprintPresetSummary> ListPresets()
    {
        var result = new List<BlueprintPresetSummary>();
        try
        {
            string dir = PresetsDirectory;
            var files = Directory.GetFiles(dir, "*.json");
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    string json = File.ReadAllText(files[i]);
                    var data = JsonSerializer.Deserialize<BlueprintPresetData>(json, JsonOpts);
                    if (data == null) continue;

                    result.Add(new BlueprintPresetSummary
                    {
                        FilePath = files[i],
                        Name = string.IsNullOrWhiteSpace(data.Name) ? Path.GetFileNameWithoutExtension(files[i]) : data.Name,
                        Width = data.Width,
                        Height = data.Height,
                        ItemCount = data.ItemSummaryCount()
                    });
                }
                catch (Exception ex)
                {
                    Plugin.Logger?.LogWarning($"Ignorando preset corrompido '{files[i]}': {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"Erro ao listar presets: {ex.Message}");
        }

        return result;
    }

    public static string SavePreset(string name, AreaBlueprint bp)
    {
        if (bp == null) return null;

        string cleanName = string.IsNullOrWhiteSpace(name) ? $"Area {bp.Width}x{bp.Height}" : name.Trim();
        string safeFile = SanitizeFileName(cleanName);
        string path = Path.Combine(PresetsDirectory, safeFile + ".json");

        var data = bp.ToPresetData(cleanName);
        string json = JsonSerializer.Serialize(data, JsonOpts);
        File.WriteAllText(path, json);
        bp.PresetName = cleanName;
        Plugin.Logger?.LogInfo($"Preset salvo: '{cleanName}' -> {path}");
        return path;
    }

    public static AreaBlueprint LoadPreset(string filePath)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return null;

        try
        {
            string json = File.ReadAllText(filePath);
            var data = JsonSerializer.Deserialize<BlueprintPresetData>(json, JsonOpts);
            return AreaBlueprint.FromPresetData(data);
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"Erro ao carregar preset '{filePath}': {ex.Message}");
            return null;
        }
    }

    public static bool DeletePreset(string filePath)
    {
        if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return false;

        try
        {
            File.Delete(filePath);
            Plugin.Logger?.LogInfo($"Preset excluído: {filePath}");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"Erro ao excluir preset '{filePath}': {ex.Message}");
            return false;
        }
    }

    private static string SanitizeFileName(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = raw.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(invalid, chars[i]) >= 0)
            {
                chars[i] = '_';
            }
        }
        string s = new string(chars).Trim().TrimEnd('.');
        return string.IsNullOrWhiteSpace(s) ? "preset" : s;
    }
}
