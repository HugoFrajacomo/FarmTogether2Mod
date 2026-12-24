using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using Logic;
using Logic.Definition;
using Logic.Farm;
using Logic.Farm.Buildings;
using Logic.Farm.Contents;
using UnityEngine;

namespace UnlockHelper;

public sealed class RecycleEvaluation
{
    public int Width { get; set; }
    public int Height { get; set; }
    public int RecyclableItemCount { get; set; }
    public int EmptyPlowCount { get; set; }
    public int SkippedProtectedCount { get; set; }
    public long TotalCoins { get; set; }
    public long TotalBills { get; set; }
    public long TotalMedals { get; set; }

    public HashSet<int> RecyclableTileHashes { get; } = new();
    public List<(FarmTileId tileId, Border border, FenceDefinition def)> Fences { get; } = new();
    public List<FarmTileId> TileModTiles { get; } = new();
    public List<(uint buildingId, FarmTileId sampleTileId)> Buildings { get; } = new();
    public List<FarmTileId> ContentTiles { get; } = new();
    public List<FarmTileId> EmptyPlowTiles { get; } = new();

    public int TotalActions => RecyclableItemCount + EmptyPlowCount;
}

/// <summary>
/// Rectangular Area Recycle tool (F4):
/// 1st F4: marks Corner A and displays a red dashed selection preview with live item count & legitimate refund.
/// 2nd F4: opens native Farm Together 2 Yes/No confirmation dialog before recycling the selected rectangle.
/// Safely skips Houses, Mines, InternalBuildings, RoadShapes, and any partially-selected multi-tile buildings.
/// </summary>
public class AreaRecycleBehaviour : MonoBehaviour
{
    private const int VK_F4 = 0x73;
    private const int VK_ESCAPE = 0x1B;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    public AreaRecycleBehaviour(IntPtr ptr) : base(ptr) { }

    private enum RecycleMode
    {
        Idle,
        SelectingCornerB,
        ConfirmingDialog
    }

    internal static AreaRecycleBehaviour Instance { get; private set; }
    internal static bool IsActive => Instance != null && Instance._mode != RecycleMode.Idle;
    internal static bool IsSelecting => Instance != null && Instance._mode == RecycleMode.SelectingCornerB;
    internal static bool ShouldBlockPause => IsActive || (Instance != null && Time.unscaledTime < Instance._blockPauseUntil);
    internal static RecycleEvaluation LastEval => Instance?._lastEval;

    private RecycleMode _mode = RecycleMode.Idle;
    private FarmTileId _cornerA;
    private FarmTileId _cornerB;
    private FarmTileId _lastTileId;
    private bool _hasLastTile;
    private RecycleEvaluation _lastEval;

    private readonly BlueprintPreviewRenderer _renderer = new();
    private LocalPlayer _cachedPlayer;

    private bool _f4WasDown;
    private bool _escWasDown;
    private float _blockPauseUntil;
    private Il2CppSystem.Action<bool> _activeDialogCallback;

    private bool _pendingExecuteRecycle;
    private FarmData _pendingFarm;
    private LocalPlayer _pendingPlayer;
    private RecycleEvaluation _pendingEval;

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
        var b = Instance._mode == RecycleMode.ConfirmingDialog
            ? Instance._cornerB
            : (Instance.GetLocalPlayer()?.CurrentTileId ?? Instance._cornerA);

        int sw = Math.Min(AreaBlueprint.MaxSelectionSpan, Math.Abs(b._TileX - Instance._cornerA._TileX) + 1);
        int sh = Math.Min(AreaBlueprint.MaxSelectionSpan, Math.Abs(b._TileY - Instance._cornerA._TileY) + 1);
        return (sw, sh);
    }

    internal static string GetNativeModeBannerText()
    {
        if (Instance == null || Instance._mode == RecycleMode.Idle) return null;

        var (sw, sh) = GetSelectionDimensions();
        int items = Instance._lastEval?.RecyclableItemCount ?? 0;
        return Instance._mode == RecycleMode.ConfirmingDialog
            ? $"Confirmar Reciclagem — {sw} × {sh} ({items} itens)"
            : $"Modo Reciclar Área — {sw} × {sh} ({items} itens)";
    }

    internal static void CancelFromPauseKey()
    {
        if (Instance != null && Instance._mode != RecycleMode.Idle)
        {
            Instance._blockPauseUntil = Time.unscaledTime + 0.25f;
            Instance.CancelMode();
            BlueprintBehaviour.ShowExternalBanner("Modo Reciclar Área cancelado", 2.0f);
        }
    }

    internal static void CancelFromExternal()
    {
        if (Instance != null && Instance._mode != RecycleMode.Idle)
        {
            Instance.CancelMode();
        }
    }

    private void Update()
    {
        if (Plugin.EnableAreaRecycle != null && !Plugin.EnableAreaRecycle.Value)
        {
            if (_mode != RecycleMode.Idle) CancelMode();
            _f4WasDown = _escWasDown = false;
            return;
        }

        var farm = FarmData.CurrentFarm;
        if (farm == null)
        {
            if (_mode != RecycleMode.Idle) CancelMode();
            _cachedPlayer = null;
            return;
        }

        var player = GetLocalPlayer();
        if (player == null || !player.IsInFarm)
        {
            if (_mode != RecycleMode.Idle) _renderer.Clear();
            return;
        }

        if (_pendingExecuteRecycle)
        {
            _pendingExecuteRecycle = false;
            var pFarm = _pendingFarm;
            var pPlayer = _pendingPlayer;
            var pEval = _pendingEval;
            _pendingFarm = null;
            _pendingPlayer = null;
            _pendingEval = null;

            int count = ExecuteRecycle(pFarm, pPlayer, pEval);
            CancelMode();
            BlueprintBehaviour.ShowExternalBanner(
                count > 0
                    ? $"✓ Reciclados: {count} itens!"
                    : "Nenhum item pôde ser reciclado",
                3.0f);
            return;
        }

        HandleInput(farm, player);

        if (_mode == RecycleMode.SelectingCornerB)
        {
            var cur = player.CurrentTileId;
            if (!_hasLastTile || cur._TileX != _lastTileId._TileX || cur._TileY != _lastTileId._TileY)
            {
                _lastTileId = cur;
                _cornerB = cur;
                _hasLastTile = true;
                _lastEval = EvaluateRecycle(farm, _cornerA, cur);
                _renderer.RenderRecycleSelection(farm, _cornerA, cur, _lastEval.RecyclableTileHashes);
                BlueprintHudBridge.RequestHudRefresh();
            }
        }
    }

    [HideFromIl2Cpp]
    private void HandleInput(FarmData farm, LocalPlayer player)
    {
        if (!Application.isFocused)
        {
            _f4WasDown = _escWasDown = false;
            return;
        }

        bool f4 = (GetAsyncKeyState(VK_F4) & 0x8000) != 0;
        bool esc = (GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0;

        bool canAct = !player.IsBusy && !ModMenuBehaviour.IsOpen && !BlueprintLibraryUI.IsOpen;

        if (canAct && f4 && !_f4WasDown)
        {
            if (_mode == RecycleMode.Idle)
            {
                BlueprintBehaviour.CancelFromExternal();
                AreaTerraformBehaviour.CancelFromExternal();
                _cornerA = player.CurrentTileId;
                _cornerB = _cornerA;
                _lastTileId = _cornerA;
                _hasLastTile = true;
                _mode = RecycleMode.SelectingCornerB;
                _lastEval = EvaluateRecycle(farm, _cornerA, _cornerA);
                _renderer.RenderRecycleSelection(farm, _cornerA, _cornerA, _lastEval.RecyclableTileHashes);
                BlueprintHudBridge.RequestHudRefresh();
            }
            else if (_mode == RecycleMode.SelectingCornerB)
            {
                _cornerB = player.CurrentTileId;
                _lastEval = EvaluateRecycle(farm, _cornerA, _cornerB);
                _renderer.RenderRecycleSelection(farm, _cornerA, _cornerB, _lastEval.RecyclableTileHashes);
                BlueprintHudBridge.RequestHudRefresh();

                if (_lastEval.TotalActions == 0)
                {
                    CancelMode();
                    BlueprintBehaviour.ShowExternalBanner("Nenhum item reciclável nesta área", 2.5f);
                }
                else
                {
                    OpenRecycleConfirmDialog(farm, player, _lastEval);
                }
            }
        }
        else if (canAct && esc && !_escWasDown && _mode == RecycleMode.SelectingCornerB)
        {
            _blockPauseUntil = Time.unscaledTime + 0.25f;
            CancelMode();
            BlueprintBehaviour.ShowExternalBanner("Modo Reciclar Área cancelado", 2.0f);
        }

        _f4WasDown = f4;
        _escWasDown = esc;
    }

    [HideFromIl2Cpp]
    private void OpenRecycleConfirmDialog(FarmData farm, LocalPlayer player, RecycleEvaluation eval)
    {
        _mode = RecycleMode.ConfirmingDialog;
        BlueprintHudBridge.RequestHudRefresh();

        string refundText = BlueprintHudBridge.FormatMoneyNative(eval.TotalCoins, eval.TotalBills, eval.TotalMedals);
        string body = eval.RecyclableItemCount > 0
            ? $"Reciclar {eval.RecyclableItemCount} itens na área {eval.Width}x{eval.Height}?\nReembolso normal: {refundText}"
            : $"Limpar {eval.EmptyPlowCount} solos arados vazios na área {eval.Width}x{eval.Height}?";

        if (eval.SkippedProtectedCount > 0)
        {
            body += $"\n({eval.SkippedProtectedCount} estruturas protegidas ou parciais serão preservadas)";
        }

        try
        {
            var pm = PanelManager.Instance;
            if (pm != null)
            {
                var capturedFarm = farm;
                var capturedPlayer = player;
                var capturedEval = eval;

                _activeDialogCallback = DelegateSupport.ConvertDelegate<Il2CppSystem.Action<bool>>(new Action<bool>(confirmed =>
                {
                    _activeDialogCallback = null;
                    Plugin.Logger?.LogInfo($"AreaRecycle dialog callback: confirmed={confirmed}, items={capturedEval.RecyclableItemCount}");
                    if (confirmed)
                    {
                        _pendingFarm = capturedFarm;
                        _pendingPlayer = capturedPlayer;
                        _pendingEval = capturedEval;
                        _pendingExecuteRecycle = true;
                    }
                    else
                    {
                        CancelMode();
                        BlueprintBehaviour.ShowExternalBanner("Reciclagem cancelada", 2.0f);
                    }
                }));

                pm.ShowDialog("Reciclar Área", body, false, _activeDialogCallback);
                return;
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"ShowDialog para Reciclar Área falhou: {ex.Message}");
        }

        CancelMode();
    }

    [HideFromIl2Cpp]
    private static RecycleEvaluation EvaluateRecycle(FarmData farm, FarmTileId cornerA, FarmTileId cornerB)
    {
        int minX = Math.Min(cornerA._TileX, cornerB._TileX);
        int maxX = Math.Max(cornerA._TileX, cornerB._TileX);
        int minY = Math.Min(cornerA._TileY, cornerB._TileY);
        int maxY = Math.Max(cornerA._TileY, cornerB._TileY);

        if (maxX - minX + 1 > AreaBlueprint.MaxSelectionSpan) maxX = minX + AreaBlueprint.MaxSelectionSpan - 1;
        if (maxY - minY + 1 > AreaBlueprint.MaxSelectionSpan) maxY = minY + AreaBlueprint.MaxSelectionSpan - 1;

        var eval = new RecycleEvaluation
        {
            Width = maxX - minX + 1,
            Height = maxY - minY + 1
        };

        var seenBuildingIds = new HashSet<uint>();
        var seenFenceKeys = new HashSet<long>();
        var allBorders = new[] { Border.Top, Border.Right, Border.Bottom, Border.Left };

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                var tileId = new FarmTileId((short)x, (short)y);
                var tile = AreaBlueprint.SafeGetTile(farm, tileId);
                if (tile == null) continue;

                bool tileHasRecyclable = false;

                // 1. Tile Mod (Sprinklers, etc.)
                var mod = tile.TileMod;
                if (mod != null && mod.Definition != null)
                {
                    eval.TileModTiles.Add(tileId);
                    eval.RecyclableItemCount++;
                    AccumulateRefund(farm, mod.Definition, eval);
                    tileHasRecyclable = true;
                }

                // 2. Tile Contents / Buildings
                var contents = tile.Contents;
                if (contents != null)
                {
                    var cat = contents.Category;

                    if (IsProtectedCategory(cat))
                    {
                        eval.SkippedProtectedCount++;
                    }
                    else if (contents.IsBaseBuilding)
                    {
                        var bContents = contents.TryCast<BaseBuildingTileContents>();
                        var building = bContents?.BaseBuilding;
                        if (building != null && building.Definition != null && seenBuildingIds.Add(building.Id))
                        {
                            if (!contents.CanBeRecycled)
                            {
                                eval.SkippedProtectedCount++;
                            }
                            else if (IsBuildingCompletelyInside(building, minX, maxX, minY, maxY, out var footprintIds))
                            {
                                eval.Buildings.Add((building.Id, tileId));
                                eval.RecyclableItemCount++;
                                AccumulateRefund(farm, building.Definition, eval);
                                for (int fi = 0; fi < footprintIds.Count; fi++)
                                {
                                    eval.RecyclableTileHashes.Add(footprintIds[fi].EncodeToInt);
                                }
                                tileHasRecyclable = true;
                            }
                            else
                            {
                                eval.SkippedProtectedCount++;
                            }
                        }
                    }
                    else if (contents.CanBeRecycled && contents.ShopItemDefinition != null)
                    {
                        eval.ContentTiles.Add(tileId);
                        eval.RecyclableItemCount++;
                        AccumulateRefund(farm, contents.ShopItemDefinition, eval);
                        tileHasRecyclable = true;
                    }
                    else
                    {
                        eval.SkippedProtectedCount++;
                    }
                }
                else if (mod == null && tile.TileState == FarmTileState.Plow && tile.CanRecycle())
                {
                    eval.EmptyPlowTiles.Add(tileId);
                    eval.EmptyPlowCount++;
                    tileHasRecyclable = true;
                }

                // 3. Fences on borders of this tile
                for (int bi = 0; bi < allBorders.Length; bi++)
                {
                    Border border = allBorders[bi];
                    var fence = farm.GetFence(tileId, border);
                    if (fence == null || fence.Definition == null) continue;

                    long key = ((long)fence.TileId.EncodeToInt << 4) | (long)fence.Orientation;
                    if (!seenFenceKeys.Add(key)) continue;

                    eval.Fences.Add((tileId, border, fence.Definition));
                    eval.RecyclableItemCount++;
                    AccumulateRefund(farm, fence.Definition, eval);
                    tileHasRecyclable = true;
                }

                if (tileHasRecyclable)
                {
                    eval.RecyclableTileHashes.Add(tileId.EncodeToInt);
                }
            }
        }

        return eval;
    }

    [HideFromIl2Cpp]
    private static int ExecuteRecycle(FarmData farm, LocalPlayer player, RecycleEvaluation eval)
    {
        if (farm == null || player == null || eval == null) return 0;

        int recycled = 0;

        // 1. Fences (recycle directly via FarmFence.Recycle + FarmData.RemoveFence, never via FarmData.Work which targets tile contents)
        int fencesRecycled = 0;
        for (int i = 0; i < eval.Fences.Count; i++)
        {
            var (tileId, border, def) = eval.Fences[i];
            try
            {
                var fence = farm.GetFence(tileId, border);
                if (fence == null) continue;

                var fTileId = fence.TileId;
                var fOrient = fence.Orientation;
                var fChunk = fence.Chunk;

                fence.Recycle(player);

                if (farm.GetFence(fTileId, fOrient) != null)
                {
                    farm.RemoveFence(fence, true);
                }
                if (farm.GetFence(fTileId, fOrient) != null && fChunk != null)
                {
                    fChunk.RemoveFence(fence);
                }

                if (farm.GetFence(fTileId, fOrient) == null)
                {
                    recycled++;
                    fencesRecycled++;
                }
                else
                {
                    Plugin.Logger?.LogWarning($"AreaRecycle fence ainda presente em ({fTileId._TileX},{fTileId._TileY}) orient={fOrient}");
                }
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogWarning($"Recycle fence erro: {ex.Message}");
            }
        }

        // 2. Tile Mods (Sprinklers)
        for (int i = 0; i < eval.TileModTiles.Count; i++)
        {
            var tile = AreaBlueprint.SafeGetTile(farm, eval.TileModTiles[i]);
            if (tile == null || tile.TileMod == null) continue;
            try
            {
                var modDef = tile.TileMod.Definition;
                bool ok = farm.Work(player, true, tile, WorkType.Recycle, WorkFlags.TileModPriority, out var failReason, modDef, 0);
                if (tile.TileMod != null)
                {
                    tile.TileMod.Recycle(player);
                }
                if (tile.TileMod != null)
                {
                    var refund = farm.GetRecycleMoney(modDef);
                    tile.ClearTileMod();
                    farm.EarnMoney(refund, player);
                }
                if (tile.TileMod == null) recycled++;
                else Plugin.Logger?.LogWarning($"AreaRecycle tileMod falhou em ({tile.TileId._TileX},{tile.TileId._TileY}): {failReason}");
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogWarning($"Recycle tileMod erro: {ex.Message}");
            }
        }

        // 3. Buildings & Decorations
        for (int i = 0; i < eval.Buildings.Count; i++)
        {
            var (_, sampleTileId) = eval.Buildings[i];
            var tile = AreaBlueprint.SafeGetTile(farm, sampleTileId);
            if (tile == null || tile.Contents == null) continue;
            try
            {
                var contents = tile.Contents;
                var def = contents.ShopItemDefinition;
                var bContents = contents.TryCast<BaseBuildingTileContents>();
                var baseB = bContents?.BaseBuilding;
                FailedAction failReason = default;

                farm.Work(player, true, tile, WorkType.Recycle, WorkFlags.None, out failReason, def, 0);

                if (tile.Contents != null)
                {
                    contents.Work(player, true, WorkType.Recycle, WorkFlags.None, out failReason, 0, def);
                }

                if (tile.Contents != null && baseB != null)
                {
                    var bldg = baseB.TryCast<Building>();
                    if (bldg != null)
                    {
                        bldg.Work(player, true, WorkType.Recycle, out failReason, 0);
                    }
                    else
                    {
                        var deco = baseB.TryCast<Decoration>();
                        deco?.Work(player, true, WorkType.Recycle, out failReason);
                    }
                }

                if (tile.Contents != null && baseB != null && contents.CanBeRecycled)
                {
                    var refund = farm.GetRecycleMoney(baseB.Definition);
                    if (farm.RemoveBuilding(baseB))
                    {
                        farm.EarnMoney(refund, player);
                    }
                }

                if (tile.Contents == null) recycled++;
                else Plugin.Logger?.LogWarning($"AreaRecycle building falhou em ({sampleTileId._TileX},{sampleTileId._TileY}): {failReason}");
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogWarning($"Recycle building erro: {ex.Message}");
            }
        }

        // 4. Single-tile items (crops, herbs, trees, flowers, animals, ponds, roads)
        var singleTileList = new Il2CppSystem.Collections.Generic.List<FarmTile>(1);
        for (int i = 0; i < eval.ContentTiles.Count; i++)
        {
            var tileId = eval.ContentTiles[i];
            var tile = AreaBlueprint.SafeGetTile(farm, tileId);
            if (tile == null || tile.Contents == null) continue;
            try
            {
                var contents = tile.Contents;
                var def = contents.ShopItemDefinition;
                FailedAction failReason = default;

                farm.Work(player, true, tile, WorkType.Recycle, WorkFlags.None, out failReason, def, 0);

                if (tile.Contents != null)
                {
                    contents.Work(player, true, WorkType.Recycle, WorkFlags.None, out failReason, 0, def);
                }

                if (tile.Contents != null)
                {
                    singleTileList.Clear();
                    singleTileList.Add(tile);
                    player.PerformWork(WorkType.Recycle, def, singleTileList, 0, WorkFlags.None);
                }

                if (tile.Contents == null) recycled++;
                else Plugin.Logger?.LogWarning($"AreaRecycle content falhou em ({tileId._TileX},{tileId._TileY}) [{contents.Category}]: {failReason}");
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogWarning($"Recycle content erro: {ex.Message}");
            }
        }

        // 5. Empty plowed soil cleanup
        for (int i = 0; i < eval.EmptyPlowTiles.Count; i++)
        {
            var tile = AreaBlueprint.SafeGetTile(farm, eval.EmptyPlowTiles[i]);
            if (tile == null || tile.Contents != null || tile.TileMod != null || tile.TileState != FarmTileState.Plow) continue;
            try
            {
                bool ok = farm.Work(player, true, tile, WorkType.Recycle, WorkFlags.None, out _, null, 0);
                if (!ok && tile.TileState == FarmTileState.Plow && tile.CanRecycle())
                {
                    tile.Recycle(player);
                }
            }
            catch { }
        }

        Plugin.Logger?.LogInfo($"AreaRecycle concluído: {recycled} itens reciclados (cercas={fencesRecycled}/{eval.Fences.Count}, mods={eval.TileModTiles.Count}, constr={eval.Buildings.Count}, itens={eval.ContentTiles.Count}).");
        return recycled;
    }

    [HideFromIl2Cpp]
    private static bool IsProtectedCategory(FarmTileContentsType cat)
    {
        return cat == FarmTileContentsType.House ||
               cat == FarmTileContentsType.Mine ||
               cat == FarmTileContentsType.InternalBuilding ||
               cat == FarmTileContentsType.RoadShape;
    }

    [HideFromIl2Cpp]
    private static bool IsBuildingCompletelyInside(
        BaseBuilding building,
        int minX, int maxX, int minY, int maxY,
        out List<FarmTileId> footprintIds)
    {
        footprintIds = new List<FarmTileId>();
        var list = new Il2CppSystem.Collections.Generic.List<FarmTileId>();
        building.GetBuildingTiles(list);

        if (list.Count == 0)
        {
            var bl = building.BottomLeftTile;
            footprintIds.Add(bl);
            return bl._TileX >= minX && bl._TileX <= maxX && bl._TileY >= minY && bl._TileY <= maxY;
        }

        for (int i = 0; i < list.Count; i++)
        {
            var t = list[i];
            if (t._TileX < minX || t._TileX > maxX || t._TileY < minY || t._TileY > maxY)
            {
                return false;
            }
            footprintIds.Add(t);
        }

        return true;
    }

    [HideFromIl2Cpp]
    private static void AccumulateRefund(FarmData farm, ShopItemDefinition def, RecycleEvaluation eval)
    {
        if (farm == null || def == null || eval == null) return;
        try
        {
            var money = farm.GetRecycleMoney(def);
            eval.TotalCoins += money.Coins;
            eval.TotalBills += money.Bills;
            eval.TotalMedals += money.Medals;
        }
        catch { }
    }

    [HideFromIl2Cpp]
    private void CancelMode()
    {
        _mode = RecycleMode.Idle;
        _hasLastTile = false;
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
