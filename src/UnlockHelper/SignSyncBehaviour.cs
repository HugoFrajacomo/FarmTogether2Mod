using System;
using System.Runtime.InteropServices;
using _UI.Game;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using Logic.Definition;
using Logic.Farm;
using Logic.Farm.Buildings;
using Milkstone.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace UnlockHelper;

public class SignSyncBehaviour : MonoBehaviour
{
    private const int VK_F5 = 0x74;
    private const string SyncButtonName = "UnlockHelper_SyncAllButton";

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

    public SignSyncBehaviour(IntPtr ptr) : base(ptr) { }

    internal static LimitCropsBuildingPanel ActivePanel { get; set; }

    private bool _f5WasDown;
    private string _statusMessage;
    private float _statusExpireTime;
    private float _buttonConfirmUntil;
    private int _lastReplicatedCount;
    private bool _guiErrorLogged;

    private LimitCropsBuildingPanel _buttonPanelRef;
    private GameObject _nativeButtonObj;

    private bool _stylesReady;
    private Texture2D _texBg;
    private Texture2D _texBorder;
    private GUIStyle _boxBg;
    private GUIStyle _boxBorder;
    private GUIStyle _styleStatus;

    private void Update()
    {
        if (Plugin.EnableSignSync != null && !Plugin.EnableSignSync.Value)
        {
            if (_nativeButtonObj != null && _nativeButtonObj.activeSelf)
            {
                _nativeButtonObj.SetActive(false);
            }
            _f5WasDown = false;
            return;
        }

        if (!IsPanelVisible())
        {
            _f5WasDown = false;
            return;
        }

        EnsureNativeFooterButton(ActivePanel);
        UpdateNativeButtonLabel(ActivePanel);

        if (!Application.isFocused)
        {
            _f5WasDown = false;
            return;
        }

        bool f5 = IsKeyDown(VK_F5);
        bool padReplicate = ActivePanel.Interactable && GamepadHelper.ConsumeSinglePress(XboxBtn.RB, 0.25f);
        if ((f5 && !_f5WasDown) || padReplicate)
        {
            ReplicateToIdenticalSigns(ActivePanel);
        }
        _f5WasDown = f5;
    }

    private void OnGUI()
    {
        if (Plugin.EnableSignSync != null && !Plugin.EnableSignSync.Value) return;

        bool hasStatus = !string.IsNullOrEmpty(_statusMessage) && Time.unscaledTime < _statusExpireTime;
        if (!hasStatus) return;

        try
        {
            EnsureStyles();

            float w = 460f;
            float h = 34f;
            float x = (Screen.width - w) * 0.5f;
            float y = 16f;

            GUI.Box(new Rect(x - 1f, y - 1f, w + 2f, h + 2f), GUIContent.none, _boxBorder);
            GUI.Box(new Rect(x, y, w, h), GUIContent.none, _boxBg);
            GUI.Label(new Rect(x + 10f, y, w - 20f, h), GUIContent.Temp(_statusMessage), _styleStatus);
        }
        catch (Exception ex)
        {
            if (!_guiErrorLogged)
            {
                _guiErrorLogged = true;
                Plugin.Logger?.LogError($"SignSyncBehaviour OnGUI erro: {ex}");
            }
        }
    }

    [HideFromIl2Cpp]
    private static bool IsPanelVisible()
    {
        try
        {
            if (ActivePanel == null) return false;
            if (ActivePanel.gameObject == null || !ActivePanel.gameObject.activeInHierarchy) return false;
            if (ActivePanel.building == null || ActivePanel.building.Definition == null) return false;
            return FarmData.CurrentFarm != null;
        }
        catch
        {
            ActivePanel = null;
            return false;
        }
    }

    [HideFromIl2Cpp]
    private void EnsureNativeFooterButton(LimitCropsBuildingPanel panel)
    {
        if (panel == null) return;

        if (_buttonPanelRef == panel && _nativeButtonObj != null)
        {
            if (!_nativeButtonObj.activeSelf) _nativeButtonObj.SetActive(true);
            return;
        }

        try
        {
            var template = panel.PasteButton;
            if (template == null || template.transform == null || template.transform.parent == null) return;

            var parent = template.transform.parent;

            // Reuse if already injected on this panel instance
            var existing = parent.Find(SyncButtonName);
            if (existing != null)
            {
                _buttonPanelRef = panel;
                _nativeButtonObj = existing.gameObject;
                _nativeButtonObj.SetActive(true);
                return;
            }

            var clone = UnityEngine.Object.Instantiate(template, parent);
            clone.name = SyncButtonName;
            clone.transform.SetAsLastSibling();
            clone.SetActive(true);

            // Remove localization/prompt components so the game never resets the text or key sprite
            DestroyAllOfType<UILocalizeLabel>(clone);
            DestroyAllOfType<UILocalizeLabel_Dialog>(clone);
            DestroyAllOfType<UILocalizeLabel_PS4>(clone);
            DestroyAllOfType<UILocalizeLabel_Sprite>(clone);
            DestroyAllOfType<UILocalizeSprite>(clone);

            // Replace onClick completely to clear Inspector persistent listeners (ActionPaste)
            var uiBtn = clone.GetComponent<Button>() ?? clone.GetComponentInChildren<Button>(true);
            if (uiBtn != null)
            {
                var freshClick = new Button.ButtonClickedEvent();
                var capturedPanel = panel;
                freshClick.AddListener(DelegateSupport.ConvertDelegate<UnityAction>(new Action(() =>
                {
                    ReplicateToIdenticalSigns(capturedPanel);
                })));
                uiBtn.onClick = freshClick;
                uiBtn.interactable = true;
            }

            // Force footer layout rebuild so [Voltar] [Copiar] [F5 Replicar] align cleanly
            var parentRect = parent.TryCast<RectTransform>();
            if (parentRect != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(parentRect);
            }

            _buttonPanelRef = panel;
            _nativeButtonObj = clone;
            UpdateNativeButtonLabel(panel);
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"Não foi possível criar botão nativo no rodapé: {ex.Message}");
        }
    }

    [HideFromIl2Cpp]
    private void UpdateNativeButtonLabel(LimitCropsBuildingPanel panel)
    {
        if (_nativeButtonObj == null || panel == null || panel.building == null || panel.building.Definition == null) return;

        try
        {
            var tmps = _nativeButtonObj.GetComponentsInChildren<TextMeshProUGUI>(true);
            if (tmps == null || tmps.Length == 0) return;

            bool showingConfirm = Time.unscaledTime < _buttonConfirmUntil;
            int count = CountIdenticalSigns(FarmData.CurrentFarm, panel.building.Definition.Hash);
            bool pad = GamepadHelper.IsGamepad;
            string rbSprite = pad ? GamepadHelper.GetTmpSprite(XboxBtn.RB) : null;

            if (tmps.Length == 1)
            {
                string keyPrefix = pad ? rbSprite : "[F5]";
                tmps[0].text = showingConfirm
                    ? $"{keyPrefix} ✓ Aplicado ({_lastReplicatedCount})"
                    : $"{keyPrefix} Replicar ({count})";
            }
            else
            {
                // If button separates key badge and label into 2 TMP texts
                tmps[0].text = pad ? rbSprite : "F5";
                tmps[1].text = showingConfirm
                    ? $"✓ Aplicado ({_lastReplicatedCount})"
                    : $"Replicar ({count})";
            }
        }
        catch { }
    }

    [HideFromIl2Cpp]
    private static void DestroyAllOfType<T>(GameObject root) where T : Component
    {
        try
        {
            var comps = root.GetComponentsInChildren<T>(true);
            if (comps == null) return;
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] != null) UnityEngine.Object.Destroy(comps[i]);
            }
        }
        catch { }
    }

    [HideFromIl2Cpp]
    private void ReplicateToIdenticalSigns(LimitCropsBuildingPanel panel)
    {
        var farm = FarmData.CurrentFarm;
        if (panel == null || farm == null) return;

        var currentBuilding = panel.building;
        var player = panel.player;
        if (currentBuilding == null || currentBuilding.Definition == null || player == null) return;

        if (!MultiplayerSyncQueue.CanUseBulkTools(out string blockedMsg))
        {
            _statusMessage = blockedMsg;
            _statusExpireTime = Time.unscaledTime + 3.2f;
            return;
        }

        int targetHash = currentBuilding.Definition.Hash;
        string signName = GetSafeSignName(currentBuilding.Definition);

        Int2 range;
        try
        {
            range = panel.getPreviewRange();
        }
        catch
        {
            range = currentBuilding.Range;
        }

        bool lockHarvest = panel.lockToggle != null ? panel.lockToggle.Toggle : currentBuilding.LockHarvest;
        bool allowQuestItems = panel.questToggle != null ? panel.questToggle.Toggle : currentBuilding.RequireQuestItems;

        var snapshotCrops = new System.Collections.Generic.List<PlantableItemDefinition>();
        var uiCrops = panel.buildingCrops;
        if (uiCrops != null)
        {
            for (int c = 0; c < uiCrops.Length; c++)
            {
                if (uiCrops[c] != null) snapshotCrops.Add(uiCrops[c]);
            }
        }

        var list = farm.limitCropsBuildings;
        if (list == null) return;

        var targets = new System.Collections.Generic.List<LimitCropsBuilding>();
        for (int i = 0; i < list.Count; i++)
        {
            var other = list[i];
            if (other != null && other.Definition != null && other.Definition.Hash == targetHash)
            {
                targets.Add(other);
            }
        }

        if (targets.Count == 0) return;

        // If online with >4 identical signs, pace SetConfig RPCs through MultiplayerSyncQueue to avoid bursting Photon Fusion
        int cursor = 0;
        var capturedPanel = panel;
        var job = new MultiplayerSyncQueue.SyncJob
        {
            Label = $"Replicando \"{signName}\"",
            TotalUnits = targets.Count,
            Step = () =>
            {
                if (cursor >= targets.Count) return (false, 0, 0, 0, false);

                var other = targets[cursor++];
                bool ok = false;
                try
                {
                    var cropsCopy = new Il2CppSystem.Collections.Generic.List<PlantableItemDefinition>(snapshotCrops.Count);
                    for (int c = 0; c < snapshotCrops.Count; c++)
                    {
                        cropsCopy.Add(snapshotCrops[c]);
                    }

                    // LocalPlayer overload automatically sends SendSetLimitCropsBuildingConfig when online
                    other.SetConfig(player, cropsCopy, range, lockHarvest, allowQuestItems);
                    ok = true;
                }
                catch (Exception ex)
                {
                    Plugin.Logger?.LogWarning($"Erro ao aplicar config na placa {other.Id}: {ex.Message}");
                }

                bool hasMore = cursor < targets.Count;
                return (hasMore, 1, ok ? 1 : 0, ok ? 0 : 1, ok && MultiplayerSyncQueue.IsOnline);
            },
            OnFinished = (updated, _, cancelled) =>
            {
                _lastReplicatedCount = updated;
                _buttonConfirmUntil = Time.unscaledTime + 2.5f;
                _statusMessage = cancelled
                    ? $"Replicação cancelada ({updated} \"{signName}\" atualizadas)"
                    : $"✓ Configuração replicada em {updated} \"{signName}\"!";
                _statusExpireTime = Time.unscaledTime + 4.0f;
                try { UpdateNativeButtonLabel(capturedPanel); } catch { }
                Plugin.Logger?.LogInfo($"Configuração de \"{signName}\" (hash {targetHash}) replicada em {updated} placa(s) idêntica(s) (online={MultiplayerSyncQueue.IsOnline}).");
            }
        };

        if (!MultiplayerSyncQueue.IsOnline || targets.Count <= 4)
        {
            // Small batch or offline: finish immediately
            int updated = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                var other = targets[i];
                try
                {
                    var cropsCopy = new Il2CppSystem.Collections.Generic.List<PlantableItemDefinition>(snapshotCrops.Count);
                    for (int c = 0; c < snapshotCrops.Count; c++) cropsCopy.Add(snapshotCrops[c]);
                    other.SetConfig(player, cropsCopy, range, lockHarvest, allowQuestItems);
                    updated++;
                }
                catch (Exception ex)
                {
                    Plugin.Logger?.LogWarning($"Erro ao aplicar config na placa {other.Id}: {ex.Message}");
                }
            }
            job.OnFinished(updated, targets.Count - updated, false);
        }
        else
        {
            MultiplayerSyncQueue.StartJob(job);
        }
    }

    [HideFromIl2Cpp]
    private static int CountIdenticalSigns(FarmData farm, int defHash)
    {
        if (farm == null || farm.limitCropsBuildings == null) return 0;

        int count = 0;
        var list = farm.limitCropsBuildings;
        for (int i = 0; i < list.Count; i++)
        {
            var b = list[i];
            if (b != null && b.Definition != null && b.Definition.Hash == defHash)
            {
                count++;
            }
        }
        return count;
    }

    [HideFromIl2Cpp]
    private static string GetSafeSignName(Logic.ItemDefinition def)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(def.Name)) return def.Name;
        }
        catch { }

        try
        {
            if (!string.IsNullOrWhiteSpace(def.SimpleName)) return def.SimpleName;
        }
        catch { }

        return def.Id ?? "Placa";
    }

    [HideFromIl2Cpp]
    private void EnsureStyles()
    {
        if (_stylesReady && _texBg != null) return;

        _texBg = MakeTex(new Color(0.08f, 0.12f, 0.14f, 0.94f));
        _texBorder = MakeTex(new Color(0.30f, 0.78f, 0.46f, 0.95f));

        _boxBg = MakeBoxStyle(_texBg);
        _boxBorder = MakeBoxStyle(_texBorder);

        _styleStatus = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        _styleStatus.normal.textColor = new Color(0.48f, 0.98f, 0.60f);

        _stylesReady = true;
    }

    [HideFromIl2Cpp]
    private static GUIStyle MakeBoxStyle(Texture2D tex)
    {
        var style = new GUIStyle
        {
            padding = new RectOffset(0, 0, 0, 0),
            margin = new RectOffset(0, 0, 0, 0),
            border = new RectOffset(0, 0, 0, 0)
        };
        style.normal.background = tex;
        return style;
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
