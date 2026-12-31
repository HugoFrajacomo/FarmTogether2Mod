using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using Logic;
using Logic.Definition;
using Logic.Farm;
using Network;
using UnityEngine;

namespace UnlockHelper;

/// <summary>
/// Central multiplayer-safe execution and Photon Fusion RPC pacing queue.
/// - Offline: executes immediately / synchronously (zero added latency).
/// - Online as Host: executes mutations through native FarmData methods + GameNetworkLogic RPCs
///   in paced, compact batches so Photon Fusion's reliable queue never overflows and remote clients
///   never fail RpcSanityCheck.
/// - Online as Guest: blocks bulk area modifications to respect the host's farm and avoid throttle kicks.
/// </summary>
public class MultiplayerSyncQueue : MonoBehaviour
{
    public const int MaxWorkTilesPerRpc = 16;

    // Pacing when remote players are connected (~66 RPCs/sec, up to ~1000 tiles/sec with batching)
    private const int RpcsPerTickWithGuests = 4;
    private const float TickIntervalWithGuests = 0.06f;

    // Faster pacing when online as Host with no remote players currently in session
    private const int RpcsPerTickHostAlone = 12;
    private const float TickIntervalHostAlone = 0.03f;

    public MultiplayerSyncQueue(IntPtr ptr) : base(ptr) { }

    internal static MultiplayerSyncQueue Instance { get; private set; }

    internal static bool IsOnline
    {
        get
        {
            try
            {
                return StageScript.IsOnline && StageScript.NetworkLogic != null;
            }
            catch
            {
                return false;
            }
        }
    }

    internal static bool IsHost
    {
        get
        {
            try
            {
                return !StageScript.IsOnline || StageScript.IsHost;
            }
            catch
            {
                return true;
            }
        }
    }

    internal static bool IsGuestOnline => IsOnline && !IsHost;

    internal static bool HasRemotePlayers
    {
        get
        {
            if (!IsOnline) return false;
            try
            {
                var nm = NetworkManager.Instance;
                if (nm != null && nm.NetworkPlayers != null && nm.NetworkPlayers.Count > 1)
                {
                    return true;
                }
            }
            catch { }

            try
            {
                var stage = StageScript.Instance;
                if (stage != null && stage.Players != null && stage.Players.Count > 1)
                {
                    return true;
                }
            }
            catch { }

            return false;
        }
    }

    internal static bool IsBusy => Instance != null && Instance._activeJob != null;

    internal static bool ShouldBlockPause =>
        IsBusy || (Instance != null && Time.unscaledTime < Instance._blockPauseUntil);

    /// <summary>
    /// Checks whether bulk world-modifying tools are allowed in the current session.
    /// Restricts bulk tools to Offline or Host, and prevents overlapping async jobs.
    /// </summary>
    [HideFromIl2Cpp]
    internal static bool CanUseBulkTools(out string blockedMessage)
    {
        if (IsGuestOnline)
        {
            blockedMessage = "Ferramentas em área só funcionam offline ou como Host da fazenda";
            return false;
        }

        if (IsBusy)
        {
            blockedMessage = "Aguarde a sincronização online atual terminar...";
            return false;
        }

        blockedMessage = null;
        return true;
    }

    /// <summary>
    /// Represents a single paced RPC unit of work.
    /// ExecuteStep returns (appliedCount, skippedCount, didSendRpc).
    /// </summary>
    internal sealed class SyncJob
    {
        public string Label;
        public int TotalUnits;
        public int ProcessedUnits;
        public int AppliedCount;
        public int SkippedCount;
        public Func<(bool hasMore, int unitsDelta, int appliedDelta, int skippedDelta, bool sentRpc)> Step;
        public Action<int, int, bool> OnFinished; // (applied, skipped, cancelled)
    }

    private SyncJob _activeJob;
    private float _nextDrainTime;
    private float _nextBannerUpdateTime;
    private float _blockPauseUntil;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        _activeJob = null;
        if (Instance == this) Instance = null;
    }

    [HideFromIl2Cpp]
    internal static void StartJob(SyncJob job)
    {
        if (job == null || job.Step == null) return;

        // If offline or no instance, run synchronously right away
        if (!IsOnline || Instance == null)
        {
            RunSynchronously(job);
            return;
        }

        if (Instance._activeJob != null)
        {
            BlueprintBehaviour.ShowExternalBanner("Aguarde a sincronização online atual terminar...", 2.0f);
            return;
        }

        Instance._activeJob = job;
        Instance._nextDrainTime = 0f;
        Instance._nextBannerUpdateTime = 0f;
    }

    [HideFromIl2Cpp]
    internal static void CancelActiveJob(bool fromPauseKey)
    {
        if (Instance == null || Instance._activeJob == null) return;

        var job = Instance._activeJob;
        Instance._activeJob = null;

        if (fromPauseKey)
        {
            Instance._blockPauseUntil = Time.unscaledTime + 0.25f;
        }

        try
        {
            job.OnFinished?.Invoke(job.AppliedCount, job.SkippedCount, true);
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"MultiplayerSyncQueue OnFinished(cancel) erro: {ex.Message}");
        }
    }

    private void Update()
    {
        if (_activeJob == null) return;

        // Abort safely if player left farm or lost host status
        if (FarmData.CurrentFarm == null || IsGuestOnline)
        {
            CancelActiveJob(false);
            return;
        }

        if (Application.isFocused && GamepadHelper.ConsumeSinglePress(XboxBtn.B, 0.30f))
        {
            CancelActiveJob(true);
            return;
        }

        if (Time.unscaledTime < _nextDrainTime) return;

        bool guests = HasRemotePlayers;
        int maxRpcs = guests ? RpcsPerTickWithGuests : RpcsPerTickHostAlone;
        float interval = guests ? TickIntervalWithGuests : TickIntervalHostAlone;
        int rpcsSent = 0;
        int safetyLoops = 0;
        bool completed = false;

        while (rpcsSent < maxRpcs && safetyLoops < maxRpcs * 16)
        {
            safetyLoops++;
            try
            {
                var (hasMore, unitsDelta, appliedDelta, skippedDelta, sentRpc) = _activeJob.Step();
                _activeJob.ProcessedUnits += unitsDelta;
                _activeJob.AppliedCount += appliedDelta;
                _activeJob.SkippedCount += skippedDelta;
                if (sentRpc) rpcsSent++;

                if (!hasMore)
                {
                    completed = true;
                    break;
                }
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogWarning($"MultiplayerSyncQueue step erro: {ex.Message}");
                completed = true;
                break;
            }
        }

        if (completed)
        {
            var finished = _activeJob;
            _activeJob = null;
            try
            {
                finished.OnFinished?.Invoke(finished.AppliedCount, finished.SkippedCount, false);
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogWarning($"MultiplayerSyncQueue OnFinished erro: {ex.Message}");
            }
        }
        else
        {
            _nextDrainTime = Time.unscaledTime + interval;
            if (Time.unscaledTime >= _nextBannerUpdateTime)
            {
                _nextBannerUpdateTime = Time.unscaledTime + 0.15f;
                int shownDone = Math.Min(_activeJob.ProcessedUnits, Math.Max(1, _activeJob.TotalUnits));
                string cancelHint = GamepadHelper.IsGamepad ? "(B cancelar)" : "(ESC cancelar)";
                string banner = _activeJob.TotalUnits > 0
                    ? $"{_activeJob.Label}: {shownDone}/{_activeJob.TotalUnits} {cancelHint}..."
                    : $"{_activeJob.Label}: {_activeJob.AppliedCount} {cancelHint}...";
                BlueprintBehaviour.ShowExternalBanner(banner, 0.8f);
            }
        }
    }

    [HideFromIl2Cpp]
    private static void RunSynchronously(SyncJob job)
    {
        int safety = 0;
        while (safety < 200000)
        {
            safety++;
            try
            {
                var (hasMore, unitsDelta, appliedDelta, skippedDelta, _) = job.Step();
                job.ProcessedUnits += unitsDelta;
                job.AppliedCount += appliedDelta;
                job.SkippedCount += skippedDelta;
                if (!hasMore) break;
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogWarning($"MultiplayerSyncQueue sync erro: {ex.Message}");
                break;
            }
        }

        try
        {
            job.OnFinished?.Invoke(job.AppliedCount, job.SkippedCount, false);
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"MultiplayerSyncQueue sync OnFinished erro: {ex.Message}");
        }
    }

    /// <summary>
    /// Executes FarmData.Work on a batch of tiles with identical (workType, def, rotation, flags)
    /// and replicates every succeeded tile in ONE compact SendPerformWork RPC when online.
    /// </summary>
    [HideFromIl2Cpp]
    internal static int ExecuteAndSyncWorkBatch(
        FarmData farm,
        LocalPlayer player,
        WorkType workType,
        FarmItemDefinition def,
        List<FarmTileId> tileIds,
        int rotation,
        WorkFlags flags,
        out bool sentRpc)
    {
        sentRpc = false;
        if (farm == null || player == null || tileIds == null || tileIds.Count == 0) return 0;

        var succeededTiles = new Il2CppSystem.Collections.Generic.List<FarmTile>(tileIds.Count);

        for (int i = 0; i < tileIds.Count; i++)
        {
            var tile = AreaBlueprint.SafeGetTile(farm, tileIds[i]);
            if (tile == null) continue;

            try
            {
                if (farm.Work(player, true, tile, workType, flags, out _, def, rotation))
                {
                    succeededTiles.Add(tile);
                }
            }
            catch { }
        }

        if (succeededTiles.Count > 0 && IsOnline)
        {
            try
            {
                StageScript.NetworkLogic?.SendPerformWork(
                    player,
                    workType,
                    def,
                    succeededTiles,
                    rotation,
                    flags,
                    Time.realtimeSinceStartupAsDouble);
                sentRpc = true;
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogWarning($"SendPerformWork erro ({workType}): {ex.Message}");
            }
        }

        return succeededTiles.Count;
    }

    /// <summary>
    /// Executes FarmData.Work on a single tile and replicates via SendPerformWork when online.
    /// </summary>
    [HideFromIl2Cpp]
    internal static bool ExecuteAndSyncSingleWork(
        FarmData farm,
        LocalPlayer player,
        FarmTile tile,
        WorkType workType,
        FarmItemDefinition def,
        int rotation,
        WorkFlags flags,
        out FailedAction failReason,
        out bool sentRpc)
    {
        failReason = default;
        sentRpc = false;
        if (farm == null || player == null || tile == null) return false;

        bool ok = false;
        try
        {
            ok = farm.Work(player, true, tile, workType, flags, out failReason, def, rotation);
        }
        catch
        {
            ok = false;
        }

        if (ok && IsOnline)
        {
            try
            {
                var list = new Il2CppSystem.Collections.Generic.List<FarmTile>(1);
                list.Add(tile);
                StageScript.NetworkLogic?.SendPerformWork(
                    player,
                    workType,
                    def,
                    list,
                    rotation,
                    flags,
                    Time.realtimeSinceStartupAsDouble);
                sentRpc = true;
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogWarning($"SendPerformWork(single) erro ({workType}): {ex.Message}");
            }
        }

        return ok;
    }

    /// <summary>
    /// Executes FarmData.TryTerraformTile + visual feedback + SendTerraformTile RPC when online.
    /// Matches LocalPlayer.TerraformContextualAction exactly.
    /// </summary>
    [HideFromIl2Cpp]
    internal static bool ExecuteAndSyncTerraform(
        FarmData farm,
        LocalPlayer player,
        FarmTileId tileId,
        SlopeType slope,
        bool lower,
        out bool sentRpc)
    {
        sentRpc = false;
        if (farm == null || player == null) return false;

        try
        {
            if (farm.TryTerraformTile(player, tileId, slope, lower, out _, out var changedTiles))
            {
                if (changedTiles != null && changedTiles.Count > 0)
                {
                    try { player.TerraformPerformed(slope, !lower, changedTiles); } catch { }
                }

                if (IsOnline)
                {
                    try
                    {
                        StageScript.NetworkLogic?.SendTerraformTile(player, tileId, slope, lower);
                        sentRpc = true;
                    }
                    catch (Exception ex)
                    {
                        Plugin.Logger?.LogWarning($"SendTerraformTile erro: {ex.Message}");
                    }
                }

                return true;
            }
        }
        catch { }

        return false;
    }

    /// <summary>
    /// Executes FarmData.TryChangeSlopeType + visual feedback + SendChangeSlopeType RPC when online.
    /// Matches LocalPlayer.TerraformContextualAction exactly.
    /// </summary>
    [HideFromIl2Cpp]
    internal static bool ExecuteAndSyncChangeSlope(
        FarmData farm,
        LocalPlayer player,
        FarmTileId tileId,
        SlopeType slope,
        out bool sentRpc)
    {
        sentRpc = false;
        if (farm == null || player == null) return false;

        try
        {
            if (farm.TryChangeSlopeType(player, tileId, slope, out _, out var extraTileId))
            {
                try { player.TerraformChangeSlopeTypePerformed(slope, tileId, extraTileId); } catch { }

                if (IsOnline)
                {
                    try
                    {
                        StageScript.NetworkLogic?.SendChangeSlopeType(player, tileId, slope);
                        sentRpc = true;
                    }
                    catch (Exception ex)
                    {
                        Plugin.Logger?.LogWarning($"SendChangeSlopeType erro: {ex.Message}");
                    }
                }

                return true;
            }
        }
        catch { }

        return false;
    }
}
