using System;
using System.Collections.Generic;
using _UI.Game;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Logic;
using Logic.Farm;
using Logic.Farm.Buildings;
using UnityEngine;
using UnityEngine.UI;

namespace UnlockHelper;

/// <summary>
/// Highlights every Farmhand Building ("Barraca do Ajudante") working area directly on the
/// in-game farm map (TeleportPanel).
/// - Cyan fill + crisp border: active/working farmhand area
/// - Warm orange-red fill + border: stopped / out-of-energy farmhand area
/// - Soft golden tint: overlap between two or more farmhand areas
/// - Small booth highlight: exact position of the Barraca do Ajudante building itself
/// </summary>
[HarmonyPatch]
public static class FarmhandMapOverlay
{
    private const string OverlayRootName = "UnlockHelper_FarmhandAreasRoot";
    private const float BorderThickness = 2.2f;
    private const float BoothBorderThickness = 1.4f;

    // Active (working) farmhand palette
    private static readonly Color ActiveFillColor = new(0.08f, 0.80f, 1.00f, 0.20f);
    private static readonly Color ActiveBorderColor = new(0.14f, 0.92f, 1.00f, 0.94f);
    private static readonly Color ActiveBoothFillColor = new(0.18f, 0.96f, 1.00f, 0.55f);

    // Stopped / out-of-energy farmhand palette
    private static readonly Color StoppedFillColor = new(1.00f, 0.36f, 0.16f, 0.20f);
    private static readonly Color StoppedBorderColor = new(1.00f, 0.45f, 0.18f, 0.95f);
    private static readonly Color StoppedBoothFillColor = new(1.00f, 0.48f, 0.18f, 0.60f);

    // Overlap intersection tint
    private static readonly Color OverlapFillColor = new(1.00f, 0.82f, 0.12f, 0.24f);
    private static readonly Color BoothBorderColor = new(1.00f, 1.00f, 1.00f, 0.92f);

    private sealed class PanelOverlayState
    {
        public Vector2 BasePosition;
        public Vector2 TotalSize;
        public GameObject RootObj;
        public RectTransform RootRect;
    }

    private struct FarmhandAreaBox
    {
        public int MinX;
        public int MaxX;
        public int MinY;
        public int MaxY;
        public bool IsWorking;
        public Vector3 BoothWorldPos;
    }

    private static readonly Dictionary<IntPtr, PanelOverlayState> _states = new();

    [HarmonyPatch(typeof(TeleportPanel), nameof(TeleportPanel.LoadFarmhands))]
    [HarmonyPostfix]
    public static void LoadFarmhands_Postfix(TeleportPanel __instance, Vector2 basePosition, Vector2 totalSize)
    {
        if (__instance == null) return;

        try
        {
            IntPtr key = __instance.Pointer;
            if (!_states.TryGetValue(key, out var state))
            {
                state = new PanelOverlayState();
                _states[key] = state;
            }

            state.BasePosition = basePosition;
            state.TotalSize = totalSize;

            if (Plugin.EnableFarmhandMapOverlay != null && !Plugin.EnableFarmhandMapOverlay.Value)
            {
                DestroyRoot(state);
                return;
            }

            RebuildOverlay(__instance, state);
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"FarmhandMapOverlay LoadFarmhands erro: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(TeleportPanel), nameof(TeleportPanel.UpdateZoom))]
    [HarmonyPostfix]
    public static void UpdateZoom_Postfix(TeleportPanel __instance)
    {
        if (__instance == null) return;

        try
        {
            if (!_states.TryGetValue(__instance.Pointer, out var state)) return;

            if (Plugin.EnableFarmhandMapOverlay != null && !Plugin.EnableFarmhandMapOverlay.Value)
            {
                DestroyRoot(state);
                return;
            }

            if (state.RootObj == null || state.RootRect == null) return;
            SyncOverlayContainerRect(__instance, state);
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogDebug($"FarmhandMapOverlay UpdateZoom erro: {ex.Message}");
        }
    }

    [HarmonyPatch(typeof(TeleportPanel), nameof(TeleportPanel.OnDestroy))]
    [HarmonyPostfix]
    public static void OnDestroy_Postfix(TeleportPanel __instance)
    {
        if (__instance == null) return;
        _states.Remove(__instance.Pointer);
    }

    private static void RebuildOverlay(TeleportPanel panel, PanelOverlayState state)
    {
        DestroyRoot(state);

        if (state.TotalSize.x <= 0.001f || state.TotalSize.y <= 0.001f) return;

        var farm = panel.farmData ?? FarmData.CurrentFarm;
        if (farm == null) return;

        var farmhands = farm.FarmhandBuildings;
        if (farmhands == null || farmhands.Count == 0) return;

        // Collect every farmhand's exact tile working area via the game's authoritative IsWithinRange
        var boxes = new List<FarmhandAreaBox>(farmhands.Count);
        FarmTile axisSampleTile = null;
        FarmTileId axisSampleId = default;

        for (int i = 0; i < farmhands.Count; i++)
        {
            var fb = farmhands[i];
            if (fb == null) continue;

            if (!TryComputeFarmhandTileBounds(fb, out int minX, out int maxX, out int minY, out int maxY))
            {
                continue;
            }

            if (axisSampleTile == null)
            {
                var candidate = AreaBlueprint.SafeGetTile(farm, fb.BottomLeftTile);
                if (candidate != null)
                {
                    axisSampleTile = candidate;
                    axisSampleId = fb.BottomLeftTile;
                }
            }

            bool isWorking = fb.State == FarmhandBuilding.BuildingState.Working && fb.RemainingEnergy > 0;
            boxes.Add(new FarmhandAreaBox
            {
                MinX = minX,
                MaxX = maxX,
                MinY = minY,
                MaxY = maxY,
                IsWorking = isWorking,
                BoothWorldPos = fb.WorldPosition
            });
        }

        if (boxes.Count == 0 || axisSampleTile == null) return;

        MeasureTileAxes(farm, axisSampleId, axisSampleTile, out Vector2 vecX, out Vector2 vecY);
        Vector2 originWorld = new Vector2(axisSampleTile.WorldPosition.x, axisSampleTile.WorldPosition.z);
        int originTileX = axisSampleId._TileX;
        int originTileY = axisSampleId._TileY;

        if (!EnsureOverlayRoot(panel, state)) return;

        // Create dedicated sub-layers so borders & booth markers always sit cleanly above fills and overlaps
        var fillsLayer = CreateStretchLayer("Fills", state.RootRect);
        var overlapsLayer = CreateStretchLayer("Overlaps", state.RootRect);
        var bordersLayer = CreateStretchLayer("Borders", state.RootRect);
        var boothsLayer = CreateStretchLayer("Booths", state.RootRect);

        // 1. Area fills, borders, and booth tile markers
        for (int i = 0; i < boxes.Count; i++)
        {
            var b = boxes[i];
            if (!TryComputeNormalizedRect(
                    b.MinX, b.MaxX, b.MinY, b.MaxY,
                    originTileX, originTileY, originWorld, vecX, vecY,
                    state.BasePosition, state.TotalSize,
                    out Vector2 uvMin, out Vector2 uvMax))
            {
                continue;
            }

            Color fillColor = b.IsWorking ? ActiveFillColor : StoppedFillColor;
            Color borderColor = b.IsWorking ? ActiveBorderColor : StoppedBorderColor;
            Color boothColor = b.IsWorking ? ActiveBoothFillColor : StoppedBoothFillColor;

            CreateFilledRect($"AreaFill_{i}", fillsLayer, uvMin, uvMax, fillColor);
            CreateBorderFrame($"AreaBorder_{i}", bordersLayer, uvMin, uvMax, borderColor, BorderThickness);

            // Subtle 1-tile marker at the Barraca do Ajudante booth position itself
            float halfW = Mathf.Max(Mathf.Abs(vecX.x), Mathf.Abs(vecY.x)) * 0.5f;
            float halfH = Mathf.Max(Mathf.Abs(vecX.y), Mathf.Abs(vecY.y)) * 0.5f;
            float bu0 = Mathf.Clamp01((b.BoothWorldPos.x - halfW - state.BasePosition.x) / state.TotalSize.x);
            float bu1 = Mathf.Clamp01((b.BoothWorldPos.x + halfW - state.BasePosition.x) / state.TotalSize.x);
            float bv0 = Mathf.Clamp01((b.BoothWorldPos.z - halfH - state.BasePosition.y) / state.TotalSize.y);
            float bv1 = Mathf.Clamp01((b.BoothWorldPos.z + halfH - state.BasePosition.y) / state.TotalSize.y);

            if (bu1 > bu0 && bv1 > bv0)
            {
                var bMin = new Vector2(bu0, bv0);
                var bMax = new Vector2(bu1, bv1);
                CreateFilledRect($"BoothFill_{i}", boothsLayer, bMin, bMax, boothColor);
                CreateBorderFrame($"BoothBorder_{i}", boothsLayer, bMin, bMax, BoothBorderColor, BoothBorderThickness);
            }
        }

        // 2. Pairwise overlap intersections (so overlapping coverage is immediately visible)
        int overlapIdx = 0;
        for (int i = 0; i < boxes.Count; i++)
        {
            var a = boxes[i];
            for (int j = i + 1; j < boxes.Count; j++)
            {
                var b = boxes[j];
                int ovMinX = Math.Max(a.MinX, b.MinX);
                int ovMaxX = Math.Min(a.MaxX, b.MaxX);
                int ovMinY = Math.Max(a.MinY, b.MinY);
                int ovMaxY = Math.Min(a.MaxY, b.MaxY);

                if (ovMinX > ovMaxX || ovMinY > ovMaxY) continue;

                if (TryComputeNormalizedRect(
                        ovMinX, ovMaxX, ovMinY, ovMaxY,
                        originTileX, originTileY, originWorld, vecX, vecY,
                        state.BasePosition, state.TotalSize,
                        out Vector2 ovMin, out Vector2 ovMax))
                {
                    CreateFilledRect($"Overlap_{overlapIdx++}", overlapsLayer, ovMin, ovMax, OverlapFillColor);
                }
            }
        }

        SyncOverlayContainerRect(panel, state);
    }

    private static bool TryComputeFarmhandTileBounds(
        FarmhandBuilding fb,
        out int minX, out int maxX, out int minY, out int maxY)
    {
        minX = int.MaxValue;
        maxX = int.MinValue;
        minY = int.MaxValue;
        maxY = int.MinValue;

        var bl = fb.BottomLeftTile;
        var range = fb.Range;
        int spanX = range.x > 0 ? range.x : 13;
        int spanY = range.y > 0 ? range.y : 13;
        int scanRadius = Math.Clamp(Math.Max(spanX, spanY) + 2, 14, 32);

        int startX = Math.Max(short.MinValue, bl._TileX - scanRadius);
        int endX = Math.Min(short.MaxValue, bl._TileX + scanRadius);
        int startY = Math.Max(short.MinValue, bl._TileY - scanRadius);
        int endY = Math.Min(short.MaxValue, bl._TileY + scanRadius);

        for (int tx = startX; tx <= endX; tx++)
        {
            for (int ty = startY; ty <= endY; ty++)
            {
                var id = new FarmTileId((short)tx, (short)ty);
                bool within = false;
                try { within = fb.IsWithinRange(id); } catch { }
                if (!within) continue;

                if (tx < minX) minX = tx;
                if (tx > maxX) maxX = tx;
                if (ty < minY) minY = ty;
                if (ty > maxY) maxY = ty;
            }
        }

        return minX <= maxX && minY <= maxY;
    }

    private static void MeasureTileAxes(
        FarmData farm,
        FarmTileId sampleId,
        FarmTile sampleTile,
        out Vector2 vecX,
        out Vector2 vecY)
    {
        vecX = new Vector2(3f, 0f);
        vecY = new Vector2(0f, 3f);

        Vector2 p0 = new Vector2(sampleTile.WorldPosition.x, sampleTile.WorldPosition.z);

        var tPlusX = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)(sampleId._TileX + 1), sampleId._TileY));
        if (tPlusX != null)
        {
            var d = new Vector2(tPlusX.WorldPosition.x - p0.x, tPlusX.WorldPosition.z - p0.y);
            if (d.magnitude > 0.25f && d.magnitude < 20f) vecX = d;
        }
        else
        {
            var tMinusX = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)(sampleId._TileX - 1), sampleId._TileY));
            if (tMinusX != null)
            {
                var d = new Vector2(p0.x - tMinusX.WorldPosition.x, p0.y - tMinusX.WorldPosition.z);
                if (d.magnitude > 0.25f && d.magnitude < 20f) vecX = d;
            }
        }

        var tPlusY = AreaBlueprint.SafeGetTile(farm, new FarmTileId(sampleId._TileX, (short)(sampleId._TileY + 1)));
        if (tPlusY != null)
        {
            var d = new Vector2(tPlusY.WorldPosition.x - p0.x, tPlusY.WorldPosition.z - p0.y);
            if (d.magnitude > 0.25f && d.magnitude < 20f) vecY = d;
        }
        else
        {
            var tMinusY = AreaBlueprint.SafeGetTile(farm, new FarmTileId(sampleId._TileX, (short)(sampleId._TileY - 1)));
            if (tMinusY != null)
            {
                var d = new Vector2(p0.x - tMinusY.WorldPosition.x, p0.y - tMinusY.WorldPosition.z);
                if (d.magnitude > 0.25f && d.magnitude < 20f) vecY = d;
            }
        }
    }

    private static bool TryComputeNormalizedRect(
        int minX, int maxX, int minY, int maxY,
        int originTileX, int originTileY, Vector2 originWorld,
        Vector2 vecX, Vector2 vecY,
        Vector2 basePosition, Vector2 totalSize,
        out Vector2 uvMin, out Vector2 uvMax)
    {
        float dx0 = (minX - 0.5f) - originTileX;
        float dx1 = (maxX + 0.5f) - originTileX;
        float dy0 = (minY - 0.5f) - originTileY;
        float dy1 = (maxY + 0.5f) - originTileY;

        Vector2 p00 = originWorld + vecX * dx0 + vecY * dy0;
        Vector2 p10 = originWorld + vecX * dx1 + vecY * dy0;
        Vector2 p01 = originWorld + vecX * dx0 + vecY * dy1;
        Vector2 p11 = originWorld + vecX * dx1 + vecY * dy1;

        float wMinX = Mathf.Min(Mathf.Min(p00.x, p10.x), Mathf.Min(p01.x, p11.x));
        float wMaxX = Mathf.Max(Mathf.Max(p00.x, p10.x), Mathf.Max(p01.x, p11.x));
        float wMinZ = Mathf.Min(Mathf.Min(p00.y, p10.y), Mathf.Min(p01.y, p11.y));
        float wMaxZ = Mathf.Max(Mathf.Max(p00.y, p10.y), Mathf.Max(p01.y, p11.y));

        float u0 = Mathf.Clamp01((wMinX - basePosition.x) / totalSize.x);
        float u1 = Mathf.Clamp01((wMaxX - basePosition.x) / totalSize.x);
        float v0 = Mathf.Clamp01((wMinZ - basePosition.y) / totalSize.y);
        float v1 = Mathf.Clamp01((wMaxZ - basePosition.y) / totalSize.y);

        uvMin = new Vector2(u0, v0);
        uvMax = new Vector2(u1, v1);
        return u1 > u0 && v1 > v0;
    }

    private static bool EnsureOverlayRoot(TeleportPanel panel, PanelOverlayState state)
    {
        Transform parent = null;
        int siblingIndex = -1;

        if (panel.IconRoot != null && panel.IconRoot.transform != null && panel.IconRoot.transform.parent != null)
        {
            parent = panel.IconRoot.transform.parent;
            siblingIndex = panel.IconRoot.transform.GetSiblingIndex();
        }
        else if (panel.MapArea != null)
        {
            parent = panel.MapArea.transform;
        }
        else if (panel.RawImage != null)
        {
            parent = panel.RawImage.transform;
        }

        if (parent == null) return false;

        // Clean up any stale instance with the same name under this parent
        var stale = parent.Find(OverlayRootName);
        if (stale != null && stale.gameObject != null)
        {
            UnityEngine.Object.Destroy(stale.gameObject);
        }

        var rootObj = new GameObject(OverlayRootName);
        rootObj.transform.SetParent(parent, false);
        if (siblingIndex >= 0)
        {
            rootObj.transform.SetSiblingIndex(siblingIndex);
        }

        var rt = rootObj.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.localScale = Vector3.one;

        state.RootObj = rootObj;
        state.RootRect = rt;
        return true;
    }

    private static void SyncOverlayContainerRect(TeleportPanel panel, PanelOverlayState state)
    {
        if (state.RootRect == null) return;

        // Match the exact RectTransform that TeleportPanelIcon.Refresh uses (farmhandsRoot)
        RectTransform refRt = null;
        if (panel.farmhandsRoot != null)
        {
            refRt = panel.farmhandsRoot.GetComponent<RectTransform>();
        }
        if (refRt == null && panel.RawImage != null)
        {
            refRt = panel.RawImage.rectTransform;
        }
        if (refRt == null) return;

        var parentRt = state.RootRect.parent != null
            ? state.RootRect.parent.TryCast<RectTransform>()
            : null;
        if (parentRt == null) return;

        var corners = new Il2CppStructArray<Vector3>(4);
        refRt.GetWorldCorners(corners);

        Vector3 localBL = parentRt.InverseTransformPoint(corners[0]);
        Vector3 localTR = parentRt.InverseTransformPoint(corners[2]);

        Vector2 size = new Vector2(Mathf.Abs(localTR.x - localBL.x), Mathf.Abs(localTR.y - localBL.y));
        if (size.x <= 1f || size.y <= 1f) return;

        Rect pRect = parentRt.rect;
        bool matchesParent =
            Mathf.Abs(localBL.x - pRect.xMin) <= 1.0f &&
            Mathf.Abs(localBL.y - pRect.yMin) <= 1.0f &&
            Mathf.Abs(localTR.x - pRect.xMax) <= 1.0f &&
            Mathf.Abs(localTR.y - pRect.yMax) <= 1.0f;

        if (matchesParent)
        {
            state.RootRect.anchorMin = Vector2.zero;
            state.RootRect.anchorMax = Vector2.one;
            state.RootRect.offsetMin = Vector2.zero;
            state.RootRect.offsetMax = Vector2.zero;
            state.RootRect.localScale = Vector3.one;
        }
        else
        {
            Vector2 center = new Vector2((localBL.x + localTR.x) * 0.5f, (localBL.y + localTR.y) * 0.5f);
            state.RootRect.anchorMin = new Vector2(0.5f, 0.5f);
            state.RootRect.anchorMax = new Vector2(0.5f, 0.5f);
            state.RootRect.pivot = new Vector2(0.5f, 0.5f);
            state.RootRect.localPosition = new Vector3(center.x, center.y, 0f);
            state.RootRect.sizeDelta = size;
            state.RootRect.localScale = Vector3.one;
        }
    }

    private static RectTransform CreateStretchLayer(string name, RectTransform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return rt;
    }

    private static void CreateFilledRect(string name, RectTransform parent, Vector2 uvMin, Vector2 uvMax, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);

        var rt = go.AddComponent<RectTransform>();
        rt.anchorMin = uvMin;
        rt.anchorMax = uvMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
    }

    private static void CreateBorderFrame(
        string name,
        RectTransform parent,
        Vector2 uvMin,
        Vector2 uvMax,
        Color color,
        float thickness)
    {
        var frameObj = new GameObject(name);
        frameObj.transform.SetParent(parent, false);

        var frameRt = frameObj.AddComponent<RectTransform>();
        frameRt.anchorMin = uvMin;
        frameRt.anchorMax = uvMax;
        frameRt.offsetMin = Vector2.zero;
        frameRt.offsetMax = Vector2.zero;

        // Top edge
        CreateBorderEdge("Top", frameRt,
            new Vector2(0f, 1f), new Vector2(1f, 1f),
            new Vector2(0f, -thickness), Vector2.zero, color);

        // Bottom edge
        CreateBorderEdge("Bottom", frameRt,
            new Vector2(0f, 0f), new Vector2(1f, 0f),
            Vector2.zero, new Vector2(0f, thickness), color);

        // Left edge (inset vertically by thickness to avoid double-alpha corners)
        CreateBorderEdge("Left", frameRt,
            new Vector2(0f, 0f), new Vector2(0f, 1f),
            new Vector2(0f, thickness), new Vector2(thickness, -thickness), color);

        // Right edge (inset vertically by thickness to avoid double-alpha corners)
        CreateBorderEdge("Right", frameRt,
            new Vector2(1f, 0f), new Vector2(1f, 1f),
            new Vector2(-thickness, thickness), new Vector2(0f, -thickness), color);
    }

    private static void CreateBorderEdge(
        string name,
        RectTransform parent,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 offsetMin,
        Vector2 offsetMax,
        Color color)
    {
        var edgeObj = new GameObject(name);
        edgeObj.transform.SetParent(parent, false);

        var rt = edgeObj.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;

        var img = edgeObj.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
    }

    private static void DestroyRoot(PanelOverlayState state)
    {
        if (state == null) return;
        if (state.RootObj != null)
        {
            UnityEngine.Object.Destroy(state.RootObj);
        }
        state.RootObj = null;
        state.RootRect = null;
    }
}
