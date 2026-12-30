using System;
using System.Collections.Generic;
using Logic;
using Logic.Definition;
using Logic.Farm;
using Logic.Farm.Buildings;
using Logic.Farm.Contents;

namespace UnlockHelper;

public sealed class BlueprintTileEntry
{
    public int Dx { get; set; }
    public int Dy { get; set; }
    public FarmItemDefinition ContentDef { get; set; }
    public FarmTileContentsType ContentCategory { get; set; }
    public TileModDefinition TileModDef { get; set; }
    public FarmFloorType FloorType { get; set; }
    public bool IsEmptyPlowed { get; set; }
}

public sealed class BlueprintBuildingEntry
{
    public BaseBuildingDefinition Definition { get; set; }
    public int Rotation { get; set; }
    public List<(int dx, int dy)> Footprint { get; } = new();
}

public sealed class BlueprintFenceEntry
{
    public int Dx { get; set; }
    public int Dy { get; set; }
    public Border Border { get; set; }
    public bool Flip { get; set; }
    public FenceDefinition Definition { get; set; }
}

public sealed class PasteOptions
{
    public bool IncludeTileMods = true;
    public bool IncludeFences = true;
    public bool IncludeFloors = true;
    public bool IncludeEmptyPlow = true;

    public int GetHash()
    {
        int h = 0;
        if (IncludeTileMods) h |= 1;
        if (IncludeFences) h |= 2;
        if (IncludeFloors) h |= 4;
        if (IncludeEmptyPlow) h |= 8;
        return h;
    }
}

public sealed class PasteEvaluation
{
    public enum TileStatus
    {
        Empty,
        Valid,
        Blocked
    }

    public int RotatedWidth { get; set; }
    public int RotatedHeight { get; set; }
    public Dictionary<(int dx, int dy), TileStatus> TileStatuses { get; } = new();
    public List<(BlueprintTileEntry entry, int rdx, int rdy, FarmTileId destId, bool contentValid, bool modValid)> EvaluatedTiles { get; } = new();
    public List<(BlueprintBuildingEntry entry, FarmTileId originId, int rot, bool valid)> EvaluatedBuildings { get; } = new();
    public List<(BlueprintFenceEntry entry, FarmTileId destId, Border rotBorder, bool valid)> EvaluatedFences { get; } = new();

    public int ReadyCount { get; set; }
    public int BlockedCount { get; set; }
    public long TotalCoins { get; set; }
    public long TotalBills { get; set; }
    public long TotalMedals { get; set; }
}

public sealed class AreaBlueprint
{
    public const int MaxSelectionSpan = 35;

    private static bool? _yIncreasesTowardTop;
    private static bool _gridOrientationLogged;

    public int Version { get; private set; }
    public string PresetName { get; set; }
    public int Width { get; private set; }
    public int Height { get; private set; }
    public List<BlueprintTileEntry> Tiles { get; } = new();
    public List<BlueprintBuildingEntry> Buildings { get; } = new();
    public List<BlueprintFenceEntry> Fences { get; } = new();

    public int CropCount { get; private set; }
    public int ModCount { get; private set; }
    public int BuildingCount => Buildings.Count;
    public int FenceCount => Fences.Count;
    public int TotalItemCount => CropCount + ModCount + BuildingCount + FenceCount;

    private static int _nextVersion = 1;

    internal static bool YIncreasesTowardTop()
    {
        if (_yIncreasesTowardTop.HasValue) return _yIncreasesTowardTop.Value;

        bool yUp = true;
        try
        {
            var topOff = BorderHelper.GetBorderOffset(Border.Top);
            yUp = topOff.y > 0;
            if (!_gridOrientationLogged)
            {
                _gridOrientationLogged = true;
                var rightOff = BorderHelper.GetBorderOffset(Border.Right);
                Plugin.Logger?.LogInfo($"AreaBlueprint: Grid offsets Top=({topOff.x},{topOff.y}), Right=({rightOff.x},{rightOff.y}) -> yUp={yUp}");
            }
        }
        catch { }

        _yIncreasesTowardTop = yUp;
        return yUp;
    }

    public static AreaBlueprint Capture(FarmData farm, FarmTileId cornerA, FarmTileId cornerB)
    {
        if (farm == null) return null;

        int minX = Math.Min(cornerA._TileX, cornerB._TileX);
        int maxX = Math.Max(cornerA._TileX, cornerB._TileX);
        int minY = Math.Min(cornerA._TileY, cornerB._TileY);
        int maxY = Math.Max(cornerA._TileY, cornerB._TileY);

        if (maxX - minX + 1 > MaxSelectionSpan) maxX = minX + MaxSelectionSpan - 1;
        if (maxY - minY + 1 > MaxSelectionSpan) maxY = minY + MaxSelectionSpan - 1;

        var bp = new AreaBlueprint
        {
            Version = _nextVersion++,
            Width = maxX - minX + 1,
            Height = maxY - minY + 1
        };

        var capturedBuildingIds = new HashSet<uint>();
        var capturedFenceKeys = new HashSet<long>();
        var allBorders = new[] { Border.Top, Border.Right, Border.Bottom, Border.Left };

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                int dx = x - minX;
                int dy = y - minY;
                var tileId = new FarmTileId((short)x, (short)y);
                FarmTile tile = SafeGetTile(farm, tileId);
                if (tile == null) continue;

                var entry = new BlueprintTileEntry
                {
                    Dx = dx,
                    Dy = dy,
                    FloorType = tile.FloorType
                };

                // 1. Tile contents
                var contents = tile.Contents;
                if (contents != null)
                {
                    var cat = contents.Category;
                    if (contents.IsBaseBuilding)
                    {
                        var bContents = contents.TryCast<BaseBuildingTileContents>();
                        var building = bContents?.BaseBuilding;
                        if (building != null &&
                            building.Definition != null &&
                            cat != FarmTileContentsType.InternalBuilding &&
                            cat != FarmTileContentsType.RoadShape &&
                            capturedBuildingIds.Add(building.Id))
                        {
                            var bTiles = new Il2CppSystem.Collections.Generic.List<FarmTileId>();
                            building.GetBuildingTiles(bTiles);

                            bool allInsideSelection = true;
                            var footprint = new List<(int dx, int dy)>();

                            if (bTiles.Count > 0)
                            {
                                for (int bi = 0; bi < bTiles.Count; bi++)
                                {
                                    var bt = bTiles[bi];
                                    int bdx = bt._TileX - minX;
                                    int bdy = bt._TileY - minY;
                                    if (bdx < 0 || bdx >= bp.Width || bdy < 0 || bdy >= bp.Height)
                                    {
                                        allInsideSelection = false;
                                        break;
                                    }
                                    footprint.Add((bdx, bdy));
                                }
                            }
                            else
                            {
                                var bl = building.BottomLeftTile;
                                int bdx = bl._TileX - minX;
                                int bdy = bl._TileY - minY;
                                if (bdx < 0 || bdx >= bp.Width || bdy < 0 || bdy >= bp.Height)
                                {
                                    allInsideSelection = false;
                                }
                                else
                                {
                                    footprint.Add((bdx, bdy));
                                }
                            }

                            // Only include buildings completely inside the selection so rotation never produces out-of-bounds/duplicate offsets
                            if (allInsideSelection && footprint.Count > 0)
                            {
                                var bEntry = new BlueprintBuildingEntry
                                {
                                    Definition = building.Definition,
                                    Rotation = ((building.Rotation % 4) + 4) % 4
                                };
                                bEntry.Footprint.AddRange(footprint);
                                bp.Buildings.Add(bEntry);
                            }
                        }
                    }
                    else if (cat == FarmTileContentsType.Crop ||
                             cat == FarmTileContentsType.Herb ||
                             cat == FarmTileContentsType.Tree ||
                             cat == FarmTileContentsType.Flower ||
                             cat == FarmTileContentsType.Animal ||
                             cat == FarmTileContentsType.Pond ||
                             cat == FarmTileContentsType.Road)
                    {
                        var def = contents.ShopItemDefinition;
                        if (def != null)
                        {
                            entry.ContentDef = def;
                            entry.ContentCategory = cat;
                            bp.CropCount++;
                        }
                    }
                }
                else if (tile.TileState == FarmTileState.Plow)
                {
                    entry.IsEmptyPlowed = true;
                }

                // 2. Tile Mod (Sprinklers, etc.)
                var mod = tile.TileMod;
                if (mod != null && mod.Definition != null)
                {
                    entry.TileModDef = mod.Definition;
                    bp.ModCount++;
                }

                bp.Tiles.Add(entry);

                // 3. Fences on all 4 borders of this tile (deduplicated by canonical fencePos + orientation)
                for (int bi = 0; bi < allBorders.Length; bi++)
                {
                    var border = allBorders[bi];
                    try
                    {
                        var fence = farm.GetFence(tileId, border);
                        if (fence == null || fence.Definition == null) continue;

                        long key = ((long)fence.TileId.EncodeToInt << 4) | (long)fence.Orientation;
                        if (!capturedFenceKeys.Add(key)) continue;

                        bp.Fences.Add(new BlueprintFenceEntry
                        {
                            Dx = dx,
                            Dy = dy,
                            Border = border,
                            Flip = fence.Flip,
                            Definition = fence.Definition
                        });
                    }
                    catch { }
                }
            }
        }

        return bp;
    }

    public BlueprintPresetData ToPresetData(string name)
    {
        var data = new BlueprintPresetData
        {
            Name = name,
            Width = Width,
            Height = Height,
            SavedAtUtc = DateTime.UtcNow.ToString("O")
        };

        for (int i = 0; i < Tiles.Count; i++)
        {
            var t = Tiles[i];
            if (t.ContentDef == null &&
                t.TileModDef == null &&
                !t.IsEmptyPlowed &&
                (t.FloorType == FarmFloorType.Grass || t.FloorType == FarmFloorType.Invalid))
            {
                continue;
            }

            data.Tiles.Add(new PresetTileDto
            {
                Dx = t.Dx,
                Dy = t.Dy,
                ContentId = t.ContentDef?.Id,
                ContentCategory = (int)t.ContentCategory,
                TileModId = t.TileModDef?.Id,
                FloorType = (int)t.FloorType,
                IsEmptyPlowed = t.IsEmptyPlowed
            });
        }

        for (int i = 0; i < Buildings.Count; i++)
        {
            var b = Buildings[i];
            if (b.Definition == null) continue;
            var dto = new PresetBuildingDto
            {
                ItemId = b.Definition.Id,
                Rotation = b.Rotation
            };
            for (int f = 0; f < b.Footprint.Count; f++)
            {
                dto.FootprintX.Add(b.Footprint[f].dx);
                dto.FootprintY.Add(b.Footprint[f].dy);
            }
            data.Buildings.Add(dto);
        }

        for (int i = 0; i < Fences.Count; i++)
        {
            var f = Fences[i];
            if (f.Definition == null) continue;
            data.Fences.Add(new PresetFenceDto
            {
                Dx = f.Dx,
                Dy = f.Dy,
                Border = (int)f.Border,
                Flip = f.Flip,
                ItemId = f.Definition.Id
            });
        }

        return data;
    }

    public static AreaBlueprint FromPresetData(BlueprintPresetData data)
    {
        if (data == null || data.Width <= 0 || data.Height <= 0) return null;

        var bp = new AreaBlueprint
        {
            Version = _nextVersion++,
            PresetName = data.Name,
            Width = Math.Min(data.Width, MaxSelectionSpan),
            Height = Math.Min(data.Height, MaxSelectionSpan)
        };

        if (data.Tiles != null)
        {
            for (int i = 0; i < data.Tiles.Count; i++)
            {
                var dto = data.Tiles[i];
                if (dto.Dx < 0 || dto.Dx >= bp.Width || dto.Dy < 0 || dto.Dy >= bp.Height) continue;

                FarmItemDefinition contentDef = null;
                if (!string.IsNullOrEmpty(dto.ContentId))
                {
                    try { contentDef = ItemManager.GetFarmItem(dto.ContentId); } catch { }
                }

                TileModDefinition modDef = null;
                if (!string.IsNullOrEmpty(dto.TileModId))
                {
                    try
                    {
                        var fi = ItemManager.GetFarmItem(dto.TileModId);
                        modDef = fi?.TryCast<TileModDefinition>();
                    }
                    catch { }
                }

                var entry = new BlueprintTileEntry
                {
                    Dx = dto.Dx,
                    Dy = dto.Dy,
                    ContentDef = contentDef,
                    ContentCategory = (FarmTileContentsType)dto.ContentCategory,
                    TileModDef = modDef,
                    FloorType = (FarmFloorType)dto.FloorType,
                    IsEmptyPlowed = dto.IsEmptyPlowed
                };

                if (contentDef != null) bp.CropCount++;
                if (modDef != null) bp.ModCount++;
                bp.Tiles.Add(entry);
            }
        }

        if (data.Buildings != null)
        {
            for (int i = 0; i < data.Buildings.Count; i++)
            {
                var dto = data.Buildings[i];
                if (string.IsNullOrEmpty(dto.ItemId)) continue;

                BaseBuildingDefinition bDef = null;
                try
                {
                    var fi = ItemManager.GetFarmItem(dto.ItemId);
                    bDef = fi?.TryCast<BaseBuildingDefinition>();
                }
                catch { }
                if (bDef == null) continue;

                var bEntry = new BlueprintBuildingEntry
                {
                    Definition = bDef,
                    Rotation = ((dto.Rotation % 4) + 4) % 4
                };

                int fpCount = Math.Min(dto.FootprintX?.Count ?? 0, dto.FootprintY?.Count ?? 0);
                for (int f = 0; f < fpCount; f++)
                {
                    bEntry.Footprint.Add((dto.FootprintX[f], dto.FootprintY[f]));
                }

                if (bEntry.Footprint.Count > 0)
                {
                    bp.Buildings.Add(bEntry);
                }
            }
        }

        if (data.Fences != null)
        {
            for (int i = 0; i < data.Fences.Count; i++)
            {
                var dto = data.Fences[i];
                if (string.IsNullOrEmpty(dto.ItemId)) continue;

                FenceDefinition fDef = null;
                try
                {
                    var fi = ItemManager.GetFarmItem(dto.ItemId);
                    fDef = fi?.TryCast<FenceDefinition>();
                }
                catch { }
                if (fDef == null) continue;

                bp.Fences.Add(new BlueprintFenceEntry
                {
                    Dx = dto.Dx,
                    Dy = dto.Dy,
                    Border = (Border)dto.Border,
                    Flip = dto.Flip,
                    Definition = fDef
                });
            }
        }

        return bp;
    }

    /// <summary>
    /// Rotates a blueprint-local coordinate clockwise by rotSteps*90 degrees,
    /// dynamically matching Farm Together 2's actual Border.Top Y direction.
    /// </summary>
    public (int rdx, int rdy) RotateCoord(int dx, int dy, int rotSteps)
    {
        int r = ((rotSteps % 4) + 4) % 4;
        if (r == 0) return (dx, dy);
        if (r == 2) return (Width - 1 - dx, Height - 1 - dy);

        bool yUp = YIncreasesTowardTop();
        if (yUp)
        {
            // +Y = Top, +X = Right => CW maps (0,+1)->(+1,0) => (dy, W-1-dx)
            return r == 1 ? (dy, Width - 1 - dx) : (Height - 1 - dy, dx);
        }
        else
        {
            // -Y = Top, +X = Right => CW maps (0,-1)->(+1,0) => (H-1-dy, dx)
            return r == 1 ? (Height - 1 - dy, dx) : (dy, Width - 1 - dx);
        }
    }

    public (int rw, int rh) GetRotatedSize(int rotSteps)
    {
        int r = ((rotSteps % 4) + 4) % 4;
        return (r == 1 || r == 3) ? (Height, Width) : (Width, Height);
    }

    public static Border RotateBorder(Border border, int rotSteps)
    {
        int r = ((rotSteps % 4) + 4) % 4;
        if (r == 0) return border;

        try
        {
            var off = BorderHelper.GetBorderOffset(border);
            int ox = off.x;
            int oy = off.y;
            bool yUp = YIncreasesTowardTop();

            int rox, roy;
            if (r == 2)
            {
                rox = -ox;
                roy = -oy;
            }
            else if ((r == 1 && yUp) || (r == 3 && !yUp))
            {
                // 90° CW when +Y is Top: (0,+1)->(+1,0), (+1,0)->(0,-1)
                rox = oy;
                roy = -ox;
            }
            else
            {
                // 90° CCW when +Y is Top (or 90° CW when -Y is Top)
                rox = -oy;
                roy = ox;
            }

            off.x = rox;
            off.y = roy;
            var mapped = BorderHelper.GetBorder(off);
            if (mapped.HasValue)
            {
                return mapped.Value;
            }
        }
        catch { }

        try
        {
            return BorderHelper.RotateCW(border, r);
        }
        catch
        {
            return (Border)(((int)border + r) % 4);
        }
    }

    /// <summary>
    /// Computes the exact rigid BottomLeftTile origin FarmTileId and target rotation for a building
    /// so that buildings NEVER drift or scatter as the player walks or pastes.
    /// Note: In Farm Together 2, Building.Rotation increments counter-clockwise (+1 = 90° CCW),
    /// so rotating CW by r steps corresponds to (b.Rotation - r + 4) % 4.
    /// </summary>
    private FarmTileId ResolveBuildingOrigin(
        BlueprintBuildingEntry b,
        FarmTileId pasteOrigin,
        int rotSteps,
        out int targetRot,
        out List<(int dx, int dy)> rotatedCells)
    {
        int r = ((rotSteps % 4) + 4) % 4;
        targetRot = (b.Rotation - r + 4) % 4;
        rotatedCells = new List<(int, int)>(b.Footprint.Count);

        int minDx = int.MaxValue;
        int minDy = int.MaxValue;

        for (int f = 0; f < b.Footprint.Count; f++)
        {
            var (rdx, rdy) = RotateCoord(b.Footprint[f].dx, b.Footprint[f].dy, r);
            rotatedCells.Add((rdx, rdy));
            if (rdx < minDx) minDx = rdx;
            if (rdy < minDy) minDy = rdy;
        }

        return new FarmTileId((short)(pasteOrigin._TileX + minDx), (short)(pasteOrigin._TileY + minDy));
    }

    public PasteEvaluation Evaluate(FarmData farm, Player player, FarmTileId originTile, int rotSteps, PasteOptions options)
    {
        var (rw, rh) = GetRotatedSize(rotSteps);
        var eval = new PasteEvaluation
        {
            RotatedWidth = rw,
            RotatedHeight = rh
        };

        if (farm == null || player == null) return eval;

        var tileHasItem = new HashSet<(int, int)>();
        var tileBlocked = new HashSet<(int, int)>();

        // 1. Evaluate single-tile contents & tile mods
        for (int i = 0; i < Tiles.Count; i++)
        {
            var entry = Tiles[i];
            var (rdx, rdy) = RotateCoord(entry.Dx, entry.Dy, rotSteps);
            var destId = new FarmTileId((short)(originTile._TileX + rdx), (short)(originTile._TileY + rdy));
            FarmTile destTile = SafeGetTile(farm, destId);

            bool contentValid = false;
            bool modValid = false;

            if (entry.ContentDef != null)
            {
                tileHasItem.Add((rdx, rdy));
                contentValid = CanPlaceSingleItem(farm, player, destId, destTile, entry.ContentDef, entry.ContentCategory);
                if (contentValid)
                {
                    eval.ReadyCount++;
                    AddPrice(farm, entry.ContentDef, eval);
                }
                else
                {
                    eval.BlockedCount++;
                    tileBlocked.Add((rdx, rdy));
                }
            }
            else if (options.IncludeEmptyPlow && entry.IsEmptyPlowed)
            {
                tileHasItem.Add((rdx, rdy));
                bool canPlow = false;
                try
                {
                    canPlow = destTile != null && destTile.IsUnlocked(out _) && (destTile.TileState == FarmTileState.Plow || destTile.CanPlow());
                }
                catch
                {
                    canPlow = false;
                }

                if (canPlow) eval.ReadyCount++;
                else
                {
                    eval.BlockedCount++;
                    tileBlocked.Add((rdx, rdy));
                }
            }

            if (options.IncludeTileMods && entry.TileModDef != null)
            {
                tileHasItem.Add((rdx, rdy));
                try
                {
                    modValid = destTile != null &&
                               destTile.IsUnlocked(out _) &&
                               destTile.TileMod == null &&
                               farm.CanBuy(player, entry.TileModDef, new Il2CppSystem.Nullable<FarmTileId>(destId), out _, out _, 1, FarmData.BuyCheckFlags.None) &&
                               destTile.CanPlaceMod(entry.TileModDef, WorkFlags.None, player, out _);
                }
                catch
                {
                    modValid = false;
                }

                if (modValid)
                {
                    eval.ReadyCount++;
                    AddPrice(farm, entry.TileModDef, eval);
                }
                else
                {
                    eval.BlockedCount++;
                    tileBlocked.Add((rdx, rdy));
                }
            }

            eval.EvaluatedTiles.Add((entry, rdx, rdy, destId, contentValid, modValid));
        }

        // 2. Evaluate Buildings & Decorations (with exact anchor resolution)
        for (int i = 0; i < Buildings.Count; i++)
        {
            var b = Buildings[i];
            var bOriginId = ResolveBuildingOrigin(b, originTile, rotSteps, out int bRot, out var rotCells);
            for (int c = 0; c < rotCells.Count; c++)
            {
                tileHasItem.Add(rotCells[c]);
            }

            FarmTile bOriginTile = SafeGetTile(farm, bOriginId);
            bool valid = false;
            try
            {
                valid = bOriginTile != null &&
                        farm.CanPlaceBuilding(b.Definition, bOriginId, bRot, out _) &&
                        farm.CanBuy(player, b.Definition, new Il2CppSystem.Nullable<FarmTileId>(bOriginId), out _, out _, 1, FarmData.BuyCheckFlags.None);
            }
            catch
            {
                valid = false;
            }

            if (valid)
            {
                eval.ReadyCount++;
                AddPrice(farm, b.Definition, eval);
            }
            else
            {
                eval.BlockedCount++;
                for (int c = 0; c < rotCells.Count; c++)
                {
                    tileBlocked.Add(rotCells[c]);
                }
            }

            eval.EvaluatedBuildings.Add((b, bOriginId, bRot, valid));
        }

        // 3. Evaluate Fences (deduplicated after rotation via FarmData.GetFencePos)
        if (options.IncludeFences)
        {
            var seenFenceKeys = new HashSet<long>();
            for (int i = 0; i < Fences.Count; i++)
            {
                var f = Fences[i];
                var (rdx, rdy) = RotateCoord(f.Dx, f.Dy, rotSteps);
                var destId = new FarmTileId((short)(originTile._TileX + rdx), (short)(originTile._TileY + rdy));
                var rotBorder = RotateBorder(f.Border, rotSteps);

                try
                {
                    FarmData.GetFencePos(destId, rotBorder, out var canonPos, out var orient);
                    long key = ((long)canonPos.EncodeToInt << 4) | (long)orient;
                    if (!seenFenceKeys.Add(key)) continue;
                }
                catch { }

                bool valid = false;
                try
                {
                    var safeTile = farm.GetFenceSafeTile(destId, rotBorder, out Border safeBorder);
                    if (safeTile == null)
                    {
                        safeTile = SafeGetTile(farm, destId);
                        safeBorder = rotBorder;
                    }

                    if (safeTile != null)
                    {
                        bool effectiveFlip = (safeBorder == rotBorder) ? f.Flip : !f.Flip;
                        int encodedBorder = BorderHelper.EncodeBorderFlip(safeBorder, effectiveFlip);
                        valid = farm.Work(player, false, safeTile, WorkType.Place, WorkFlags.None, out _, f.Definition, encodedBorder);
                    }

                    if (!valid && destId.IsFenceValid)
                    {
                        valid = farm.CanPlaceFence(destId, rotBorder, WorkFlags.None, f.Definition, player, out _) &&
                                farm.CanBuy(player, f.Definition, new Il2CppSystem.Nullable<FarmTileId>(destId), out _, out _, 1, FarmData.BuyCheckFlags.None);
                    }
                }
                catch
                {
                    valid = false;
                }

                if (valid)
                {
                    eval.ReadyCount++;
                    AddPrice(farm, f.Definition, eval);
                }
                else
                {
                    eval.BlockedCount++;
                }

                eval.EvaluatedFences.Add((f, destId, rotBorder, valid));
            }
        }

        // Build tile status map for footprint highlights
        for (int dx = 0; dx < rw; dx++)
        {
            for (int dy = 0; dy < rh; dy++)
            {
                var key = (dx, dy);
                if (tileBlocked.Contains(key))
                    eval.TileStatuses[key] = PasteEvaluation.TileStatus.Blocked;
                else if (tileHasItem.Contains(key))
                    eval.TileStatuses[key] = PasteEvaluation.TileStatus.Valid;
                else
                    eval.TileStatuses[key] = PasteEvaluation.TileStatus.Empty;
            }
        }

        return eval;
    }

    private sealed class PasteWorkBatch
    {
        public WorkType WorkType;
        public FarmItemDefinition Definition;
        public int Rotation;
        public WorkFlags Flags;
        public bool CountsTowardPlaced;
        public List<FarmTileId> TileIds;
    }

    private sealed class FencePasteEntry
    {
        public FarmTileId DestId;
        public Border RotBorder;
        public FarmTileId SafeTileId;
        public Border SafeBorder;
        public bool Flip;
        public int EncodedBorder;
        public FenceDefinition Definition;
    }

    public void ExecutePasteAsync(
        FarmData farm,
        LocalPlayer player,
        FarmTileId originTile,
        int rotSteps,
        PasteOptions options,
        Action<int, int, bool> onFinished)
    {
        if (farm == null || player == null)
        {
            onFinished?.Invoke(0, 0, false);
            return;
        }

        var batches = new List<PasteWorkBatch>(64);
        int preSkipped = 0;

        // Pass 1: Floors (grouped by FarmFloorDefinition)
        if (options.IncludeFloors)
        {
            var floorGroups = new Dictionary<int, (FarmItemDefinition def, List<FarmTileId> tiles)>();
            for (int i = 0; i < Tiles.Count; i++)
            {
                var entry = Tiles[i];
                if (entry.FloorType == FarmFloorType.Grass || entry.FloorType == FarmFloorType.Invalid) continue;

                var (rdx, rdy) = RotateCoord(entry.Dx, entry.Dy, rotSteps);
                var destId = new FarmTileId((short)(originTile._TileX + rdx), (short)(originTile._TileY + rdy));
                var destTile = SafeGetTile(farm, destId);
                if (destTile == null || destTile.FloorType == entry.FloorType) continue;

                FarmItemDefinition floorDef = null;
                try { floorDef = ItemManager.GetFarmFloor(entry.FloorType); } catch { }
                if (floorDef == null) continue;

                int key = floorDef.Hash;
                if (!floorGroups.TryGetValue(key, out var g))
                {
                    g = (floorDef, new List<FarmTileId>());
                    floorGroups[key] = g;
                }
                g.tiles.Add(destId);
            }

            foreach (var g in floorGroups.Values)
            {
                AppendChunkedBatches(batches, WorkType.Place, g.def, 0, WorkFlags.None, false, g.tiles, MultiplayerSyncQueue.MaxWorkTilesPerRpc);
            }
        }

        // Pass 2A: Plow tiles (both crop/herb targets and explicit empty plowed tiles)
        var plowForCrops = new List<FarmTileId>();
        var plowEmptyOnly = new List<FarmTileId>();
        var contentGroups = new Dictionary<int, (FarmItemDefinition def, List<FarmTileId> tiles)>();

        for (int i = 0; i < Tiles.Count; i++)
        {
            var entry = Tiles[i];
            var (rdx, rdy) = RotateCoord(entry.Dx, entry.Dy, rotSteps);
            var destId = new FarmTileId((short)(originTile._TileX + rdx), (short)(originTile._TileY + rdy));
            var destTile = SafeGetTile(farm, destId);

            if (entry.ContentDef != null)
            {
                if (destTile == null)
                {
                    preSkipped++;
                    continue;
                }

                if ((entry.ContentCategory == FarmTileContentsType.Crop ||
                     entry.ContentCategory == FarmTileContentsType.Herb) &&
                    destTile.TileState != FarmTileState.Plow &&
                    destTile.CanPlow())
                {
                    plowForCrops.Add(destId);
                }

                int key = entry.ContentDef.Hash;
                if (!contentGroups.TryGetValue(key, out var g))
                {
                    g = (entry.ContentDef, new List<FarmTileId>());
                    contentGroups[key] = g;
                }
                g.tiles.Add(destId);
            }
            else if (options.IncludeEmptyPlow && entry.IsEmptyPlowed)
            {
                if (destTile != null && destTile.TileState != FarmTileState.Plow && destTile.CanPlow())
                {
                    plowEmptyOnly.Add(destId);
                }
            }
        }

        AppendChunkedBatches(batches, WorkType.Plow, null, 0, WorkFlags.None, false, plowForCrops, MultiplayerSyncQueue.MaxWorkTilesPerRpc);
        AppendChunkedBatches(batches, WorkType.Plow, null, 0, WorkFlags.None, true, plowEmptyOnly, MultiplayerSyncQueue.MaxWorkTilesPerRpc);

        // Pass 2B: Single-tile contents (grouped by ContentDef)
        foreach (var g in contentGroups.Values)
        {
            AppendChunkedBatches(batches, WorkType.Place, g.def, 0, WorkFlags.None, true, g.tiles, MultiplayerSyncQueue.MaxWorkTilesPerRpc);
        }

        // Pass 3: Buildings & Decorations (grouped by Definition + rotation)
        var buildingGroups = new Dictionary<(int hash, int rot), (FarmItemDefinition def, int rot, List<FarmTileId> tiles)>();
        for (int i = 0; i < Buildings.Count; i++)
        {
            var b = Buildings[i];
            var bOriginId = ResolveBuildingOrigin(b, originTile, rotSteps, out int bRot, out _);
            var bOriginTile = SafeGetTile(farm, bOriginId);

            if (bOriginTile == null)
            {
                preSkipped++;
                continue;
            }

            var bKey = (b.Definition.Hash, bRot);
            if (!buildingGroups.TryGetValue(bKey, out var g))
            {
                g = (b.Definition, bRot, new List<FarmTileId>());
                buildingGroups[bKey] = g;
            }
            g.tiles.Add(bOriginId);
        }

        foreach (var g in buildingGroups.Values)
        {
            AppendChunkedBatches(batches, WorkType.Place, g.def, g.rot, WorkFlags.None, true, g.tiles, 8);
        }

        // Pass 4: TileMods (Sprinklers, etc.)
        if (options.IncludeTileMods)
        {
            var modGroups = new Dictionary<int, (FarmItemDefinition def, List<FarmTileId> tiles)>();
            for (int i = 0; i < Tiles.Count; i++)
            {
                var entry = Tiles[i];
                if (entry.TileModDef == null) continue;

                var (rdx, rdy) = RotateCoord(entry.Dx, entry.Dy, rotSteps);
                var destId = new FarmTileId((short)(originTile._TileX + rdx), (short)(originTile._TileY + rdy));
                var destTile = SafeGetTile(farm, destId);

                if (destTile == null)
                {
                    preSkipped++;
                    continue;
                }

                int key = entry.TileModDef.Hash;
                if (!modGroups.TryGetValue(key, out var g))
                {
                    g = (entry.TileModDef, new List<FarmTileId>());
                    modGroups[key] = g;
                }
                g.tiles.Add(destId);
            }

            foreach (var g in modGroups.Values)
            {
                AppendChunkedBatches(batches, WorkType.Place, g.def, 0, WorkFlags.None, true, g.tiles, MultiplayerSyncQueue.MaxWorkTilesPerRpc);
            }
        }

        // Pass 5: Fences (deduplicated)
        var fenceEntries = new List<FencePasteEntry>();
        if (options.IncludeFences)
        {
            var placedFenceKeys = new HashSet<long>();
            for (int i = 0; i < Fences.Count; i++)
            {
                var f = Fences[i];
                var (rdx, rdy) = RotateCoord(f.Dx, f.Dy, rotSteps);
                var destId = new FarmTileId((short)(originTile._TileX + rdx), (short)(originTile._TileY + rdy));
                var rotBorder = RotateBorder(f.Border, rotSteps);

                try
                {
                    FarmData.GetFencePos(destId, rotBorder, out var canonPos, out var orient);
                    long key = ((long)canonPos.EncodeToInt << 4) | (long)orient;
                    if (!placedFenceKeys.Add(key)) continue;

                    var safeTile = farm.GetFenceSafeTile(destId, rotBorder, out Border safeBorder);
                    if (safeTile == null)
                    {
                        safeTile = SafeGetTile(farm, destId);
                        safeBorder = rotBorder;
                    }

                    if (safeTile == null)
                    {
                        preSkipped++;
                        continue;
                    }

                    bool effectiveFlip = (safeBorder == rotBorder) ? f.Flip : !f.Flip;
                    int encodedBorder = BorderHelper.EncodeBorderFlip(safeBorder, effectiveFlip);

                    fenceEntries.Add(new FencePasteEntry
                    {
                        DestId = destId,
                        RotBorder = rotBorder,
                        SafeTileId = safeTile.TileId,
                        SafeBorder = safeBorder,
                        Flip = f.Flip,
                        EncodedBorder = encodedBorder,
                        Definition = f.Definition
                    });
                }
                catch
                {
                    preSkipped++;
                }
            }
        }

        // Group fences by (Definition.Hash, EncodedBorder) into batches for fast RPC sync
        var fenceBatches = new List<(FenceDefinition def, int encodedBorder, List<FencePasteEntry> entries)>();
        if (fenceEntries.Count > 0)
        {
            var fenceGroups = new Dictionary<(int hash, int enc), (FenceDefinition def, int enc, List<FencePasteEntry> list)>();
            for (int i = 0; i < fenceEntries.Count; i++)
            {
                var fe = fenceEntries[i];
                var fk = (fe.Definition.Hash, fe.EncodedBorder);
                if (!fenceGroups.TryGetValue(fk, out var g))
                {
                    g = (fe.Definition, fe.EncodedBorder, new List<FencePasteEntry>());
                    fenceGroups[fk] = g;
                }
                g.list.Add(fe);
            }

            foreach (var g in fenceGroups.Values)
            {
                for (int idx = 0; idx < g.list.Count; idx += MultiplayerSyncQueue.MaxWorkTilesPerRpc)
                {
                    int len = Math.Min(MultiplayerSyncQueue.MaxWorkTilesPerRpc, g.list.Count - idx);
                    fenceBatches.Add((g.def, g.enc, g.list.GetRange(idx, len)));
                }
            }
        }

        int totalItems = preSkipped;
        for (int i = 0; i < batches.Count; i++)
        {
            if (batches[i].CountsTowardPlaced) totalItems += batches[i].TileIds.Count;
        }
        totalItems += fenceEntries.Count;

        int batchCursor = 0;
        int fenceCursor = 0;

        var job = new MultiplayerSyncQueue.SyncJob
        {
            Label = "Colando área",
            TotalUnits = totalItems,
            SkippedCount = preSkipped,
            Step = () =>
            {
                if (batchCursor < batches.Count)
                {
                    var b = batches[batchCursor++];
                    int okCount = MultiplayerSyncQueue.ExecuteAndSyncWorkBatch(
                        farm, player, b.WorkType, b.Definition, b.TileIds, b.Rotation, b.Flags, out bool sentRpc);

                    int appliedDelta = b.CountsTowardPlaced ? okCount : 0;
                    int skippedDelta = b.CountsTowardPlaced ? (b.TileIds.Count - okCount) : 0;
                    int unitsDelta = b.CountsTowardPlaced ? b.TileIds.Count : 0;

                    bool hasMore = batchCursor < batches.Count || fenceCursor < fenceBatches.Count;
                    return (hasMore, unitsDelta, appliedDelta, skippedDelta, sentRpc);
                }

                if (fenceCursor < fenceBatches.Count)
                {
                    var fb = fenceBatches[fenceCursor++];
                    var succeededTiles = new Il2CppSystem.Collections.Generic.List<FarmTile>(fb.entries.Count);
                    int okCount = 0;
                    int failCount = 0;
                    bool isOnline = MultiplayerSyncQueue.IsOnline;

                    for (int i = 0; i < fb.entries.Count; i++)
                    {
                        var fe = fb.entries[i];
                        var safeTile = SafeGetTile(farm, fe.SafeTileId);
                        bool ok = false;
                        FailedAction failReason = default;

                        if (safeTile != null)
                        {
                            try
                            {
                                ok = farm.Work(player, true, safeTile, WorkType.Place, WorkFlags.None, out failReason, fe.Definition, fe.EncodedBorder);
                            }
                            catch { ok = false; }

                            if (ok)
                            {
                                succeededTiles.Add(safeTile);
                            }
                        }

                        // Offline-only fallback: never run TryBuy+PlaceFence online because it has no RPC equivalent
                        if (!ok && !isOnline)
                        {
                            try
                            {
                                if (fe.DestId.IsFenceValid &&
                                    farm.CanPlaceFence(fe.DestId, fe.RotBorder, WorkFlags.None, fe.Definition, player, out failReason) &&
                                    farm.CanBuy(player, fe.Definition, new Il2CppSystem.Nullable<FarmTileId>(fe.DestId), out var price, out failReason, 1, FarmData.BuyCheckFlags.None) &&
                                    farm.TryBuy(price, player) &&
                                    farm.PlaceFence(fe.Definition, fe.DestId, fe.RotBorder, fe.Flip, out failReason))
                                {
                                    ok = true;
                                }
                            }
                            catch { ok = false; }
                        }

                        if (ok)
                        {
                            okCount++;
                        }
                        else
                        {
                            failCount++;
                            Plugin.Logger?.LogWarning($"Cerca ignorada em ({fe.DestId._TileX},{fe.DestId._TileY}) border={fe.RotBorder} (safe={fe.SafeBorder}): {failReason}");
                        }
                    }

                    bool sentRpc = false;
                    if (succeededTiles.Count > 0 && isOnline)
                    {
                        try
                        {
                            StageScript.NetworkLogic?.SendPerformWork(
                                player,
                                WorkType.Place,
                                fb.def,
                                succeededTiles,
                                fb.encodedBorder,
                                WorkFlags.None,
                                UnityEngine.Time.realtimeSinceStartupAsDouble);
                            sentRpc = true;
                        }
                        catch (Exception ex)
                        {
                            Plugin.Logger?.LogWarning($"SendPerformWork(fence) erro: {ex.Message}");
                        }
                    }

                    bool hasMore = fenceCursor < fenceBatches.Count;
                    return (hasMore, fb.entries.Count, okCount, failCount, sentRpc);
                }

                return (false, 0, 0, 0, false);
            },
            OnFinished = onFinished
        };

        MultiplayerSyncQueue.StartJob(job);
    }

    private static void AppendChunkedBatches(
        List<PasteWorkBatch> dest,
        WorkType workType,
        FarmItemDefinition def,
        int rotation,
        WorkFlags flags,
        bool countsTowardPlaced,
        List<FarmTileId> tiles,
        int chunkSize)
    {
        if (tiles == null || tiles.Count == 0) return;

        for (int i = 0; i < tiles.Count; i += chunkSize)
        {
            int len = Math.Min(chunkSize, tiles.Count - i);
            dest.Add(new PasteWorkBatch
            {
                WorkType = workType,
                Definition = def,
                Rotation = rotation,
                Flags = flags,
                CountsTowardPlaced = countsTowardPlaced,
                TileIds = tiles.GetRange(i, len)
            });
        }
    }

    private static bool CanPlaceSingleItem(FarmData farm, Player player, FarmTileId destId, FarmTile destTile, FarmItemDefinition def, FarmTileContentsType category)
    {
        if (destTile == null || def == null || !destId.IsValid) return false;

        try
        {
            if (!destTile.IsUnlocked(out _)) return false;

            var plantable = def.TryCast<PlantableItemDefinition>();
            if (plantable != null && !SeasonsHelper.MatchesMask(farm.CurrentSeason, plantable.PlantSeasonMask))
            {
                return false;
            }

            if (!farm.CanBuy(player, def, new Il2CppSystem.Nullable<FarmTileId>(destId), out _, out _, 1, FarmData.BuyCheckFlags.None))
            {
                return false;
            }

            if ((category == FarmTileContentsType.Crop || category == FarmTileContentsType.Herb) &&
                destTile.IsEmptyContents &&
                destTile.TileState != FarmTileState.Plow)
            {
                return destTile.CanPlow();
            }

            return destTile.CanPlaceContent(category, def, WorkFlags.None, player, out _);
        }
        catch
        {
            return false;
        }
    }

    private static void AddPrice(FarmData farm, ShopItemDefinition def, PasteEvaluation eval)
    {
        try
        {
            var price = farm.GetPrice(def);
            eval.TotalCoins += price.Coins;
            eval.TotalBills += price.Bills;
            eval.TotalMedals += price.Medals;
        }
        catch { }
    }

    internal static FarmTile SafeGetTile(FarmData farm, FarmTileId id)
    {
        if (farm == null || !id.IsValid) return null;
        try
        {
            var tile = farm.GetTile(id);
            if (tile == null || tile.Chunk == null) return null;
            return tile;
        }
        catch
        {
            return null;
        }
    }
}
