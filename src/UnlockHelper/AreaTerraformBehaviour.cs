using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using Logic;
using Logic.Farm;
using UnityEngine;

namespace UnlockHelper;

public enum TerraformPreviewStyle
{
    Raise,
    Lower,
    Side
}

public sealed class TerraformEvaluation
{
    public int Width { get; set; }
    public int Height { get; set; }
    public TerraformModes Mode { get; set; }
    public bool IsRaise { get; set; }
    public SlopeType Slope { get; set; }
    public int ValidCount { get; set; }
    public int BlockedCount { get; set; }
    public HashSet<int> ValidTileHashes { get; } = new();
}

/// <summary>
/// Rectangular Area Terraforming (Point A -> Point B) inside Farm Together 2's native Terraform mode.
/// - 1st Left Click: marks Corner A and shows a live color-coded 3D preview (Green=Raise, Orange=Lower, Purple=Side, Red=Blocked).
/// - Z (native): flips Raise/Lower live while selecting.
/// - 2nd Left Click: applies +1/-1 elevation (using height-ordered multi-pass settlement) or slope/wall style change across the entire rectangle.
/// - 1st ESC / CancelTerraform: cancels only the Point A->B selection, keeping the Terraform tool equipped; 2nd ESC exits Terraform mode.
/// </summary>
public class AreaTerraformBehaviour : MonoBehaviour
{
    public AreaTerraformBehaviour(IntPtr ptr) : base(ptr) { }

    internal static AreaTerraformBehaviour Instance { get; private set; }
    internal static bool IsSelecting => Instance != null && Instance._selecting;
    internal static bool ShouldBlockPause => IsSelecting || (Instance != null && Time.unscaledTime < Instance._blockCancelUntil);
    internal static TerraformEvaluation LastEval => Instance?._lastEval;

    private bool _selecting;
    private FarmTileId _cornerA;
    private FarmTileId _lastTileId;
    private bool _hasLastState;
    private bool _lastRaise;
    private TerraformModes _lastMode;
    private SlopeType _lastSlope;
    private TerraformEvaluation _lastEval;

    private float _blockCancelUntil;
    private float _nextClickAllowedTime;

    private readonly BlueprintPreviewRenderer _renderer = new();
    private LocalPlayer _cachedPlayer;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        _renderer.DestroyAll();
        if (Instance == this) Instance = null;
    }

    internal static bool IsToolActiveForPlayer(LocalPlayer player)
    {
        if (Plugin.EnableAreaTerraform != null && !Plugin.EnableAreaTerraform.Value) return false;
        if (MultiplayerSyncQueue.IsGuestOnline) return false;
        if (player == null || FarmData.CurrentFarm == null) return false;
        if (!player.IsInFarm || player.IsBusy) return false;
        return player.TerraformItem != null;
    }

    internal static bool ShouldInterceptClick(LocalPlayer player, bool isAutoTractor)
    {
        if (isAutoTractor) return false;
        if (MultiplayerSyncQueue.IsGuestOnline) return false;
        if (!IsToolActiveForPlayer(player)) return false;
        if (ModMenuBehaviour.IsOpen || BlueprintLibraryUI.IsOpen || EventUnlockerUI.IsOpen) return false;
        if (BlueprintBehaviour.IsActiveMode || AreaRecycleBehaviour.IsActive) return false;
        if (OverlayBehaviour.IsMouseInsideOverlay()) return false;
        return true;
    }

    internal static void OnPrimaryClick(LocalPlayer player)
    {
        Instance?.HandlePrimaryClick(player);
    }

    internal static bool TryConsumeCancel()
    {
        if (Instance == null) return false;

        if (Instance._selecting)
        {
            Instance._blockCancelUntil = Time.unscaledTime + 0.25f;
            Instance.CancelSelectionInternal();
            BlueprintBehaviour.ShowExternalBanner("Seleção de terreno cancelada", 1.8f);
            return true;
        }

        if (Time.unscaledTime < Instance._blockCancelUntil)
        {
            return true;
        }

        return false;
    }

    internal static void CancelFromExternal()
    {
        if (Instance != null && Instance._selecting)
        {
            Instance.CancelSelectionInternal();
        }
    }

    internal static (int width, int height) GetSelectionDimensions()
    {
        if (Instance == null || !Instance._selecting) return (1, 1);
        var player = Instance.GetLocalPlayer();
        var cur = player != null ? player.CurrentTileId : Instance._cornerA;

        int sw = Math.Min(AreaBlueprint.MaxSelectionSpan, Math.Abs(cur._TileX - Instance._cornerA._TileX) + 1);
        int sh = Math.Min(AreaBlueprint.MaxSelectionSpan, Math.Abs(cur._TileY - Instance._cornerA._TileY) + 1);
        return (sw, sh);
    }

    internal static string GetNativeModeBannerText()
    {
        if (Instance == null || !Instance._selecting) return null;

        var (sw, sh) = GetSelectionDimensions();
        var eval = Instance._lastEval;
        if (eval == null)
        {
            return $"Terreno em Área — {sw}x{sh}";
        }

        string actionName = eval.Mode == TerraformModes.Side
            ? "Estilo de Borda em Área"
            : (eval.IsRaise ? "Elevar Terreno em Área" : "Rebaixar Terreno em Área");

        return $"{actionName} — {sw}x{sh} ({eval.ValidCount} válidos)";
    }

    private void Update()
    {
        if (Plugin.EnableAreaTerraform != null && !Plugin.EnableAreaTerraform.Value)
        {
            if (_selecting) CancelSelectionInternal();
            return;
        }

        var farm = FarmData.CurrentFarm;
        if (farm == null)
        {
            if (_selecting) CancelSelectionInternal();
            _cachedPlayer = null;
            return;
        }

        var player = GetLocalPlayer();
        if (player == null || !player.IsInFarm || player.TerraformItem == null)
        {
            if (_selecting) CancelSelectionInternal();
            return;
        }

        if (!_selecting) return;

        if (player.IsBusy || ModMenuBehaviour.IsOpen || BlueprintLibraryUI.IsOpen || EventUnlockerUI.IsOpen)
        {
            return;
        }

        var cur = player.CurrentTileId;
        bool raise = player.TerraformRaise;
        var mode = player.TerraformMode;
        var slope = player.TerraformSlope;

        bool changed = !_hasLastState ||
                       cur._TileX != _lastTileId._TileX ||
                       cur._TileY != _lastTileId._TileY ||
                       raise != _lastRaise ||
                       mode != _lastMode ||
                       slope != _lastSlope;

        if (changed)
        {
            _hasLastState = true;
            _lastTileId = cur;
            _lastRaise = raise;
            _lastMode = mode;
            _lastSlope = slope;

            RefreshPreview(farm, player, cur);
        }
    }

    [HideFromIl2Cpp]
    private void HandlePrimaryClick(LocalPlayer player)
    {
        if (Time.unscaledTime < _nextClickAllowedTime) return;
        _nextClickAllowedTime = Time.unscaledTime + 0.14f;

        var farm = FarmData.CurrentFarm;
        if (farm == null || player == null || player.TerraformItem == null) return;

        if (!_selecting)
        {
            if (!MultiplayerSyncQueue.CanUseBulkTools(out string blockedMsg))
            {
                BlueprintBehaviour.ShowExternalBanner(blockedMsg, 2.5f);
                return;
            }

            BlueprintBehaviour.CancelFromExternal();
            AreaRecycleBehaviour.CancelFromExternal();

            _cornerA = player.CurrentTileId;
            _selecting = true;
            _hasLastState = true;
            _lastTileId = _cornerA;
            _lastRaise = player.TerraformRaise;
            _lastMode = player.TerraformMode;
            _lastSlope = player.TerraformSlope;

            RefreshPreview(farm, player, _cornerA);
        }
        else
        {
            var cornerA = _cornerA;
            var cornerB = player.CurrentTileId;
            var mode = player.TerraformMode;
            bool raise = player.TerraformRaise;
            var slope = player.TerraformSlope;

            CancelSelectionInternal();

            if (!MultiplayerSyncQueue.CanUseBulkTools(out string blockedMsg))
            {
                BlueprintBehaviour.ShowExternalBanner(blockedMsg, 2.5f);
                return;
            }

            StartTerraformAreaJob(farm, player, cornerA, cornerB, mode, raise, slope);
        }
    }

    [HideFromIl2Cpp]
    private void RefreshPreview(FarmData farm, LocalPlayer player, FarmTileId cornerB)
    {
        try
        {
            _lastEval = EvaluateArea(farm, player, _cornerA, cornerB);
            TerraformPreviewStyle style = _lastEval.Mode == TerraformModes.Side
                ? TerraformPreviewStyle.Side
                : (_lastEval.IsRaise ? TerraformPreviewStyle.Raise : TerraformPreviewStyle.Lower);

            _renderer.RenderTerraformSelection(farm, _cornerA, cornerB, style, _lastEval.ValidTileHashes);
            BlueprintHudBridge.RequestHudRefresh();
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"AreaTerraform preview erro: {ex.Message}");
        }
    }

    [HideFromIl2Cpp]
    private static TerraformEvaluation EvaluateArea(FarmData farm, LocalPlayer player, FarmTileId cornerA, FarmTileId cornerB)
    {
        GetClampedBounds(cornerA, cornerB, out int minX, out int maxX, out int minY, out int maxY);

        var mode = player.TerraformMode;
        bool raise = player.TerraformRaise;
        bool lower = !raise;
        var slope = player.TerraformSlope;

        var eval = new TerraformEvaluation
        {
            Width = maxX - minX + 1,
            Height = maxY - minY + 1,
            Mode = mode,
            IsRaise = raise,
            Slope = slope
        };

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                var id = new FarmTileId((short)x, (short)y);
                var tile = AreaBlueprint.SafeGetTile(farm, id);
                if (tile == null)
                {
                    eval.BlockedCount++;
                    continue;
                }

                bool canDo = false;
                try
                {
                    if (mode == TerraformModes.Side)
                    {
                        canDo = farm.CanChangeSlopeType(player, id, slope, out _);
                    }
                    else
                    {
                        canDo = farm.CanTerraformTile(player, id, slope, lower, out _, out _);
                    }
                }
                catch
                {
                    canDo = false;
                }

                if (canDo)
                {
                    eval.ValidCount++;
                    eval.ValidTileHashes.Add(id.EncodeToInt);
                }
                else
                {
                    eval.BlockedCount++;
                }
            }
        }

        return eval;
    }

    [HideFromIl2Cpp]
    private static void StartTerraformAreaJob(
        FarmData farm,
        LocalPlayer player,
        FarmTileId cornerA,
        FarmTileId cornerB,
        TerraformModes mode,
        bool raise,
        SlopeType slope)
    {
        GetClampedBounds(cornerA, cornerB, out int minX, out int maxX, out int minY, out int maxY);

        string verb = mode == TerraformModes.Side
            ? "Bordas alteradas"
            : (raise ? "Elevados" : "Rebaixados");

        if (mode == TerraformModes.Side)
        {
            var tiles = new List<FarmTileId>();
            for (int x = minX; x <= maxX; x++)
            {
                for (int y = minY; y <= maxY; y++)
                {
                    var id = new FarmTileId((short)x, (short)y);
                    if (AreaBlueprint.SafeGetTile(farm, id) != null)
                    {
                        tiles.Add(id);
                    }
                }
            }

            int total = tiles.Count;
            int cursor = 0;

            var sideJob = new MultiplayerSyncQueue.SyncJob
            {
                Label = "Alterando bordas",
                TotalUnits = total,
                Step = () =>
                {
                    if (cursor >= tiles.Count) return (false, 0, 0, 0, false);

                    var id = tiles[cursor++];
                    bool ok = MultiplayerSyncQueue.ExecuteAndSyncChangeSlope(farm, player, id, slope, out bool sentRpc);
                    bool hasMore = cursor < tiles.Count;
                    return (hasMore, 1, ok ? 1 : 0, ok ? 0 : 1, sentRpc);
                },
                OnFinished = (applied, blocked, cancelled) =>
                {
                    Plugin.Logger?.LogInfo($"AreaTerraform (Side/{slope}): {applied}/{total} tiles alterados (online={MultiplayerSyncQueue.IsOnline}).");
                    ShowTerraformResultBanner(verb, applied, blocked, cancelled);
                }
            };

            MultiplayerSyncQueue.StartJob(sideJob);
            return;
        }

        // Height mode (Raise/Lower): up to 4 height-ordered passes (paced cleanly when online)
        bool lower = !raise;
        var pending = new List<(FarmTileId id, sbyte height)>();

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                var id = new FarmTileId((short)x, (short)y);
                var tile = AreaBlueprint.SafeGetTile(farm, id);
                if (tile != null)
                {
                    pending.Add((id, tile.Height));
                }
            }
        }

        int totalTiles = pending.Count;
        int pass = 0;
        int passCursor = 0;
        int passApplied = 0;
        bool passPrepared = false;
        var nextPending = new List<(FarmTileId id, sbyte height)>(pending.Count);

        var heightJob = new MultiplayerSyncQueue.SyncJob
        {
            Label = raise ? "Elevando terreno" : "Rebaixando terreno",
            TotalUnits = totalTiles,
            Step = () =>
            {
                if (pending.Count == 0 || pass >= 4)
                {
                    return (false, 0, 0, 0, false);
                }

                if (!passPrepared)
                {
                    for (int i = 0; i < pending.Count; i++)
                    {
                        var t = AreaBlueprint.SafeGetTile(farm, pending[i].id);
                        if (t != null) pending[i] = (pending[i].id, t.Height);
                    }

                    if (raise) pending.Sort((a, b) => a.height.CompareTo(b.height));
                    else pending.Sort((a, b) => b.height.CompareTo(a.height));

                    passCursor = 0;
                    passApplied = 0;
                    nextPending.Clear();
                    passPrepared = true;
                }

                var item = pending[passCursor++];
                bool ok = MultiplayerSyncQueue.ExecuteAndSyncTerraform(farm, player, item.id, slope, lower, out bool sentRpc);

                if (ok)
                {
                    passApplied++;
                }
                else
                {
                    nextPending.Add(item);
                }

                bool hasMore = true;
                if (passCursor >= pending.Count)
                {
                    pass++;
                    passPrepared = false;
                    if (passApplied == 0 || nextPending.Count == 0 || pass >= 4)
                    {
                        hasMore = false;
                    }
                    else
                    {
                        pending.Clear();
                        pending.AddRange(nextPending);
                    }
                }

                return (hasMore, ok ? 1 : 0, ok ? 1 : 0, 0, sentRpc);
            },
            OnFinished = (applied, _, cancelled) =>
            {
                int blocked = Math.Max(0, totalTiles - applied);
                Plugin.Logger?.LogInfo($"AreaTerraform (Height/{(raise ? "Raise" : "Lower")}/{slope}): {applied}/{totalTiles} tiles alterados (online={MultiplayerSyncQueue.IsOnline}).");
                ShowTerraformResultBanner(verb, applied, blocked, cancelled);
            }
        };

        MultiplayerSyncQueue.StartJob(heightJob);
    }

    [HideFromIl2Cpp]
    private static void ShowTerraformResultBanner(string verb, int applied, int blocked, bool cancelled)
    {
        if (cancelled)
        {
            BlueprintBehaviour.ShowExternalBanner($"Terreno em área cancelado ({applied} tiles aplicados)", 2.4f);
        }
        else if (applied > 0)
        {
            string msg = blocked > 0
                ? $"✓ {verb}: {applied} tiles ({blocked} bloqueados)"
                : $"✓ {verb}: {applied} tiles!";
            BlueprintBehaviour.ShowExternalBanner(msg, 2.4f);
        }
        else
        {
            BlueprintBehaviour.ShowExternalBanner("Nenhum tile pôde ser alterado nesta área", 2.4f);
        }
    }

    [HideFromIl2Cpp]
    private static void GetClampedBounds(FarmTileId a, FarmTileId b, out int minX, out int maxX, out int minY, out int maxY)
    {
        minX = Math.Min(a._TileX, b._TileX);
        maxX = Math.Max(a._TileX, b._TileX);
        minY = Math.Min(a._TileY, b._TileY);
        maxY = Math.Max(a._TileY, b._TileY);

        if (maxX - minX + 1 > AreaBlueprint.MaxSelectionSpan) maxX = minX + AreaBlueprint.MaxSelectionSpan - 1;
        if (maxY - minY + 1 > AreaBlueprint.MaxSelectionSpan) maxY = minY + AreaBlueprint.MaxSelectionSpan - 1;
    }

    [HideFromIl2Cpp]
    private void CancelSelectionInternal()
    {
        _selecting = false;
        _hasLastState = false;
        _lastEval = null;
        _renderer.Clear();
        BlueprintHudBridge.RequestHudRefresh();
    }

    [HideFromIl2Cpp]
    private LocalPlayer GetLocalPlayer()
    {
        if (_cachedPlayer != null) return _cachedPlayer;
        try { _cachedPlayer = UnityEngine.Object.FindObjectOfType<LocalPlayer>(); }
        catch { }
        return _cachedPlayer;
    }
}
