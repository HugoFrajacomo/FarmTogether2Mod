using System;
using System.Collections.Generic;
using Logic;
using Logic.Definition;
using Logic.Farm;
using UnityEngine;

namespace UnlockHelper;

public sealed class BlueprintPreviewRenderer
{
    private GameObject _root;
    private readonly List<GameObject> _spawned = new();

    private GameObject _flashRoot;
    private readonly List<GameObject> _flashSpawned = new();
    private Material _matFlashBorder;
    private Material _matFlashFill;
    private float _flashEndTime = 0f;
    private const float FlashDuration = 0.85f;

    private Material _matSelectFill;
    private Material _matSelectBorder;
    private Material _matCornerA;
    private Material _matRecycleBorder;
    private Material _matRecycleFill;
    private Material _matRecycleSafe;
    private Material _matTerraformRaiseBorder;
    private Material _matTerraformRaiseFill;
    private Material _matTerraformLowerBorder;
    private Material _matTerraformLowerFill;
    private Material _matTerraformSideBorder;
    private Material _matTerraformSideFill;
    private Material _matPasteBorderOk;
    private Material _matPasteBorderWarn;
    private Material _matTileValid;
    private Material _matTileBlocked;
    private Material _matTileEmpty;
    private Material _matGhostValid;
    private Material _matGhostBlocked;

    private bool _materialsReady = false;

    public void Clear()
    {
        for (int i = 0; i < _spawned.Count; i++)
        {
            if (_spawned[i] != null)
            {
                UnityEngine.Object.Destroy(_spawned[i]);
            }
        }
        _spawned.Clear();

        // Belt-and-suspenders: destroy any stray children under _root so no ghost can ever linger across rotations
        if (_root != null)
        {
            var tr = _root.transform;
            for (int i = tr.childCount - 1; i >= 0; i--)
            {
                var child = tr.GetChild(i);
                if (child != null && child.gameObject != null)
                {
                    UnityEngine.Object.Destroy(child.gameObject);
                }
            }
        }
    }

    public void ClearFlash()
    {
        for (int i = 0; i < _flashSpawned.Count; i++)
        {
            if (_flashSpawned[i] != null)
            {
                UnityEngine.Object.Destroy(_flashSpawned[i]);
            }
        }
        _flashSpawned.Clear();
        _flashEndTime = 0f;
    }

    public void DestroyAll()
    {
        Clear();
        ClearFlash();
        if (_root != null)
        {
            UnityEngine.Object.Destroy(_root);
            _root = null;
        }
        if (_flashRoot != null)
        {
            UnityEngine.Object.Destroy(_flashRoot);
            _flashRoot = null;
        }
    }

    public void TickFlash()
    {
        if (_flashEndTime <= 0f) return;

        float remaining = _flashEndTime - Time.unscaledTime;
        if (remaining <= 0f)
        {
            ClearFlash();
            return;
        }

        float t = Mathf.Clamp01(remaining / FlashDuration);
        if (_matFlashBorder != null)
        {
            _matFlashBorder.color = new Color(0.25f, 1.0f, 0.55f, 0.95f * t);
        }
        if (_matFlashFill != null)
        {
            _matFlashFill.color = new Color(0.35f, 1.0f, 0.65f, 0.45f * t);
        }
    }

    private void EnsureRootAndMaterials()
    {
        if (_root == null)
        {
            _root = new GameObject("UnlockHelper_BlueprintPreview");
        }
        if (_flashRoot == null)
        {
            _flashRoot = new GameObject("UnlockHelper_BlueprintFlash");
        }

        if (_materialsReady && _matSelectBorder != null) return;

        Material baseMat = TryGetGamePreviewMaterial();

        // Bright electric blue dashed perimeter + soft blue fill for selection
        _matSelectBorder = CreateTranslucentMaterial(baseMat, new Color(0.10f, 0.72f, 1.0f, 0.96f));
        _matSelectFill = CreateTranslucentMaterial(baseMat, new Color(0.12f, 0.65f, 1.0f, 0.22f));
        _matCornerA = CreateTranslucentMaterial(baseMat, new Color(0.20f, 0.90f, 1.0f, 0.98f));

        // Red dashed perimeter + translucent red fill for rectangular Recycle mode
        _matRecycleBorder = CreateTranslucentMaterial(baseMat, new Color(1.0f, 0.22f, 0.20f, 0.96f));
        _matRecycleFill = CreateTranslucentMaterial(baseMat, new Color(0.95f, 0.20f, 0.18f, 0.36f));
        _matRecycleSafe = CreateTranslucentMaterial(baseMat, new Color(0.60f, 0.66f, 0.72f, 0.18f));

        // Color-coded Area Terraform preview materials (Green=Raise, Orange=Lower, Purple=Side)
        _matTerraformRaiseBorder = CreateTranslucentMaterial(baseMat, new Color(0.18f, 0.96f, 0.48f, 0.96f));
        _matTerraformRaiseFill = CreateTranslucentMaterial(baseMat, new Color(0.16f, 0.88f, 0.42f, 0.30f));
        _matTerraformLowerBorder = CreateTranslucentMaterial(baseMat, new Color(1.00f, 0.58f, 0.12f, 0.96f));
        _matTerraformLowerFill = CreateTranslucentMaterial(baseMat, new Color(0.98f, 0.52f, 0.10f, 0.32f));
        _matTerraformSideBorder = CreateTranslucentMaterial(baseMat, new Color(0.72f, 0.40f, 1.00f, 0.96f));
        _matTerraformSideFill = CreateTranslucentMaterial(baseMat, new Color(0.66f, 0.34f, 0.96f, 0.30f));

        // Save confirmation flash (emerald green / bright glow)
        _matFlashBorder = CreateTranslucentMaterial(baseMat, new Color(0.25f, 1.0f, 0.55f, 0.95f));
        _matFlashFill = CreateTranslucentMaterial(baseMat, new Color(0.35f, 1.0f, 0.65f, 0.45f));

        // Paste preview materials
        _matPasteBorderOk = CreateTranslucentMaterial(baseMat, new Color(0.18f, 0.95f, 0.42f, 0.94f));
        _matPasteBorderWarn = CreateTranslucentMaterial(baseMat, new Color(1.0f, 0.58f, 0.16f, 0.94f));
        _matTileValid = CreateTranslucentMaterial(baseMat, new Color(0.20f, 0.90f, 0.35f, 0.26f));
        _matTileBlocked = CreateTranslucentMaterial(baseMat, new Color(0.95f, 0.22f, 0.22f, 0.42f));
        _matTileEmpty = CreateTranslucentMaterial(baseMat, new Color(0.55f, 0.78f, 0.95f, 0.14f));
        _matGhostValid = CreateTranslucentMaterial(baseMat, new Color(0.30f, 0.95f, 0.48f, 0.62f));
        _matGhostBlocked = CreateTranslucentMaterial(baseMat, new Color(1.0f, 0.28f, 0.28f, 0.66f));

        _materialsReady = true;
    }

    private static Material TryGetGamePreviewMaterial()
    {
        try
        {
            var st = UnityEngine.Object.FindObjectOfType<SelectedTiles>();
            if (st != null && st.Definition != null)
            {
                if (st.Definition.PreviewMaterial != null) return st.Definition.PreviewMaterial;
                if (st.Definition.BorderMaterial != null) return st.Definition.BorderMaterial;
            }
        }
        catch { }

        return null;
    }

    private static Material CreateTranslucentMaterial(Material baseMat, Color color)
    {
        try
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Unlit/Transparent");
            if (shader == null) shader = Shader.Find("Hidden/Internal-Colored");

            Material mat = shader != null
                ? new Material(shader)
                : (baseMat != null ? new Material(baseMat) : new Material(Shader.Find("Standard")));

            mat.color = color;
            mat.renderQueue = 3100;
            mat.hideFlags = HideFlags.HideAndDontSave;
            return mat;
        }
        catch
        {
            var fallback = baseMat != null ? new Material(baseMat) : new Material(Shader.Find("Standard"));
            fallback.color = color;
            fallback.hideFlags = HideFlags.HideAndDontSave;
            return fallback;
        }
    }

    /// <summary>
    /// Draws a bright blue dashed perimeter around the selected rectangle [cornerA..cornerB],
    /// starting as a blue dashed square on the first vertex and expanding as the player walks.
    /// </summary>
    public void RenderSelection(FarmData farm, FarmTileId cornerA, FarmTileId cornerB)
    {
        Clear();
        if (farm == null) return;

        EnsureRootAndMaterials();

        int minX = Math.Min(cornerA._TileX, cornerB._TileX);
        int maxX = Math.Max(cornerA._TileX, cornerB._TileX);
        int minY = Math.Min(cornerA._TileY, cornerB._TileY);
        int maxY = Math.Max(cornerA._TileY, cornerB._TileY);

        if (maxX - minX + 1 > AreaBlueprint.MaxSelectionSpan) maxX = minX + AreaBlueprint.MaxSelectionSpan - 1;
        if (maxY - minY + 1 > AreaBlueprint.MaxSelectionSpan) maxY = minY + AreaBlueprint.MaxSelectionSpan - 1;

        GetTileAxes(farm, cornerA, out Vector3 axisX, out Vector3 axisY, out float tileSize);

        // Soft blue interior highlight on each tile
        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                var id = new FarmTileId((short)x, (short)y);
                var tile = AreaBlueprint.SafeGetTile(farm, id);
                if (tile == null) continue;

                SpawnCube(_root, _spawned,
                    tile.WorldPosition + new Vector3(0f, 0.06f, 0f),
                    new Vector3(tileSize * 0.96f, 0.05f, tileSize * 0.96f),
                    Quaternion.identity,
                    _matSelectFill);
            }
        }

        // Crisp electric-blue dashed perimeter along all 4 outer sides of the rectangle
        DrawDashedPerimeter(_root, _spawned, farm, minX, maxX, minY, maxY, axisX, axisY, tileSize, _matSelectBorder, 0.13f, 0.16f);

        // Extra visible bright corner marker on the first vertex (Corner A)
        var tileA = AreaBlueprint.SafeGetTile(farm, cornerA);
        if (tileA != null)
        {
            SpawnCube(_root, _spawned,
                tileA.WorldPosition + new Vector3(0f, 0.35f, 0f),
                new Vector3(tileSize * 0.22f, 0.65f, tileSize * 0.22f),
                Quaternion.identity,
                _matCornerA);
        }
    }

    /// <summary>
    /// Plays a brief bright green visual confirmation flash over the exact area that was just copied/saved.
    /// </summary>
    public void TriggerSavedFlash(FarmData farm, FarmTileId cornerA, FarmTileId cornerB)
    {
        ClearFlash();
        if (farm == null) return;

        EnsureRootAndMaterials();

        int minX = Math.Min(cornerA._TileX, cornerB._TileX);
        int maxX = Math.Max(cornerA._TileX, cornerB._TileX);
        int minY = Math.Min(cornerA._TileY, cornerB._TileY);
        int maxY = Math.Max(cornerA._TileY, cornerB._TileY);

        if (maxX - minX + 1 > AreaBlueprint.MaxSelectionSpan) maxX = minX + AreaBlueprint.MaxSelectionSpan - 1;
        if (maxY - minY + 1 > AreaBlueprint.MaxSelectionSpan) maxY = minY + AreaBlueprint.MaxSelectionSpan - 1;

        GetTileAxes(farm, cornerA, out Vector3 axisX, out Vector3 axisY, out float tileSize);

        _matFlashBorder.color = new Color(0.25f, 1.0f, 0.55f, 0.95f);
        _matFlashFill.color = new Color(0.35f, 1.0f, 0.65f, 0.45f);

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                var tile = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)x, (short)y));
                if (tile == null) continue;

                SpawnCube(_flashRoot, _flashSpawned,
                    tile.WorldPosition + new Vector3(0f, 0.18f, 0f),
                    new Vector3(tileSize * 0.96f, 0.24f, tileSize * 0.96f),
                    Quaternion.identity,
                    _matFlashFill);
            }
        }

        DrawDashedPerimeter(_flashRoot, _flashSpawned, farm, minX, maxX, minY, maxY, axisX, axisY, tileSize, _matFlashBorder, 0.22f, 0.22f);
        _flashEndTime = Time.unscaledTime + FlashDuration;
    }

    public void RenderPastePreview(FarmData farm, AreaBlueprint bp, PasteEvaluation eval, FarmTileId originTile, int rotSteps, PasteOptions options)
    {
        Clear();
        if (farm == null || bp == null || eval == null) return;

        EnsureRootAndMaterials();

        GetTileAxes(farm, originTile, out Vector3 axisX, out Vector3 axisY, out float tileSize);

        // 0. Crisp dashed outer perimeter around the entire paste area
        int minX = originTile._TileX;
        int maxX = originTile._TileX + eval.RotatedWidth - 1;
        int minY = originTile._TileY;
        int maxY = originTile._TileY + eval.RotatedHeight - 1;
        Material perimeterMat = eval.BlockedCount == 0 ? _matPasteBorderOk : _matPasteBorderWarn;
        DrawDashedPerimeter(_root, _spawned, farm, minX, maxX, minY, maxY, axisX, axisY, tileSize, perimeterMat, 0.14f, 0.16f);

        // 1. Colored ground pads for every tile in the footprint
        for (int dx = 0; dx < eval.RotatedWidth; dx++)
        {
            for (int dy = 0; dy < eval.RotatedHeight; dy++)
            {
                var destId = new FarmTileId((short)(originTile._TileX + dx), (short)(originTile._TileY + dy));
                var destTile = AreaBlueprint.SafeGetTile(farm, destId);
                if (destTile == null) continue;

                eval.TileStatuses.TryGetValue((dx, dy), out var status);
                Material padMat = status switch
                {
                    PasteEvaluation.TileStatus.Valid => _matTileValid,
                    PasteEvaluation.TileStatus.Blocked => _matTileBlocked,
                    _ => _matTileEmpty
                };

                SpawnCube(_root, _spawned,
                    destTile.WorldPosition + new Vector3(0f, 0.06f, 0f),
                    new Vector3(tileSize * 0.92f, 0.05f, tileSize * 0.92f),
                    Quaternion.identity,
                    padMat);
            }
        }

        // 2. 3D ghost models for single-tile items and tile mods (sprinklers)
        for (int i = 0; i < eval.EvaluatedTiles.Count; i++)
        {
            var (entry, _, _, destId, contentValid, modValid) = eval.EvaluatedTiles[i];
            var destTile = AreaBlueprint.SafeGetTile(farm, destId);
            if (destTile == null) continue;

            if (entry.ContentDef != null)
            {
                Material ghostMat = contentValid ? _matGhostValid : _matGhostBlocked;
                SpawnItemGhost(entry.ContentDef, destTile.WorldPosition, Quaternion.identity, tileSize, entry.ContentCategory, ghostMat);
            }

            if (options.IncludeTileMods && entry.TileModDef != null)
            {
                Material modMat = modValid ? _matGhostValid : _matGhostBlocked;
                if (!TrySpawnPrefabGhost(entry.TileModDef, destTile.WorldPosition, Quaternion.identity, modMat))
                {
                    SpawnCube(_root, _spawned,
                        destTile.WorldPosition + new Vector3(0f, 0.45f, 0f),
                        new Vector3(tileSize * 0.24f, 0.70f, tileSize * 0.24f),
                        Quaternion.identity, modMat);
                }
            }
        }

        // 3. 3D ghost models for Buildings & Decorations (lamp posts, etc.)
        for (int i = 0; i < eval.EvaluatedBuildings.Count; i++)
        {
            var (b, bOriginId, bRot, valid) = eval.EvaluatedBuildings[i];
            Material ghostMat = valid ? _matGhostValid : _matGhostBlocked;

            Vector3 centerPos;
            try
            {
                centerPos = farm.GetBuildingCenterPosition(b.Definition, bOriginId, bRot);
            }
            catch
            {
                var ot = AreaBlueprint.SafeGetTile(farm, bOriginId);
                centerPos = ot != null ? ot.WorldPosition : Vector3.zero;
            }

            // In FT2, Building.Rotation increments CCW (-90° around Unity +Y)
            Quaternion qRot = Quaternion.Euler(0f, -bRot * 90f, 0f);
            if (!TrySpawnPrefabGhost(b.Definition, centerPos, qRot, ghostMat))
            {
                float bw = Math.Max(1, b.Definition.Size.x) * tileSize * 0.65f;
                float bh = Math.Max(1, b.Definition.Size.y) * tileSize * 0.65f;
                SpawnCube(_root, _spawned, centerPos + new Vector3(0f, 0.9f, 0f), new Vector3(bw, 1.6f, bh), qRot, ghostMat);
            }
        }

        // 4. 3D ghost bars for Fences along exact tile borders derived from BorderHelper.GetBorderOffset
        if (options.IncludeFences)
        {
            Vector3 dirX = axisX.normalized;
            Vector3 dirY = axisY.normalized;
            Quaternion rotAlongX = Quaternion.LookRotation(dirY, Vector3.up);
            Quaternion rotAlongY = Quaternion.LookRotation(dirX, Vector3.up);

            for (int i = 0; i < eval.EvaluatedFences.Count; i++)
            {
                var (f, destId, rotBorder, valid) = eval.EvaluatedFences[i];
                var destTile = AreaBlueprint.SafeGetTile(farm, destId);
                if (destTile == null) continue;

                Material fMat = valid ? _matGhostValid : _matGhostBlocked;

                var bOff = BorderHelper.GetBorderOffset(rotBorder);
                Vector3 edgeOffset = axisX * (bOff.x * 0.5f) + axisY * (bOff.y * 0.5f);
                // Top/Bottom borders have bOff.y != 0 and run along axisX; Left/Right have bOff.x != 0 and run along axisY
                bool edgeRunsAlongX = bOff.y != 0;

                Quaternion qRot = edgeRunsAlongX ? rotAlongX : rotAlongY;
                Vector3 fallbackScale = new Vector3(tileSize * 0.96f, 0.55f, 0.16f);

                Vector3 worldEdgePos = destTile.WorldPosition + edgeOffset;
                if (!TrySpawnPrefabGhost(f.Definition, worldEdgePos, qRot, fMat))
                {
                    SpawnCube(_root, _spawned, worldEdgePos + new Vector3(0f, 0.35f, 0f), fallbackScale, qRot, fMat);
                }
            }
        }
    }

    public void RenderRecycleSelection(FarmData farm, FarmTileId cornerA, FarmTileId cornerB, HashSet<int> recyclableTileHashes)
    {
        Clear();
        if (farm == null) return;

        EnsureRootAndMaterials();

        int minX = Math.Min(cornerA._TileX, cornerB._TileX);
        int maxX = Math.Max(cornerA._TileX, cornerB._TileX);
        int minY = Math.Min(cornerA._TileY, cornerB._TileY);
        int maxY = Math.Max(cornerA._TileY, cornerB._TileY);

        if (maxX - minX + 1 > AreaBlueprint.MaxSelectionSpan) maxX = minX + AreaBlueprint.MaxSelectionSpan - 1;
        if (maxY - minY + 1 > AreaBlueprint.MaxSelectionSpan) maxY = minY + AreaBlueprint.MaxSelectionSpan - 1;

        GetTileAxes(farm, cornerA, out Vector3 axisX, out Vector3 axisY, out float tileSize);

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                var id = new FarmTileId((short)x, (short)y);
                var tile = AreaBlueprint.SafeGetTile(farm, id);
                if (tile == null) continue;

                bool hasRecyclable = recyclableTileHashes == null || recyclableTileHashes.Contains(id.EncodeToInt);
                SpawnCube(_root, _spawned,
                    tile.WorldPosition + new Vector3(0f, 0.08f, 0f),
                    new Vector3(tileSize * 0.94f, 0.06f, tileSize * 0.94f),
                    Quaternion.identity,
                    hasRecyclable ? _matRecycleFill : _matRecycleSafe);
            }
        }

        DrawDashedPerimeter(_root, _spawned, farm, minX, maxX, minY, maxY, axisX, axisY, tileSize, _matRecycleBorder, 0.14f, 0.16f);
    }

    public void RenderTerraformSelection(
        FarmData farm,
        FarmTileId cornerA,
        FarmTileId cornerB,
        TerraformPreviewStyle style,
        HashSet<int> validTileHashes)
    {
        Clear();
        if (farm == null) return;

        EnsureRootAndMaterials();

        int minX = Math.Min(cornerA._TileX, cornerB._TileX);
        int maxX = Math.Max(cornerA._TileX, cornerB._TileX);
        int minY = Math.Min(cornerA._TileY, cornerB._TileY);
        int maxY = Math.Max(cornerA._TileY, cornerB._TileY);

        if (maxX - minX + 1 > AreaBlueprint.MaxSelectionSpan) maxX = minX + AreaBlueprint.MaxSelectionSpan - 1;
        if (maxY - minY + 1 > AreaBlueprint.MaxSelectionSpan) maxY = minY + AreaBlueprint.MaxSelectionSpan - 1;

        GetTileAxes(farm, cornerA, out Vector3 axisX, out Vector3 axisY, out float tileSize);

        Material borderMat;
        Material validFillMat;
        switch (style)
        {
            case TerraformPreviewStyle.Lower:
                borderMat = _matTerraformLowerBorder;
                validFillMat = _matTerraformLowerFill;
                break;
            case TerraformPreviewStyle.Side:
                borderMat = _matTerraformSideBorder;
                validFillMat = _matTerraformSideFill;
                break;
            default:
                borderMat = _matTerraformRaiseBorder;
                validFillMat = _matTerraformRaiseFill;
                break;
        }

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                var id = new FarmTileId((short)x, (short)y);
                var tile = AreaBlueprint.SafeGetTile(farm, id);
                if (tile == null) continue;

                bool valid = validTileHashes == null || validTileHashes.Contains(id.EncodeToInt);
                SpawnCube(_root, _spawned,
                    tile.WorldPosition + new Vector3(0f, 0.08f, 0f),
                    new Vector3(tileSize * 0.94f, 0.06f, tileSize * 0.94f),
                    Quaternion.identity,
                    valid ? validFillMat : _matTileBlocked);
            }
        }

        DrawDashedPerimeter(_root, _spawned, farm, minX, maxX, minY, maxY, axisX, axisY, tileSize, borderMat, 0.14f, 0.16f);

        // Corner A pillar marker
        var tileA = AreaBlueprint.SafeGetTile(farm, cornerA);
        if (tileA != null)
        {
            SpawnCube(_root, _spawned,
                tileA.WorldPosition + new Vector3(0f, 0.35f, 0f),
                new Vector3(tileSize * 0.22f, 0.65f, tileSize * 0.22f),
                Quaternion.identity,
                borderMat);
        }
    }

    private void DrawDashedPerimeter(
        GameObject parent,
        List<GameObject> list,
        FarmData farm,
        int minX, int maxX, int minY, int maxY,
        Vector3 axisX, Vector3 axisY, float tileSize,
        Material mat,
        float heightY,
        float thickness)
    {
        Vector3 halfX = axisX * 0.5f;
        Vector3 halfY = axisY * 0.5f;

        // 2 crisp dashes per tile side (matches the game's white dashed square style!)
        float dashLen = tileSize * 0.34f;
        float dashOffset = tileSize * 0.24f;
        Vector3 dirX = axisX.normalized;
        Vector3 dirY = axisY.normalized;
        Quaternion rotAlongX = Quaternion.LookRotation(dirY, Vector3.up);
        Quaternion rotAlongY = Quaternion.LookRotation(dirX, Vector3.up);

        // Top & Bottom edges
        for (int x = minX; x <= maxX; x++)
        {
            var topTile = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)x, (short)maxY));
            if (topTile != null)
            {
                Vector3 edgeCenter = topTile.WorldPosition + halfY + new Vector3(0f, heightY, 0f);
                SpawnCube(parent, list, edgeCenter - dirX * dashOffset, new Vector3(dashLen, 0.08f, thickness), rotAlongX, mat);
                SpawnCube(parent, list, edgeCenter + dirX * dashOffset, new Vector3(dashLen, 0.08f, thickness), rotAlongX, mat);
            }

            var botTile = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)x, (short)minY));
            if (botTile != null)
            {
                Vector3 edgeCenter = botTile.WorldPosition - halfY + new Vector3(0f, heightY, 0f);
                SpawnCube(parent, list, edgeCenter - dirX * dashOffset, new Vector3(dashLen, 0.08f, thickness), rotAlongX, mat);
                SpawnCube(parent, list, edgeCenter + dirX * dashOffset, new Vector3(dashLen, 0.08f, thickness), rotAlongX, mat);
            }
        }

        // Left & Right edges
        for (int y = minY; y <= maxY; y++)
        {
            var leftTile = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)minX, (short)y));
            if (leftTile != null)
            {
                Vector3 edgeCenter = leftTile.WorldPosition - halfX + new Vector3(0f, heightY, 0f);
                SpawnCube(parent, list, edgeCenter - dirY * dashOffset, new Vector3(dashLen, 0.08f, thickness), rotAlongY, mat);
                SpawnCube(parent, list, edgeCenter + dirY * dashOffset, new Vector3(dashLen, 0.08f, thickness), rotAlongY, mat);
            }

            var rightTile = AreaBlueprint.SafeGetTile(farm, new FarmTileId((short)maxX, (short)y));
            if (rightTile != null)
            {
                Vector3 edgeCenter = rightTile.WorldPosition + halfX + new Vector3(0f, heightY, 0f);
                SpawnCube(parent, list, edgeCenter - dirY * dashOffset, new Vector3(dashLen, 0.08f, thickness), rotAlongY, mat);
                SpawnCube(parent, list, edgeCenter + dirY * dashOffset, new Vector3(dashLen, 0.08f, thickness), rotAlongY, mat);
            }
        }
    }

    private void SpawnItemGhost(FarmItemDefinition def, Vector3 pos, Quaternion rot, float tileSize, FarmTileContentsType cat, Material ghostMat)
    {
        if (TrySpawnPrefabGhost(def, pos, rot, ghostMat)) return;

        Vector3 scale;
        float yOffset;
        switch (cat)
        {
            case FarmTileContentsType.Tree:
                scale = new Vector3(tileSize * 0.45f, 1.55f, tileSize * 0.45f);
                yOffset = 0.80f;
                break;
            case FarmTileContentsType.Animal:
                scale = new Vector3(tileSize * 0.52f, 0.72f, tileSize * 0.52f);
                yOffset = 0.40f;
                break;
            case FarmTileContentsType.Flower:
                scale = new Vector3(tileSize * 0.55f, 0.42f, tileSize * 0.55f);
                yOffset = 0.25f;
                break;
            case FarmTileContentsType.Road:
                scale = new Vector3(tileSize * 0.88f, 0.14f, tileSize * 0.88f);
                yOffset = 0.12f;
                break;
            case FarmTileContentsType.Pond:
                scale = new Vector3(tileSize * 0.84f, 0.20f, tileSize * 0.84f);
                yOffset = 0.14f;
                break;
            default:
                scale = new Vector3(tileSize * 0.62f, 0.48f, tileSize * 0.62f);
                yOffset = 0.28f;
                break;
        }

        SpawnCube(_root, _spawned, pos + new Vector3(0f, yOffset, 0f), scale, rot, ghostMat);
    }

    private bool TrySpawnPrefabGhost(FarmItemDefinition def, Vector3 pos, Quaternion rot, Material ghostMat)
    {
        if (def == null) return false;

        try
        {
            var prefab = def.GetPreviewPrefab();
            if (prefab == null) return false;

            var go = UnityEngine.Object.Instantiate(prefab, pos, rot, _root.transform);
            if (go == null) return false;

            var cols = go.GetComponentsInChildren<Collider>(true);
            if (cols != null)
            {
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null) UnityEngine.Object.Destroy(cols[i]);
                }
            }

            var rends = go.GetComponentsInChildren<Renderer>(true);
            if (rends != null && rends.Length > 0)
            {
                for (int i = 0; i < rends.Length; i++)
                {
                    var r = rends[i];
                    if (r == null) continue;
                    var existing = r.sharedMaterials;
                    if (existing != null && existing.Length > 1)
                    {
                        var mats = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Material>(existing.Length);
                        for (int m = 0; m < existing.Length; m++) mats[m] = ghostMat;
                        r.sharedMaterials = mats;
                    }
                    else
                    {
                        r.sharedMaterial = ghostMat;
                    }
                }
            }

            _spawned.Add(go);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void SpawnCube(GameObject parent, List<GameObject> list, Vector3 pos, Vector3 scale, Quaternion rot, Material mat)
    {
        var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.transform.SetParent(parent.transform, false);
        cube.transform.position = pos;
        cube.transform.rotation = rot;
        cube.transform.localScale = scale;

        var col = cube.GetComponent<Collider>();
        if (col != null) UnityEngine.Object.Destroy(col);

        var rend = cube.GetComponent<Renderer>();
        if (rend != null) rend.sharedMaterial = mat;

        list.Add(cube);
    }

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
}
