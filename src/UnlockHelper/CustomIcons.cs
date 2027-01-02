using System;
using System.IO;
using System.Reflection;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace UnlockHelper;

public static class CustomIcons
{
    private static Sprite _unlocksTabSprite;
    private static Sprite _colorsTabSprite;
    private static Sprite _dlcTabSprite;
    private static Sprite _questZeroAlertSprite;
    private static Sprite _actionCopySprite;
    private static Sprite _actionPasteSprite;
    private static Sprite _actionPresetsSprite;
    private static Sprite _actionRecycleSprite;
    private static Sprite _actionTerraformSprite;

    public static Sprite UnlocksTabSprite => _unlocksTabSprite ??= LoadEmbeddedSprite("tab_unlocks.png");
    public static Sprite ColorsTabSprite => _colorsTabSprite ??= LoadEmbeddedSprite("tab_colors.png");
    public static Sprite DlcTabSprite => _dlcTabSprite ??= LoadEmbeddedSprite("tab_dlcs.png");
    public static Sprite QuestZeroAlertSprite => _questZeroAlertSprite ??= LoadEmbeddedSprite("quest_zero_alert.png");
    public static Sprite ActionCopySprite => _actionCopySprite ??= LoadEmbeddedSprite("action_copy.png");
    public static Sprite ActionPasteSprite => _actionPasteSprite ??= LoadEmbeddedSprite("action_paste.png");
    public static Sprite ActionPresetsSprite => _actionPresetsSprite ??= LoadEmbeddedSprite("action_presets.png");
    public static Sprite ActionRecycleSprite => _actionRecycleSprite ??= LoadEmbeddedSprite("action_recycle.png");
    public static Sprite ActionTerraformSprite => _actionTerraformSprite ??= LoadEmbeddedSprite("action_terraform.png");

    private static Sprite LoadEmbeddedSprite(string fileName)
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            string resourceName = null;
            foreach (var name in asm.GetManifestResourceNames())
            {
                if (name.EndsWith(fileName, StringComparison.OrdinalIgnoreCase))
                {
                    resourceName = name;
                    break;
                }
            }

            if (resourceName == null)
            {
                Plugin.Logger?.LogWarning($"Ícone embutido não encontrado: {fileName}");
                return null;
            }

            using var stream = asm.GetManifestResourceStream(resourceName);
            if (stream == null) return null;

            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            byte[] rawBytes = ms.ToArray();

            var il2cppBytes = new Il2CppStructArray<byte>(rawBytes);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;

            if (!ImageConversion.LoadImage(tex, il2cppBytes, false))
            {
                UnityEngine.Object.Destroy(tex);
                return null;
            }

            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            var sprite = Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                100f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"Erro ao carregar ícone embutido '{fileName}': {ex.Message}");
            return null;
        }
    }
}
