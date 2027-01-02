using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using Logic.Farm;
using Milkstone;
using Milkstone.Game;
using UnityEngine;

namespace UnlockHelper;

public class BlueprintLibraryUI : MonoBehaviour
{
    private const int VK_F10 = 0x79;
    private const int VK_ESCAPE = 0x1B;
    private const int ItemsPerPage = 7;

#if !STEAMDECK
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);
#endif

    private static bool IsKeyDown(int vk) =>
#if STEAMDECK
        WinKeyState.IsDown(vk);
#else
        (GetAsyncKeyState(vk) & 0x8000) != 0;
#endif

    public BlueprintLibraryUI(IntPtr ptr) : base(ptr) { }

    internal static BlueprintLibraryUI Instance { get; private set; }
    internal static bool IsOpen => Instance != null && Instance._visible;
    internal static bool ShouldBlockPause => IsOpen || (Instance != null && Time.unscaledTime < Instance._blockPauseUntil);

    private bool _visible;
    private int _page;
    private int _selectedRowOnPage;
    private float _blockPauseUntil;
    private float _openInputCooldownUntil;
    private bool _acquiredBusy;
    private LocalPlayer _busyPlayer;
    private readonly List<BlueprintPresetSummary> _presets = new();

    private bool _f10WasDown;
    private bool _escWasDown;
    private bool _guiErrorLogged;
    private Il2CppSystem.Action<bool> _activeDeleteCallback;

    private bool _stylesReady;
    private Texture2D _texWoodOuter;
    private Texture2D _texWoodInner;
    private Texture2D _texHeader;
    private Texture2D _texCard;
    private Texture2D _texCardSelected;
    private Texture2D _texCardSelectedBorder;
    private Texture2D _texBtnLoad;
    private Texture2D _texBtnLoadHover;
    private Texture2D _texBtnDel;
    private Texture2D _texBtnNeutral;

    private GUIStyle _boxOuter;
    private GUIStyle _boxInner;
    private GUIStyle _boxHeader;
    private GUIStyle _boxCard;
    private GUIStyle _boxCardSelected;
    private GUIStyle _boxCardSelectedBorder;
    private GUIStyle _styleTitle;
    private GUIStyle _styleName;
    private GUIStyle _styleMeta;
    private GUIStyle _styleEmpty;
    private GUIStyle _styleBtnLoad;
    private GUIStyle _styleBtnDel;
    private GUIStyle _styleBtnNeutral;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (Plugin.EnableBlueprintPresets != null && !Plugin.EnableBlueprintPresets.Value)
        {
            if (_visible) CloseInternal();
            _f10WasDown = _escWasDown = false;
            return;
        }

        if (FarmData.CurrentFarm == null)
        {
            if (_visible) CloseInternal();
            return;
        }

        if (!Application.isFocused)
        {
            _f10WasDown = _escWasDown = false;
            return;
        }

        bool f10 = IsKeyDown(VK_F10);
        bool esc = IsKeyDown(VK_ESCAPE);

        var player = FindLocalPlayer();
        bool busy = player == null || !player.IsInFarm || player.IsBusy || ModMenuBehaviour.IsOpen || EventUnlockerUI.IsOpen;
        bool padToggle = (_visible || !busy) && GamepadHelper.ConsumeChordPress(XboxBtn.LS, XboxBtn.RB, 0.30f);

        if ((f10 && !_f10WasDown && (_visible || !busy)) || padToggle)
        {
            if (_visible) CloseInternal();
            else OpenInternal(player);
        }
        else if (_visible)
        {
            if (esc && !_escWasDown)
            {
                CloseInternal();
            }
            else if (Time.unscaledTime >= _openInputCooldownUntil)
            {
                HandleGamepadLibraryInput();
            }
        }

        _f10WasDown = f10;
        _escWasDown = esc;
    }

    internal static void Close()
    {
        Instance?.CloseInternal();
    }

    internal static void PromptSaveCurrentBlueprint(AreaBlueprint bp)
    {
        if (bp == null) return;
        if (Plugin.EnableBlueprintPresets != null && !Plugin.EnableBlueprintPresets.Value) return;

        string defaultName = !string.IsNullOrWhiteSpace(bp.PresetName)
            ? bp.PresetName
            : $"Area {bp.Width}x{bp.Height}";

        try
        {
            var pm = PanelManager.Instance;
            if (pm != null)
            {
                var capturedBp = bp;
                var cb = DelegateSupport.ConvertDelegate<PlatformInterface.TextInputResult>(
                    new Action<bool, PlayerIndex, string>((isValid, _, text) =>
                    {
                        if (!isValid || string.IsNullOrWhiteSpace(text)) return;
                        try
                        {
                            BlueprintLibrary.SavePreset(text, capturedBp);
                            BlueprintBehaviour.ShowExternalBanner($"✓ Preset salvo: \"{text.Trim()}\"!", 2.5f);
                            Instance?.ReloadList();
                        }
                        catch (Exception ex)
                        {
                            Plugin.Logger?.LogWarning($"Erro ao salvar preset: {ex.Message}");
                        }
                    }));

                pm.ShowTextInput(
                    "Salvar Preset",
                    $"Digite um nome para esta área ({bp.Width}×{bp.Height} • {bp.TotalItemCount} itens):",
                    defaultName,
                    PlatformInterface.TextInputFlags.DefaultText,
                    cb,
                    32u);
                return;
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"ShowTextInput falhou, salvando com nome padrão: {ex.Message}");
        }

        // Fallback if ShowTextInput is unavailable
        BlueprintLibrary.SavePreset(defaultName, bp);
        BlueprintBehaviour.ShowExternalBanner($"✓ Preset salvo: \"{defaultName}\"!", 2.5f);
        Instance?.ReloadList();
    }

    private void LateUpdate()
    {
        if (_visible)
        {
            ApplyCursorVisible(true);
        }
    }

    [HideFromIl2Cpp]
    private void OpenInternal(LocalPlayer player)
    {
        ReloadList();
        _page = 0;
        _selectedRowOnPage = 0;
        _openInputCooldownUntil = Time.unscaledTime + 0.18f;
        _visible = true;

        try
        {
            if (player != null && !player.IsBusy)
            {
                player.Busy(LocalPlayer.BusyStates.Dialog_NoBlur);
                _acquiredBusy = true;
                _busyPlayer = player;
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"BlueprintLibraryUI Busy erro: {ex.Message}");
        }

        ApplyCursorVisible(true);
    }

    [HideFromIl2Cpp]
    private void CloseInternal()
    {
        if (!_visible) return;
        _visible = false;
        _blockPauseUntil = Time.unscaledTime + 0.25f;
        GamepadHelper.SuppressVanillaFor(0.28f);

        ApplyCursorVisible(false);

        if (_acquiredBusy)
        {
            _acquiredBusy = false;
            try
            {
                var p = _busyPlayer ?? FindLocalPlayer();
                if (p != null && p.IsBusy && p.BusyState == LocalPlayer.BusyStates.Dialog_NoBlur)
                {
                    p.Resume();
                }
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogWarning($"BlueprintLibraryUI Resume erro: {ex.Message}");
            }
            _busyPlayer = null;
        }
    }

    [HideFromIl2Cpp]
    private static void ApplyCursorVisible(bool visible)
    {
        try
        {
            var gi = GameInit.Instance;
            if (gi != null)
            {
                gi.ShowCursor = visible;
                if (visible)
                {
                    gi.CursorLockMode = CursorLockMode.None;
                }
            }
        }
        catch { }

        if (visible)
        {
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }
    }

    [HideFromIl2Cpp]
    private void ReloadList()
    {
        _presets.Clear();
        _presets.AddRange(BlueprintLibrary.ListPresets());
        int totalPages = Math.Max(1, (_presets.Count + ItemsPerPage - 1) / ItemsPerPage);
        if (_page >= totalPages) _page = totalPages - 1;
        ClampSelectedRow();
    }

    [HideFromIl2Cpp]
    private void ClampSelectedRow()
    {
        int start = _page * ItemsPerPage;
        int pageCount = Math.Max(0, Math.Min(_presets.Count, start + ItemsPerPage) - start);
        if (pageCount <= 0) _selectedRowOnPage = 0;
        else _selectedRowOnPage = Math.Clamp(_selectedRowOnPage, 0, pageCount - 1);
    }

    [HideFromIl2Cpp]
    private void HandleGamepadLibraryInput()
    {
        int totalPages = Math.Max(1, (_presets.Count + ItemsPerPage - 1) / ItemsPerPage);
        int start = _page * ItemsPerPage;
        int pageCount = Math.Max(0, Math.Min(_presets.Count, start + ItemsPerPage) - start);
        ClampSelectedRow();

        if (GamepadHelper.ConsumeSinglePress(XboxBtn.B, 0.30f))
        {
            CloseInternal();
            return;
        }

        if (totalPages > 1 && GamepadHelper.ConsumeSinglePress(XboxBtn.LB, 0.18f) && _page > 0)
        {
            _page--;
            _selectedRowOnPage = 0;
            return;
        }

        if (totalPages > 1 && GamepadHelper.ConsumeSinglePress(XboxBtn.RB, 0.18f) && _page < totalPages - 1)
        {
            _page++;
            _selectedRowOnPage = 0;
            return;
        }

        if (pageCount > 1)
        {
            if (GamepadHelper.NavUpRepeated)
            {
                _selectedRowOnPage = (_selectedRowOnPage - 1 + pageCount) % pageCount;
                return;
            }
            if (GamepadHelper.NavDownRepeated)
            {
                _selectedRowOnPage = (_selectedRowOnPage + 1) % pageCount;
                return;
            }
        }

        var currentBp = BlueprintBehaviour.ActiveBlueprint;
        if (currentBp != null && GamepadHelper.ConsumeSinglePress(XboxBtn.Y, 0.28f))
        {
            CloseInternal();
            PromptSaveCurrentBlueprint(currentBp);
            return;
        }

        if (GamepadHelper.ConsumeSinglePress(XboxBtn.A, 0.30f))
        {
            if (pageCount > 0)
            {
                var p = _presets[start + _selectedRowOnPage];
                var loaded = BlueprintLibrary.LoadPreset(p.FilePath);
                if (loaded != null)
                {
                    CloseInternal();
                    BlueprintBehaviour.LoadBlueprintIntoPreview(loaded, p.Name);
                }
            }
            else if (currentBp != null)
            {
                CloseInternal();
                PromptSaveCurrentBlueprint(currentBp);
            }
            return;
        }

        if (pageCount > 0 && GamepadHelper.ConsumeSinglePress(XboxBtn.X, 0.28f))
        {
            var p = _presets[start + _selectedRowOnPage];
            ConfirmDeletePreset(p);
        }
    }

    private void OnGUI()
    {
        if (!_visible || FarmData.CurrentFarm == null) return;

        try
        {
            DrawLibraryWindow();
        }
        catch (Exception ex)
        {
            if (!_guiErrorLogged)
            {
                _guiErrorLogged = true;
                Plugin.Logger?.LogError($"BlueprintLibraryUI OnGUI erro: {ex}");
            }
        }
    }

    [HideFromIl2Cpp]
    private void DrawLibraryWindow()
    {
        EnsureStyles();

        int totalPages = Math.Max(1, (_presets.Count + ItemsPerPage - 1) / ItemsPerPage);
        _page = Math.Clamp(_page, 0, totalPages - 1);

#if STEAMDECK
        float w = 560f;
        float h = 470f;
#else
        float w = 500f;
        float h = 440f;
#endif
        float x = (Screen.width - w) * 0.5f;
        float y = (Screen.height - h) * 0.5f;

        // Warm wooden frame matching Farm Together 2's palette
        GUI.Box(new Rect(x - 4f, y - 4f, w + 8f, h + 8f), GUIContent.none, _boxOuter);
        GUI.Box(new Rect(x, y, w, h), GUIContent.none, _boxInner);
        GUI.Box(new Rect(x, y, w, 38f), GUIContent.none, _boxHeader);

        string title = totalPages > 1
            ? $"PRESETS DE BLUEPRINTS ({_page + 1}/{totalPages})"
            : "PRESETS DE BLUEPRINTS";
        GUI.Label(new Rect(x + 12f, y, w - 50f, 38f), GUIContent.Temp(title), _styleTitle);

        if (GUI.Button(new Rect(x + w - 34f, y + 6f, 26f, 26f), GUIContent.Temp("X"), _styleBtnNeutral))
        {
            CloseInternal();
            return;
        }

        // Top action: Save currently copied blueprint if one exists
        bool pad = GamepadHelper.IsGamepad;
        float cy = y + 46f;
        var currentBp = BlueprintBehaviour.ActiveBlueprint;
        if (currentBp != null)
        {
            string savePrefix = pad ? $"{GamepadHelper.GetImguiBadge(XboxBtn.Y)} " : "";
            string saveBtnText = $"{savePrefix}Salvar área copiada atual ({currentBp.Width}×{currentBp.Height} • {currentBp.TotalItemCount} itens)";
            if (GUI.Button(new Rect(x + 12f, cy, w - 24f, 28f), GUIContent.Temp(saveBtnText), _styleBtnLoad))
            {
                CloseInternal();
                PromptSaveCurrentBlueprint(currentBp);
                return;
            }
            cy += 36f;
        }

        if (_presets.Count == 0)
        {
            string emptyHint = pad
                ? $"Nenhum preset salvo ainda.\nCopie uma área com {GamepadHelper.GetImguiBadge(XboxBtn.LS)}+{GamepadHelper.GetImguiBadge(XboxBtn.X)} e aperte {GamepadHelper.GetImguiBadge(XboxBtn.Y)} no Preview para salvar!"
                : "Nenhum preset salvo ainda.\nCopie uma área com F6 e pressione G no Preview para salvar!";
            GUI.Label(new Rect(x + 20f, y + 170f, w - 40f, 54f),
                GUIContent.Temp(emptyHint),
                _styleEmpty);
        }
        else
        {
            int start = _page * ItemsPerPage;
            int end = Math.Min(_presets.Count, start + ItemsPerPage);
            ClampSelectedRow();

            for (int i = start; i < end; i++)
            {
                var p = _presets[i];
                bool isFocused = pad && (i - start) == _selectedRowOnPage;
                Rect row = new Rect(x + 12f, cy, w - 24f, 40f);

                if (isFocused)
                {
                    GUI.Box(new Rect(row.x - 2f, row.y - 2f, row.width + 4f, row.height + 4f), GUIContent.none, _boxCardSelectedBorder);
                    GUI.Box(row, GUIContent.none, _boxCardSelected);
                }
                else
                {
                    GUI.Box(row, GUIContent.none, _boxCard);
                }

                float btnsWidth = pad ? 194f : 164f;
                GUI.Label(new Rect(row.x + 10f, row.y + 3f, row.width - btnsWidth - 12f, 18f),
                    GUIContent.Temp(p.Name), _styleName);
                GUI.Label(new Rect(row.x + 10f, row.y + 20f, row.width - btnsWidth - 12f, 16f),
                    GUIContent.Temp($"{p.Width} × {p.Height}  •  {p.ItemCount} itens"), _styleMeta);

                string loadText = (pad && isFocused) ? $"{GamepadHelper.GetImguiBadge(XboxBtn.A)} Carregar" : "Carregar";
                string delText = (pad && isFocused) ? $"{GamepadHelper.GetImguiBadge(XboxBtn.X)} Excluir" : "Excluir";
                float loadW = pad ? 98f : 82f;
                float delW = pad ? 82f : 64f;

                if (GUI.Button(new Rect(row.x + row.width - (loadW + delW + 14f), row.y + 7f, loadW, 26f), GUIContent.Temp(loadText), _styleBtnLoad))
                {
                    var loaded = BlueprintLibrary.LoadPreset(p.FilePath);
                    if (loaded != null)
                    {
                        CloseInternal();
                        BlueprintBehaviour.LoadBlueprintIntoPreview(loaded, p.Name);
                        return;
                    }
                }

                if (GUI.Button(new Rect(row.x + row.width - (delW + 8f), row.y + 7f, delW, 26f), GUIContent.Temp(delText), _styleBtnDel))
                {
                    ConfirmDeletePreset(p);
                    return;
                }

                cy += 44f;
            }
        }

        // Bottom pagination + close row
        float navY = y + h - 38f;
        if (totalPages > 1)
        {
            string prevText = pad ? $"{GamepadHelper.GetImguiBadge(XboxBtn.LB)} ◀ Ant." : "◀ Anterior";
            string nextText = pad ? $"Próx. ▶ {GamepadHelper.GetImguiBadge(XboxBtn.RB)}" : "Próxima ▶";
            if (GUI.Button(new Rect(x + 12f, navY, 114f, 26f), GUIContent.Temp(prevText), _styleBtnNeutral) && _page > 0)
            {
                _page--;
                _selectedRowOnPage = 0;
            }
            if (GUI.Button(new Rect(x + w - 126f, navY, 114f, 26f), GUIContent.Temp(nextText), _styleBtnNeutral) && _page < totalPages - 1)
            {
                _page++;
                _selectedRowOnPage = 0;
            }
        }

        string closeText = pad ? $"{GamepadHelper.GetImguiBadge(XboxBtn.B)} Fechar" : "Fechar (ESC)";
        if (GUI.Button(new Rect(x + (w - 136f) * 0.5f, navY, 136f, 26f), GUIContent.Temp(closeText), _styleBtnNeutral))
        {
            CloseInternal();
        }
    }

    [HideFromIl2Cpp]
    private void ConfirmDeletePreset(BlueprintPresetSummary preset)
    {
        if (preset == null) return;

        try
        {
            var pm = PanelManager.Instance;
            if (pm != null)
            {
                CloseInternal();
                var captured = preset;
                _activeDeleteCallback = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<bool>>(new Action<bool>(confirmed =>
                {
                    _activeDeleteCallback = null;
                    if (!confirmed) return;
                    if (BlueprintLibrary.DeletePreset(captured.FilePath))
                    {
                        BlueprintBehaviour.ShowExternalBanner($"Preset excluído: \"{captured.Name}\"", 2.5f);
                        ReloadList();
                    }
                }));

                pm.ShowDialog(
                    "Excluir Preset",
                    $"Deseja realmente excluir o preset \"{preset.Name}\"?",
                    false,
                    _activeDeleteCallback);
                return;
            }
        }
        catch { }

        BlueprintLibrary.DeletePreset(preset.FilePath);
        ReloadList();
    }

    [HideFromIl2Cpp]
    private static LocalPlayer FindLocalPlayer()
    {
        try { return UnityEngine.Object.FindObjectOfType<LocalPlayer>(); }
        catch { return null; }
    }

    [HideFromIl2Cpp]
    private void EnsureStyles()
    {
        if (_stylesReady && _texWoodInner != null) return;

        // Warm Farm Together 2 wood & parchment palette
        _texWoodOuter = MakeTex(new Color(0.38f, 0.21f, 0.10f, 0.98f));
        _texWoodInner = MakeTex(new Color(0.54f, 0.33f, 0.17f, 0.96f));
        _texHeader = MakeTex(new Color(0.42f, 0.24f, 0.12f, 0.98f));
        _texCard = MakeTex(new Color(0.95f, 0.89f, 0.74f, 0.97f));
        _texCardSelected = MakeTex(new Color(1.00f, 0.96f, 0.84f, 1.00f));
        _texCardSelectedBorder = MakeTex(new Color(1.00f, 0.84f, 0.24f, 1.00f));
        _texBtnLoad = MakeTex(new Color(0.20f, 0.56f, 0.28f, 0.98f));
        _texBtnLoadHover = MakeTex(new Color(0.26f, 0.66f, 0.34f, 1.0f));
        _texBtnDel = MakeTex(new Color(0.72f, 0.22f, 0.18f, 0.96f));
        _texBtnNeutral = MakeTex(new Color(0.44f, 0.26f, 0.13f, 0.98f));

        _boxOuter = MakeBox(_texWoodOuter);
        _boxInner = MakeBox(_texWoodInner);
        _boxHeader = MakeBox(_texHeader);
        _boxCard = MakeBox(_texCard);
        _boxCardSelected = MakeBox(_texCardSelected);
        _boxCardSelectedBorder = MakeBox(_texCardSelectedBorder);

        _styleTitle = new GUIStyle(GUI.skin.label)
        {
#if STEAMDECK
            fontSize = 16,
#else
            fontSize = 14,
#endif
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        _styleTitle.normal.textColor = new Color(1.0f, 0.95f, 0.84f);

        _styleName = new GUIStyle(GUI.skin.label)
        {
#if STEAMDECK
            fontSize = 15,
#else
            fontSize = 13,
#endif
            fontStyle = FontStyle.Bold,
            clipping = TextClipping.Clip
        };
        _styleName.normal.textColor = new Color(0.18f, 0.11f, 0.06f);

        _styleMeta = new GUIStyle(GUI.skin.label)
        {
#if STEAMDECK
            fontSize = 13,
#else
            fontSize = 11,
#endif
            clipping = TextClipping.Clip
        };
        _styleMeta.normal.textColor = new Color(0.38f, 0.25f, 0.14f);

        _styleEmpty = new GUIStyle(GUI.skin.label)
        {
#if STEAMDECK
            fontSize = 15,
#else
            fontSize = 13,
#endif
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true,
            richText = true
        };
        _styleEmpty.normal.textColor = new Color(0.98f, 0.92f, 0.80f);

        _styleBtnLoad = MakeButtonStyle(_texBtnLoad, _texBtnLoadHover, Color.white);
        _styleBtnDel = MakeButtonStyle(_texBtnDel, _texBtnDel, Color.white);
        _styleBtnNeutral = MakeButtonStyle(_texBtnNeutral, _texWoodOuter, new Color(1.0f, 0.95f, 0.84f));

        _stylesReady = true;
    }

    [HideFromIl2Cpp]
    private static GUIStyle MakeButtonStyle(Texture2D normal, Texture2D hover, Color textColor)
    {
        var s = new GUIStyle(GUI.skin.button)
        {
#if STEAMDECK
            fontSize = 13,
#else
            fontSize = 11,
#endif
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            padding = new RectOffset(4, 4, 2, 2),
            richText = true
        };
        s.normal.background = normal;
        s.hover.background = hover;
        s.active.background = hover;
        s.normal.textColor = textColor;
        s.hover.textColor = textColor;
        return s;
    }

    [HideFromIl2Cpp]
    private static GUIStyle MakeBox(Texture2D tex)
    {
        var s = new GUIStyle
        {
            padding = new RectOffset(0, 0, 0, 0),
            margin = new RectOffset(0, 0, 0, 0),
            border = new RectOffset(0, 0, 0, 0)
        };
        s.normal.background = tex;
        return s;
    }

    [HideFromIl2Cpp]
    private static Texture2D MakeTex(Color color)
    {
        var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        tex.hideFlags = HideFlags.HideAndDontSave;
        tex.SetPixel(0, 0, color);
        tex.Apply();
        return tex;
    }
}
