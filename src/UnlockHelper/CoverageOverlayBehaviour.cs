using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using Logic;
using Logic.Definition;
using Logic.Definition.Buildings;
using Logic.Farm;
using Logic.Farm.Buildings;
using UnityEngine;

namespace UnlockHelper;

/// <summary>
/// Automatically visualizes nearby Sprinkler (3x3) and Farmhand coverage ranges whenever the player
/// holds a Sprinkler or Farmhand from the shop to place.
/// - Soft cyan: covered once by an existing Sprinkler/Farmhand
/// - Bright aqua: new area covered by the prospective placement
/// - Warm amber/orange: overlap (2+ Sprinklers or Farmhands covering the same tile)
/// </summary>
public class CoverageOverlayBehaviour : MonoBehaviour
{
    private const int SprinklerScanRadius = 18;
    private const int FarmhandScanRadius = 38;
    private const int DefaultFarmhandHalfSpan = 6; // 13x13 centered on player tile

    public CoverageOverlayBehaviour(IntPtr ptr) : base(ptr) { }

    private enum OverlayKind
    {
        None,
        Sprinkler,
        Farmhand
    }

    private GameObject _root;
    private readonly List<GameObject> _spawned = new();

    private Material _matExisting;
    private Material _matProspective;
    private Material _matOverlap;
    private Material _matBorderExisting;
    private Material _matBorderProspective;
    private bool _materialsReady;

    private LocalPlayer _cachedPlayer;
    private OverlayKind _lastKind = OverlayKind.None;
    private FarmTileId _lastTileId;
    private int _lastSelectedHash = 0;
    private float _nextPeriodicRefresh = 0f;
    private bool _hasLastState;

    private void OnDestroy()
    {
        Clear();
        if (_root != null)
        {
            UnityEngine.Object.Destroy(_root);
            _root = null;
        }
    }

    private void Update()
    {
        if (Plugin.EnableCoverageOverlay != null && !Plugin.EnableCoverageOverlay.Value)
        {
            if (_hasLastState) Clear();
            return;
        }

        var farm = FarmData.CurrentFarm;
        if (farm == null)
        {
            if (_hasLastState) Clear();
            _cachedPlayer = null;
            return;
        }

        var player = GetLocalPlayer();
        if (player == null ||
            !player.IsInFarm ||
            player.IsBusy ||
            ModMenuBehaviour.IsOpen ||
            BlueprintBehaviour.IsActiveMode ||
            AreaRecycleBehaviour.IsActive ||
            BlueprintLibraryUI.IsOpen)
        {
            if (_hasLastState) Clear();
            return;
        }

        var selected = player.SelectedFarmShopItem;
        if (selected == null)
        {
            if (_hasLastState) Clear();
            return;
        }

        OverlayKind kind = ClassifySelectedItem(selected);
        if (kind == OverlayKind.None)
        {
            if (_hasLastState) Clear();
            return;
        }

        var currentTile = player.CurrentTileId;
        int selHash = selected.Hash;
        bool stateChanged = !_hasLastState ||
                            kind != _lastKind ||
                            selHash != _lastSelectedHash ||
                            currentTile._TileX != _lastTileId._TileX ||
                            currentTile._TileY != _lastTileId._TileY ||
                            Time.unscaledTime >= _nextPeriodicRefresh;

        if (!stateChanged) return;

        _hasLastState = true;
        _lastKind = kind;
        _lastSelectedHash = selHash;
        _lastTileId = currentTile;
        _nextPeriodicRefresh = Time.unscaledTime + 0.70f;

        try
        {
            if (kind == OverlayKind.Sprinkler)
            {
                RenderSprinklerCoverage(farm, currentTile);
            }
            else
            {
                RenderFarmhandCoverage(farm, currentTile);
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogDebug($"CoverageOverlayBehaviour erro: {ex.Message}");
        }
    }

    [HideFromIl2Cpp]
    private static OverlayKind ClassifySelectedItem(FarmItemDefinition selected)
    {
        if (selected == null) return OverlayKind.None;

        var tileMod = selected.TryCast<TileModDefinition>();
        if (tileMod != null && tileMod.IsIrrigation)
        {
            return OverlayKind.Sprinkler;
        }

        var farmhand = selected.TryCast<FarmhandBuildingDefinition>();
        if (farmhand != null)
        {
            return OverlayKind.Farmhand;
        }

        return OverlayKind.None;
    }

    [HideFromIl2Cpp]
    private void RenderSprinklerCoverage(FarmData farm, FarmTileId centerTile)
    {
        ClearGeometryOnly();
        EnsureRootAndMaterials();

        int px = centerTile._TileX;
        int py = centerTile._TileY;

        var existingCounts = new Dictionary<(int x, int y), int>(256);
        var existingCenters = new List<(int x, int y)>(32);

        for (int x = px - SprinklerScanRadius; x <= px + SprinklerScanRadius; x++)
        {
            for (int y = py - SprinklerScanRadius; y <= py + SprinklerScanRadius; y++)
            {
                var tile = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)x, (short)y));
                var modDef = tile?.TileMod?.Definition;
                if (modDef == null || !modDef.IsIrrigation) continue;

                existingCenters.Add((x, y));
                for (int ox = -1; ox <= 1; ox++)
                {
                    for (int oy = -1; oy <= 1; oy++)
                    {
                        var key = (x + ox, y + oy);
                        existingCounts.TryGetValue(key, out int c);
                        existingCounts[key] = c + 1;
                    }
                }
            }
        }

        // Collect all covered tiles (existing + prospective 3x3)
        var prospectiveSet = new HashSet<(int x, int y)>();
        for (int ox = -1; ox <= 1; ox++)
        {
            for (int oy = -1; oy <= 1; oy++)
            {
                prospectiveSet.Add((px + ox, py + oy));
            }
        }

        GetTileAxes(farm, centerTile, out Vector3 axisX, out Vector3 axisY, out float tileSize);

        var allTiles = new HashSet<(int x, int y)>(existingCounts.Keys);
        foreach (var pt in prospectiveSet) allTiles.Add(pt);

        foreach (var (tx, ty) in allTiles)
        {
            var tile = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)tx, (short)ty));
            if (tile == null) continue;

            existingCounts.TryGetValue((tx, ty), out int exCount);
            bool inProspective = prospectiveSet.Contains((tx, ty));
            int total = exCount + (inProspective ? 1 : 0);

            Material padMat = total >= 2
                ? _matOverlap
                : (inProspective ? _matProspective : _matExisting);

            SpawnCube(
                tile.WorldPosition + new Vector3(0f, 0.05f, 0f),
                new Vector3(tileSize * 0.92f, 0.04f, tileSize * 0.92f),
                Quaternion.identity,
                padMat);
        }

        // Crisp cyan perimeter for every nearby existing sprinkler's 3x3
        for (int i = 0; i < existingCenters.Count; i++)
        {
            var (sx, sy) = existingCenters[i];
            DrawDashedPerimeter(farm, sx - 1, sx + 1, sy - 1, sy + 1, axisX, axisY, tileSize, _matBorderExisting, 0.10f, 0.10f);
        }

        // Bright aqua perimeter for the prospective 3x3 placement
        DrawDashedPerimeter(farm, px - 1, px + 1, py - 1, py + 1, axisX, axisY, tileSize, _matBorderProspective, 0.13f, 0.13f);
    }

    [HideFromIl2Cpp]
    private void RenderFarmhandCoverage(FarmData farm, FarmTileId centerTile)
    {
        ClearGeometryOnly();
        EnsureRootAndMaterials();

        int px = centerTile._TileX;
        int py = centerTile._TileY;

        var existingCounts = new Dictionary<(int x, int y), int>(512);
        var existingBoxes = new List<(int minX, int maxX, int minY, int maxY)>(16);

        var farmhands = farm.FarmhandBuildings;
        if (farmhands != null)
        {
            for (int i = 0; i < farmhands.Count; i++)
            {
                var fb = farmhands[i];
                if (fb == null) continue;

                var bl = fb.BottomLeftTile;
                if (Math.Abs(bl._TileX - px) > FarmhandScanRadius ||
                    Math.Abs(bl._TileY - py) > FarmhandScanRadius)
                {
                    continue;
                }

                var range = fb.Range;
                int spanX = range.x > 0 ? range.x : 13;
                int spanY = range.y > 0 ? range.y : 13;
                int scanX = Math.Min(25, spanX);
                int scanY = Math.Min(25, spanY);

                int bMinX = int.MaxValue, bMaxX = int.MinValue;
                int bMinY = int.MaxValue, bMaxY = int.MinValue;

                for (int tx = bl._TileX - scanX; tx <= bl._TileX + scanX; tx++)
                {
                    for (int ty = bl._TileY - scanY; ty <= bl._TileY + scanY; ty++)
                    {
                        var id = new FarmTileId((short)tx, (short)ty);
                        bool within = false;
                        try { within = fb.IsWithinRange(id); } catch { }
                        if (!within) continue;

                        if (tx < bMinX) bMinX = tx;
                        if (tx > bMaxX) bMaxX = tx;
                        if (ty < bMinY) bMinY = ty;
                        if (ty > bMaxY) bMaxY = ty;

                        existingCounts.TryGetValue((tx, ty), out int c);
                        existingCounts[(tx, ty)] = c + 1;
                    }
                }

                if (bMinX <= bMaxX && bMinY <= bMaxY)
                {
                    existingBoxes.Add((bMinX, bMaxX, bMinY, bMaxY));
                }
            }
        }

        // Prospective 13x13 centered on player's tile
        int pMinX = px - DefaultFarmhandHalfSpan;
        int pMaxX = px + DefaultFarmhandHalfSpan;
        int pMinY = py - DefaultFarmhandHalfSpan;
        int pMaxY = py + DefaultFarmhandHalfSpan;

        var prospectiveSet = new HashSet<(int x, int y)>(200);
        for (int tx = pMinX; tx <= pMaxX; tx++)
        {
            for (int ty = pMinY; ty <= pMaxY; ty++)
            {
                prospectiveSet.Add((tx, ty));
            }
        }

        GetTileAxes(farm, centerTile, out Vector3 axisX, out Vector3 axisY, out float tileSize);

        var allTiles = new HashSet<(int x, int y)>(existingCounts.Keys);
        foreach (var pt in prospectiveSet) allTiles.Add(pt);

        foreach (var (tx, ty) in allTiles)
        {
            // Keep rendering focused within reasonable sight range
            if (Math.Abs(tx - px) > 26 || Math.Abs(ty - py) > 26) continue;

            var tile = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)tx, (short)ty));
            if (tile == null) continue;

            existingCounts.TryGetValue((tx, ty), out int exCount);
            bool inProspective = prospectiveSet.Contains((tx, ty));
            int total = exCount + (inProspective ? 1 : 0);

            Material padMat = total >= 2
                ? _matOverlap
                : (inProspective ? _matProspective : _matExisting);

            SpawnCube(
                tile.WorldPosition + new Vector3(0f, 0.05f, 0f),
                new Vector3(tileSize * 0.92f, 0.04f, tileSize * 0.92f),
                Quaternion.identity,
                padMat);
        }

        for (int i = 0; i < existingBoxes.Count; i++)
        {
            var b = existingBoxes[i];
            DrawDashedPerimeter(farm, b.minX, b.maxX, b.minY, b.maxY, axisX, axisY, tileSize, _matBorderExisting, 0.11f, 0.12f);
        }

        DrawDashedPerimeter(farm, pMinX, pMaxX, pMinY, pMaxY, axisX, axisY, tileSize, _matBorderProspective, 0.14f, 0.14f);
    }

    [HideFromIl2Cpp]
    private void DrawDashedPerimeter(
        FarmData farm,
        int minX, int maxX, int minY, int maxY,
        Vector3 axisX, Vector3 axisY, float tileSize,
        Material mat,
        float heightY,
        float thickness)
    {
        Vector3 halfX = axisX * 0.5f;
        Vector3 halfY = axisY * 0.5f;
        float dashLen = tileSize * 0.36f;
        float dashOffset = tileSize * 0.24f;
        Vector3 dirX = axisX.normalized;
        Vector3 dirY = axisY.normalized;
        Quaternion rotAlongX = Quaternion.LookRotation(dirY, Vector3.up);
        Quaternion rotAlongY = Quaternion.LookRotation(dirX, Vector3.up);

        for (int x = minX; x <= maxX; x++)
        {
            var topTile = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)x, (short)maxY));
            if (topTile != null)
            {
                Vector3 c = topTile.WorldPosition + halfY + new Vector3(0f, heightY, 0f);
                SpawnCube(c - dirX * dashOffset, new Vector3(dashLen, 0.06f, thickness), rotAlongX, mat);
                SpawnCube(c + dirX * dashOffset, new Vector3(dashLen, 0.06f, thickness), rotAlongX, mat);
            }

            var botTile = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)x, (short)minY));
            if (botTile != null)
            {
                Vector3 c = botTile.WorldPosition - halfY + new Vector3(0f, heightY, 0f);
                SpawnCube(c - dirX * dashOffset, new Vector3(dashLen, 0.06f, thickness), rotAlongX, mat);
                SpawnCube(c + dirX * dashOffset, new Vector3(dashLen, 0.06f, thickness), rotAlongX, mat);
            }
        }

        for (int y = minY; y <= maxY; y++)
        {
            var leftTile = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)minX, (short)y));
            if (leftTile != null)
            {
                Vector3 c = leftTile.WorldPosition - halfX + new Vector3(0f, heightY, 0f);
                SpawnCube(c - dirY * dashOffset, new Vector3(dashLen, 0.06f, thickness), rotAlongY, mat);
                SpawnCube(c + dirY * dashOffset, new Vector3(dashLen, 0.06f, thickness), rotAlongY, mat);
            }

            var rightTile = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)maxX, (short)y));
            if (rightTile != null)
            {
                Vector3 c = rightTile.WorldPosition + halfX + new Vector3(0f, heightY, 0f);
                SpawnCube(c - dirY * dashOffset, new Vector3(dashLen, 0.06f, thickness), rotAlongY, mat);
                SpawnCube(c + dirY * dashOffset, new Vector3(dashLen, 0.06f, thickness), rotAlongY, mat);
            }
        }
    }

    [HideFromIl2Cpp]
    private void SpawnCube(Vector3 pos, Vector3 scale, Quaternion rot, Material mat)
    {
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.transform.SetParent(_root.transform, false);
        cube.transform.position = pos;
        cube.transform.rotation = rot;
        cube.transform.localScale = scale;

        var col = cube.GetComponent<Collider>();
        if (col != null) UnityEngine.Object.Destroy(col);

        var rend = cube.GetComponent<Renderer>();
        if (rend != null) rend.sharedMaterial = mat;

        _spawned.Add(cube);
    }

    [HideFromIl2Cpp]
    private void ClearGeometryOnly()
    {
        for (int i = 0; i < _spawned.Count; i++)
        {
            if (_spawned[i] != null) UnityEngine.Object.Destroy(_spawned[i]);
        }
        _spawned.Clear();

        if (_root != null)
        {
            var tr = _root.transform;
            for (int i = tr.childCount - 1; i >= 0; i--)
            {
                var ch = tr.GetChild(i);
                if (ch != null && ch.gameObject != null) UnityEngine.Object.Destroy(ch.gameObject);
            }
        }
    }

    [HideFromIl2Cpp]
    private void Clear()
    {
        ClearGeometryOnly();
        _hasLastState = false;
        _lastKind = OverlayKind.None;
        _lastSelectedHash = 0;
    }

    [HideFromIl2Cpp]
    private void EnsureRootAndMaterials()
    {
        if (_root == null)
        {
            _root = new GameObject("UnlockHelper_CoverageOverlay");
        }

        if (_materialsReady && _matExisting != null) return;

        _matExisting = CreateTranslucentMaterial(new Color(0.10f, 0.76f, 0.98f, 0.22f));
        _matProspective = CreateTranslucentMaterial(new Color(0.18f, 0.96f, 0.72f, 0.28f));
        _matOverlap = CreateTranslucentMaterial(new Color(1.00f, 0.56f, 0.08f, 0.48f));
        _matBorderExisting = CreateTranslucentMaterial(new Color(0.14f, 0.84f, 1.00f, 0.92f));
        _matBorderProspective = CreateTranslucentMaterial(new Color(0.22f, 1.00f, 0.76f, 0.96f));
        _materialsReady = true;
    }

    [HideFromIl2Cpp]
    private static Material CreateTranslucentMaterial(Color color)
    {
        Shader shader = Shader.Find("Sprites/Default")
                        ?? Shader.Find("Unlit/Transparent")
                        ?? Shader.Find("Hidden/Internal-Colored")
                        ?? Shader.Find("Standard");

        var mat = new Material(shader)
        {
            color = color,
            renderQueue = 3080,
            hideFlags = HideFlags.HideAndDontSave
        };
        return mat;
    }

    [HideFromIl2Cpp]
    private static void GetTileAxes(FarmData farm, FarmTileId sample, out Vector3 axisX, out Vector3 axisY, out float tileSize)
    {
        axisX = new Vector3(3f, 0f, 0f);
        axisY = new Vector3(0f, 0f, 3f);
        tileSize = 3f;

        try
        {
            var t0 = AreaBlueprint.SafeGetTile(farm, sample);
            if (t0 == null) return;

            var tx = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)(sample._TileX + 1), sample._TileY));
            if (tx != null)
            {
                var dx = tx.WorldPosition - t0.WorldPosition;
                dx.y = 0f;
                if (dx.magnitude > 0.5f && dx.magnitude < 20f)
                {
                    axisX = dx;
                    tileSize = dx.magnitude;
                }
            }

            var ty = AreaBlueprint.SafeGetTile(farm, new FarmTileId(sample._TileX, (short)(sample._TileY + 1)));
            if (ty != null)
            {
                var dy = ty.WorldPosition - t0.WorldPosition;
                dy.y = 0f;
                if (dy.magnitude > 0.5f && dy.magnitude < 20f)
                {
                    axisY = dy;
                }
            }
        }
        catch { }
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
