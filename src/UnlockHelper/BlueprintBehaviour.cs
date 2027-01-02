using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.Attributes;
using Logic;
using Logic.Farm;
using UnityEngine;

namespace UnlockHelper;

public class BlueprintBehaviour : MonoBehaviour
{
    private const int VK_LBUTTON = 0x01;
    private const int VK_F6 = 0x75;
    private const int VK_F7 = 0x76;
    private const int VK_G = 0x47;
    private const int VK_R = 0x52;
    private const int VK_ESCAPE = 0x1B;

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

    public BlueprintBehaviour(IntPtr ptr) : base(ptr) { }

    internal enum BuilderMode
    {
        Idle,
        SelectingCornerB,
        PastePreview
    }

    internal static BlueprintBehaviour Instance { get; private set; }
    public static bool IsInPastePreview { get; private set; }
    internal static bool IsSelectingMode => Instance != null && Instance._mode == BuilderMode.SelectingCornerB;
    internal static bool IsActiveMode => Instance != null && Instance._mode != BuilderMode.Idle;
    internal static bool ShouldBlockPause => IsActiveMode || (Instance != null && Time.unscaledTime < Instance._blockPauseUntil);
    internal static bool HasSavedBlueprint => Instance != null && Instance._blueprint != null;
    internal static AreaBlueprint ActiveBlueprint => Instance?._blueprint;
    internal static PasteEvaluation LastEvaluation => Instance?._lastEval;
    internal static int CurrentRotation => Instance != null ? Instance._rotation : 0;

    private BuilderMode _mode = BuilderMode.Idle;
    private FarmTileId _cornerA;
    private FarmTileId _lastTileId;
    private bool _hasLastTile = false;

    private AreaBlueprint _blueprint;
    private PasteEvaluation _lastEval;
    private int _rotation = 0;

    // Always copy and paste all layers automatically (crops, trees, flowers, animals, ponds, roads, buildings, sprinklers, fences, floors, plowed soil)
    private static readonly PasteOptions DefaultPasteOptions = new()
    {
        IncludeTileMods = true,
        IncludeFences = true,
        IncludeFloors = true,
        IncludeEmptyPlow = true
    };

    private readonly BlueprintPreviewRenderer _renderer = new();
    private LocalPlayer _cachedPlayer;

    private int _lastPreviewBpVersion = -1;
    private int _lastPreviewRotation = -1;
    private float _nextEvalTime = 0f;
    private float _pasteReadyTime = 0f;
    private float _blockPauseUntil = 0f;
    private bool _previewErrorLogged = false;

    private string _bannerConfirmMessage;
    private float _bannerConfirmExpireTime;
    private bool _hadBannerActive;

    private bool _lmbWasDown;
    private bool _f6WasDown;
    private bool _f7WasDown;
    private bool _gWasDown;
    private bool _rWasDown;
    private bool _escWasDown;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        _renderer.DestroyAll();
        if (Instance == this) Instance = null;
    }

    internal static (int width, int height) GetSelectionDimensions()
    {
        if (Instance == null) return (1, 1);
        var player = Instance.GetLocalPlayer();
        if (player == null) return (1, 1);

        var cur = player.CurrentTileId;
        int sw = Math.Min(AreaBlueprint.MaxSelectionSpan, Math.Abs(cur._TileX - Instance._cornerA._TileX) + 1);
        int sh = Math.Min(AreaBlueprint.MaxSelectionSpan, Math.Abs(cur._TileY - Instance._cornerA._TileY) + 1);
        return (sw, sh);
    }

    internal static string GetExternalBannerText()
    {
        if (Instance == null) return null;
        if (!string.IsNullOrEmpty(Instance._bannerConfirmMessage) &&
            Time.unscaledTime < Instance._bannerConfirmExpireTime)
        {
            return Instance._bannerConfirmMessage;
        }
        return null;
    }

    internal static void ShowExternalBanner(string msg, float durationSeconds)
    {
        Instance?.ShowNativeBanner(msg, durationSeconds);
    }

    internal static void CancelFromExternal()
    {
        if (Instance != null && Instance._mode != BuilderMode.Idle)
        {
            Instance.CancelMode();
        }
    }

    internal static void LoadBlueprintIntoPreview(AreaBlueprint bp, string presetName)
    {
        if (Instance == null || bp == null) return;
        if (Plugin.EnableAreaCopyPaste != null && !Plugin.EnableAreaCopyPaste.Value)
        {
            Instance.ShowNativeBanner("Ative 'Copiar e Colar Área' no menu Mods para usar presets", 3.0f);
            return;
        }

        AreaRecycleBehaviour.CancelFromExternal();
        AreaTerraformBehaviour.CancelFromExternal();
        Instance._blueprint = bp;
        Instance._rotation = 0;
        Instance._mode = BuilderMode.PastePreview;
        Instance._pasteReadyTime = Time.unscaledTime + 0.35f;
        Instance.ForcePreviewRefresh();
        Instance.ShowNativeBanner($"✓ Preset carregado: \"{presetName}\" ({bp.Width}×{bp.Height})!", 2.5f);
    }

    internal static string GetNativeModeBannerText()
    {
        if (Instance == null) return null;

        // Temporary confirmation banner (save / paste / warning) takes priority for ~2.5s
        if (!string.IsNullOrEmpty(Instance._bannerConfirmMessage) &&
            Time.unscaledTime < Instance._bannerConfirmExpireTime)
        {
            return Instance._bannerConfirmMessage;
        }

        if (Instance._mode == BuilderMode.SelectingCornerB)
        {
            var (sw, sh) = GetSelectionDimensions();
            return $"Modo Copiar Área — {sw} × {sh} ({sw * sh} tiles)";
        }

        if (Instance._mode == BuilderMode.PastePreview && Instance._blueprint != null)
        {
            var (rw, rh) = Instance._blueprint.GetRotatedSize(Instance._rotation);
            return $"Modo Colar Área — {rw} × {rh} • Rot. {Instance._rotation * 90}°";
        }

        return null;
    }

    private void Update()
    {
        if (Plugin.EnableAreaCopyPaste != null && !Plugin.EnableAreaCopyPaste.Value)
        {
            if (_mode != BuilderMode.Idle)
            {
                CancelMode();
                BlueprintHudBridge.RequestHudRefresh();
            }
            IsInPastePreview = false;
            _lmbWasDown = _f6WasDown = _f7WasDown = _gWasDown = _rWasDown = _escWasDown = false;

            // Keep temporary confirmation banner timer alive for BlueprintLibraryUI / AreaRecycleBehaviour
            bool extBannerNow = !string.IsNullOrEmpty(_bannerConfirmMessage) && Time.unscaledTime < _bannerConfirmExpireTime;
            if (_hadBannerActive && !extBannerNow)
            {
                _hadBannerActive = false;
                BlueprintHudBridge.RequestHudRefresh();
            }
            else if (extBannerNow)
            {
                _hadBannerActive = true;
            }
            return;
        }

        var farm = FarmData.CurrentFarm;
        if (farm == null)
        {
            if (_mode != BuilderMode.Idle)
            {
                CancelMode();
            }
            IsInPastePreview = false;
            _cachedPlayer = null;
            return;
        }

        var player = GetLocalPlayer();
        if (player == null || !player.IsInFarm)
        {
            if (_mode != BuilderMode.Idle)
            {
                _renderer.Clear();
            }
            IsInPastePreview = false;
            return;
        }

        IsInPastePreview = (_mode == BuilderMode.PastePreview && !player.IsBusy);

        _renderer.TickFlash();

        // Refresh native top banner once a temporary confirmation expires
        bool bannerActiveNow = !string.IsNullOrEmpty(_bannerConfirmMessage) && Time.unscaledTime < _bannerConfirmExpireTime;
        if (_hadBannerActive && !bannerActiveNow)
        {
            _hadBannerActive = false;
            BlueprintHudBridge.RequestHudRefresh();
        }
        else if (bannerActiveNow)
        {
            _hadBannerActive = true;
        }

        HandleInput(farm, player);

        var currentTileId = player.CurrentTileId;
        bool tileMoved = !_hasLastTile ||
                         currentTileId._TileX != _lastTileId._TileX ||
                         currentTileId._TileY != _lastTileId._TileY;

        if (_mode == BuilderMode.SelectingCornerB)
        {
            if (tileMoved)
            {
                _lastTileId = currentTileId;
                _hasLastTile = true;
                _renderer.RenderSelection(farm, _cornerA, currentTileId);
                BlueprintHudBridge.RequestHudRefresh();
            }
        }
        else if (_mode == BuilderMode.PastePreview && _blueprint != null)
        {
            bool needsRefresh = tileMoved ||
                                _lastPreviewBpVersion != _blueprint.Version ||
                                _lastPreviewRotation != _rotation ||
                                Time.unscaledTime >= _nextEvalTime;

            if (needsRefresh)
            {
                _lastTileId = currentTileId;
                _hasLastTile = true;
                _lastPreviewBpVersion = _blueprint.Version;
                _lastPreviewRotation = _rotation;
                _nextEvalTime = Time.unscaledTime + 0.6f;

                try
                {
                    _lastEval = _blueprint.Evaluate(farm, player, currentTileId, _rotation, DefaultPasteOptions);
                    _renderer.RenderPastePreview(farm, _blueprint, _lastEval, currentTileId, _rotation, DefaultPasteOptions);
                    BlueprintHudBridge.RequestHudRefresh();
                }
                catch (Exception ex)
                {
                    if (!_previewErrorLogged)
                    {
                        _previewErrorLogged = true;
                        Plugin.Logger?.LogWarning($"Erro ao atualizar preview: {ex}");
                    }
                }
            }
        }
    }

    [HideFromIl2Cpp]
    private void HandleInput(FarmData farm, LocalPlayer player)
    {
        if (!Application.isFocused)
        {
            _lmbWasDown = _f6WasDown = _f7WasDown = _gWasDown = _rWasDown = _escWasDown = false;
            return;
        }

        bool lmb = IsKeyDown(VK_LBUTTON);
        bool f6 = IsKeyDown(VK_F6);
        bool f7 = IsKeyDown(VK_F7);
        bool g = IsKeyDown(VK_G);
        bool r = IsKeyDown(VK_R);
        bool esc = IsKeyDown(VK_ESCAPE);

        bool canAct = !player.IsBusy && !ModMenuBehaviour.IsOpen && !BlueprintLibraryUI.IsOpen && !EventUnlockerUI.IsOpen;

        bool padCopyChord = canAct && GamepadHelper.ConsumeChordPress(XboxBtn.LS, XboxBtn.X);
        bool padPasteChord = canAct && GamepadHelper.ConsumeChordPress(XboxBtn.LS, XboxBtn.Y);

        bool padConfirmSelection = canAct && _mode == BuilderMode.SelectingCornerB &&
                                   Time.unscaledTime >= _pasteReadyTime &&
                                   GamepadHelper.ConsumeSinglePress(XboxBtn.A, 0.28f);

        bool padPasteClick = canAct && _mode == BuilderMode.PastePreview &&
                             _blueprint != null &&
                             Time.unscaledTime >= _pasteReadyTime &&
                             GamepadHelper.ConsumeSinglePress(XboxBtn.A, 0.25f);

        bool padRotate = canAct && _mode == BuilderMode.PastePreview &&
                         GamepadHelper.ConsumeSinglePress(XboxBtn.X, 0.20f);

        bool padSavePreset = canAct && _mode == BuilderMode.PastePreview &&
                             _blueprint != null &&
                             (Plugin.EnableBlueprintPresets == null || Plugin.EnableBlueprintPresets.Value) &&
                             GamepadHelper.ConsumeSinglePress(XboxBtn.Y, 0.28f);

        bool padCancel = canAct && _mode != BuilderMode.Idle &&
                         GamepadHelper.ConsumeSinglePress(XboxBtn.B, 0.28f);

        if ((canAct && f6 && !_f6WasDown) || padCopyChord || padConfirmSelection)
        {
            AreaRecycleBehaviour.CancelFromExternal();
            AreaTerraformBehaviour.CancelFromExternal();
            OnPressF6(farm, player);
        }
        else if ((canAct && f7 && !_f7WasDown) || padPasteChord)
        {
            AreaRecycleBehaviour.CancelFromExternal();
            AreaTerraformBehaviour.CancelFromExternal();
            OnPressF7(farm, player);
        }
        else if (((canAct && g && !_gWasDown) || padSavePreset) &&
                 _mode == BuilderMode.PastePreview &&
                 _blueprint != null &&
                 (Plugin.EnableBlueprintPresets == null || Plugin.EnableBlueprintPresets.Value))
        {
            BlueprintLibraryUI.PromptSaveCurrentBlueprint(_blueprint);
        }
        else if (((canAct && r && !_rWasDown) || padRotate) && _mode == BuilderMode.PastePreview)
        {
            _rotation = (_rotation + 1) % 4;
            ForcePreviewRefresh();
            BlueprintHudBridge.RequestHudRefresh();
        }
        else if (((canAct && esc && !_escWasDown) || padCancel) && _mode != BuilderMode.Idle)
        {
            _blockPauseUntil = Time.unscaledTime + 0.25f;
            CancelMode();
            ShowNativeBanner("Modo Copiar/Colar fechado", 2.0f);
        }
        else if (padPasteClick ||
                 (canAct &&
                  lmb &&
                  !_lmbWasDown &&
                  _mode == BuilderMode.PastePreview &&
                  _blueprint != null &&
                  Time.unscaledTime >= _pasteReadyTime &&
                  !OverlayBehaviour.IsMouseInsideOverlay()))
        {
            ExecutePasteNow(farm, player);
        }

        _lmbWasDown = lmb;
        _f6WasDown = f6;
        _f7WasDown = f7;
        _gWasDown = g;
        _rWasDown = r;
        _escWasDown = esc;
    }

    [HideFromIl2Cpp]
    private void OnPressF6(FarmData farm, LocalPlayer player)
    {
        if (MultiplayerSyncQueue.IsGuestOnline)
        {
            ShowNativeBanner("Ferramentas em área só funcionam offline ou como Host da fazenda", 2.8f);
            return;
        }

        if (_mode == BuilderMode.SelectingCornerB)
        {
            var cornerB = player.CurrentTileId;
            var captured = AreaBlueprint.Capture(farm, _cornerA, cornerB);
            if (captured == null || (captured.TotalItemCount == 0 && !HasAnyFloorOrPlow(captured)))
            {
                CancelMode();
                ShowNativeBanner("Área vazia — nenhum item para copiar", 2.5f);
                return;
            }

            _renderer.TriggerSavedFlash(farm, _cornerA, cornerB);
            _blueprint = captured;
            _rotation = 0;
            _mode = BuilderMode.PastePreview;
            _pasteReadyTime = Time.unscaledTime + 0.30f;
            ForcePreviewRefresh();
            ShowNativeBanner($"✓ Área salva ({captured.Width}×{captured.Height} • {captured.TotalItemCount} itens)!", 2.5f);
        }
        else
        {
            _cornerA = player.CurrentTileId;
            _mode = BuilderMode.SelectingCornerB;
            _pasteReadyTime = Time.unscaledTime + 0.20f;
            _lastTileId = _cornerA;
            _hasLastTile = true;
            _bannerConfirmMessage = null;
            _bannerConfirmExpireTime = 0f;
            _renderer.RenderSelection(farm, _cornerA, _cornerA);
            BlueprintHudBridge.RequestHudRefresh();
        }
    }

    [HideFromIl2Cpp]
    private void OnPressF7(FarmData farm, LocalPlayer player)
    {
        if (MultiplayerSyncQueue.IsGuestOnline)
        {
            ShowNativeBanner("Ferramentas em área só funcionam offline ou como Host da fazenda", 2.8f);
            return;
        }

        if (_mode == BuilderMode.PastePreview && _blueprint != null)
        {
            ExecutePasteNow(farm, player);
        }
        else if (_mode == BuilderMode.Idle && _blueprint != null)
        {
            _mode = BuilderMode.PastePreview;
            _pasteReadyTime = Time.unscaledTime + 0.30f;
            ForcePreviewRefresh();
            BlueprintHudBridge.RequestHudRefresh();
        }
        else
        {
            ShowNativeBanner(
                GamepadHelper.IsGamepad
                    ? "Nenhuma área copiada — use LS + X para copiar"
                    : "Nenhuma área copiada — aperte F6 para copiar",
                2.5f);
        }
    }

    [HideFromIl2Cpp]
    private void ExecutePasteNow(FarmData farm, LocalPlayer player)
    {
        if (_blueprint == null || farm == null || player == null) return;

        if (!MultiplayerSyncQueue.CanUseBulkTools(out string blockedMsg))
        {
            ShowNativeBanner(blockedMsg, 2.8f);
            return;
        }

        _pasteReadyTime = Time.unscaledTime + 0.30f;
        _blueprint.ExecutePasteAsync(farm, player, player.CurrentTileId, _rotation, DefaultPasteOptions, (placed, skipped, cancelled) =>
        {
            ForcePreviewRefresh();

            if (cancelled)
            {
                ShowNativeBanner($"Colagem cancelada ({placed} itens aplicados)", 2.5f);
            }
            else if (placed > 0)
            {
                ShowNativeBanner(skipped > 0
                    ? $"✓ Colado: {placed} itens ({skipped} ignorados)"
                    : $"✓ Colado com sucesso: {placed} itens!", 2.5f);
            }
            else
            {
                ShowNativeBanner($"Nenhum item colado ({skipped} bloqueados)", 2.5f);
            }
        });
    }

    internal static void CancelFromPauseKey()
    {
        if (Instance != null && Instance._mode != BuilderMode.Idle)
        {
            Instance._blockPauseUntil = Time.unscaledTime + 0.25f;
            Instance.CancelMode();
            Instance.ShowNativeBanner("Modo Copiar/Colar fechado", 2.0f);
        }
    }

    [HideFromIl2Cpp]
    private void CancelMode()
    {
        _mode = BuilderMode.Idle;
        IsInPastePreview = false;
        _hasLastTile = false;
        _renderer.Clear();
        BlueprintHudBridge.RequestHudRefresh();
    }

    [HideFromIl2Cpp]
    private void ForcePreviewRefresh()
    {
        _hasLastTile = false;
        _lastPreviewBpVersion = -1;
        _nextEvalTime = 0f;
    }

    [HideFromIl2Cpp]
    private void ShowNativeBanner(string msg, float durationSeconds)
    {
        _bannerConfirmMessage = msg;
        _bannerConfirmExpireTime = Time.unscaledTime + durationSeconds;
        _hadBannerActive = true;
        BlueprintHudBridge.RequestHudRefresh();
    }

    [HideFromIl2Cpp]
    private static bool HasAnyFloorOrPlow(AreaBlueprint bp)
    {
        for (int i = 0; i < bp.Tiles.Count; i++)
        {
            if (bp.Tiles[i].IsEmptyPlowed || bp.Tiles[i].FloorType != FarmFloorType.Grass) return true;
        }
        return false;
    }

    [HideFromIl2Cpp]
    private LocalPlayer GetLocalPlayer()
    {
        if (_cachedPlayer != null) return _cachedPlayer;
        try
        {
            _cachedPlayer = UnityEngine.Object.FindObjectOfType<LocalPlayer>();
        }
        catch { }
        return _cachedPlayer;
    }
}
