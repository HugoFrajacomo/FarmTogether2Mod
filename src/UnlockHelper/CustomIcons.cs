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
    private static Sprite _questZeroAlertSprite;

    public static Sprite UnlocksTabSprite => _unlocksTabSprite ??= LoadEmbeddedSprite("tab_unlocks.png");
    public static Sprite ColorsTabSprite => _colorsTabSprite ??= LoadEmbeddedSprite("tab_colors.png");
    public static Sprite QuestZeroAlertSprite => _questZeroAlertSprite ??= LoadEmbeddedSprite("quest_zero_alert.png");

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
