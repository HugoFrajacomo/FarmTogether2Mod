using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using BepInEx.Configuration;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace UnlockHelper;

public class ModMenuBehaviour : MonoBehaviour
{
    private const int VK_ESCAPE = 0x1B;
    private const string ModsButtonName = "UnlockHelper_ModsButton";
    private const string ModRowPrefix = "UnlockHelper_ModRow_";

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    public ModMenuBehaviour(IntPtr ptr) : base(ptr) { }

    internal static ModMenuBehaviour Instance { get; private set; }
    internal static PauseScreen ActivePauseScreen { get; set; }
    internal static bool IsOpen => Instance != null && Instance._isOpen;
    internal static bool ShouldBlockPauseBack => IsOpen || (Instance != null && Time.unscaledTime < Instance._blockPauseBackUntil);

    private sealed class ModToggleItem
    {
        public string Label { get; set; }
        public ConfigEntry<bool> ConfigEntry { get; set; }
        public TextMeshProUGUI TextComp { get; set; }
    }

    private PauseScreen _injectedPauseScreen;
    private Transform _buttonContainer;
    private GameObject _modsButtonObj;

    private bool _isOpen;
    private string _originalTitleText;
    private readonly List<GameObject> _hiddenPauseChildren = new();
    private readonly List<GameObject> _modMenuRowObjs = new();
    private readonly List<ModToggleItem> _toggleItems = new();

    private bool _escWasDown;
    private float _blockPauseBackUntil;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        ResetState();
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        // Clean up state if PauseScreen was closed or destroyed while Mods view was open
        if (_isOpen)
        {
            if (_injectedPauseScreen == null ||
                _injectedPauseScreen.gameObject == null ||
                !_injectedPauseScreen.gameObject.activeInHierarchy)
            {
                ResetState();
            }
            else if (Application.isFocused)
            {
                bool escDown = (GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0;
                if (escDown && !_escWasDown)
                {
                    CloseInternal();
                }
                _escWasDown = escDown;
            }
            else
            {
                _escWasDown = false;
            }
        }
        else
        {
            _escWasDown = false;
        }

        // Inject native "Mods" button whenever PauseScreen is active
        if (ActivePauseScreen != null)
        {
            try
            {
                if (ActivePauseScreen.gameObject != null && ActivePauseScreen.gameObject.activeInHierarchy)
                {
                    EnsurePauseModsButton(ActivePauseScreen);
                }
            }
            catch
            {
                ActivePauseScreen = null;
            }
        }
    }

    internal static void Close()
    {
        Instance?.CloseInternal();
    }

    [HideFromIl2Cpp]
    internal void EnsurePauseModsButton(PauseScreen pauseScreen)
    {
        if (pauseScreen == null || pauseScreen.gameObject == null) return;

        if (_injectedPauseScreen == pauseScreen && _modsButtonObj != null)
        {
            if (!_isOpen && !_modsButtonObj.activeSelf)
            {
                _modsButtonObj.SetActive(true);
            }
            return;
        }

        // New PauseScreen instance opened — reset cached UI refs from any previous instance
        ResetState();

        try
        {
            Transform container = FindMainMenuButtonContainer(pauseScreen.transform, pauseScreen.favoriteButton, out Button templateBtn);
            if (container == null || templateBtn == null) return;

            var existing = container.Find(ModsButtonName);
            GameObject modsBtnObj;
            if (existing != null)
            {
                modsBtnObj = existing.gameObject;
            }
            else
            {
                modsBtnObj = UnityEngine.Object.Instantiate(templateBtn.gameObject, container);
                modsBtnObj.name = ModsButtonName;
                modsBtnObj.SetActive(true);

                // Place cleanly right before the last button (usually "Sair")
                int childCount = container.childCount;
                if (childCount >= 2)
                {
                    modsBtnObj.transform.SetSiblingIndex(childCount - 2);
                }

                StripLocalizers(modsBtnObj);
                HideExtraChildIcons(modsBtnObj);
                SetButtonText(modsBtnObj, "Mods");

                var uiBtn = modsBtnObj.GetComponent<Button>() ?? modsBtnObj.GetComponentInChildren<Button>(true);
                if (uiBtn != null)
                {
                    var capturedPause = pauseScreen;
                    var click = new Button.ButtonClickedEvent();
                    click.AddListener(DelegateSupport.ConvertDelegate<UnityAction>(new Action(() =>
                    {
                        OpenModMenu(capturedPause);
                    })));
                    uiBtn.onClick = click;
                    uiBtn.interactable = true;
                }

                RebuildLayout(container);
            }

            _injectedPauseScreen = pauseScreen;
            _buttonContainer = container;
            _modsButtonObj = modsBtnObj;
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"Não foi possível adicionar o botão 'Mods' no Menu de Pausa: {ex.Message}");
        }
    }

    [HideFromIl2Cpp]
    private void OpenModMenu(PauseScreen pauseScreen)
    {
        if (pauseScreen == null || _buttonContainer == null || _modsButtonObj == null) return;
        if (_isOpen) return;

        try
        {
            EnsureModMenuRowsCreated();
            if (_modMenuRowObjs.Count == 0) return;

            // 1. Hide every currently active original button inside the Pause Menu list (including "Mods")
            _hiddenPauseChildren.Clear();
            for (int i = 0; i < _buttonContainer.childCount; i++)
            {
                var child = _buttonContainer.GetChild(i).gameObject;
                if (child == null || IsModRow(child)) continue;

                if (child.activeSelf)
                {
                    _hiddenPauseChildren.Add(child);
                    child.SetActive(false);
                }
            }

            // 2. Temporarily update the title plaque to "MODS"
            if (pauseScreen.FarmTitleLabel != null)
            {
                _originalTitleText = pauseScreen.FarmTitleLabel.text;
                pauseScreen.FarmTitleLabel.text = "MODS";
            }

            // 3. Refresh toggle states and show the 6 toggles + "Voltar" in-place inside the exact same VerticalLayoutGroup
            for (int i = 0; i < _toggleItems.Count; i++)
            {
                RefreshToggleLabel(_toggleItems[i]);
            }
            for (int i = 0; i < _modMenuRowObjs.Count; i++)
            {
                if (_modMenuRowObjs[i] != null)
                {
                    _modMenuRowObjs[i].SetActive(true);
                }
            }

            RebuildLayout(_buttonContainer);
            if (_buttonContainer.parent != null) RebuildLayout(_buttonContainer.parent);

            _isOpen = true;
            _escWasDown = (GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0;

            SelectUiObject(_modMenuRowObjs[0]);
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogError($"Erro ao abrir o Mod Menu in-place: {ex}");
            CloseInternal();
        }
    }

    [HideFromIl2Cpp]
    private void EnsureModMenuRowsCreated()
    {
        if (_modMenuRowObjs.Count > 0 && _modMenuRowObjs[0] != null) return;

        _modMenuRowObjs.Clear();
        _toggleItems.Clear();

        if (_buttonContainer == null || _modsButtonObj == null) return;

        var defs = new (string label, ConfigEntry<bool> cfg)[]
        {
            ("Indicadores na Loja", Plugin.EnableShopBadges),
            ("Ordenação na Loja", Plugin.EnableShopSortPriority),
            ("Aba \"Desbloqueios\"", Plugin.EnableShopUnlocksTab),
            ("Overlay Flutuante (F8)", Plugin.EnableUnlockOverlay),
            ("Copiar e Colar Área (F6)", Plugin.EnableAreaCopyPaste),
            ("Replicar Placas (F5)", Plugin.EnableSignSync)
        };

        for (int i = 0; i < defs.Length; i++)
        {
            var itemDef = defs[i];
            var rowObj = UnityEngine.Object.Instantiate(_modsButtonObj, _buttonContainer);
            rowObj.name = $"{ModRowPrefix}{i}";
            rowObj.SetActive(false);

            StripLocalizers(rowObj);
            HideExtraChildIcons(rowObj);

            var toggleItem = new ModToggleItem
            {
                Label = itemDef.label,
                ConfigEntry = itemDef.cfg,
                TextComp = GetPrimaryText(rowObj)
            };
            _toggleItems.Add(toggleItem);
            RefreshToggleLabel(toggleItem);

            var rowBtn = rowObj.GetComponent<Button>() ?? rowObj.GetComponentInChildren<Button>(true);
            if (rowBtn != null)
            {
                var capturedItem = toggleItem;
                var click = new Button.ButtonClickedEvent();
                click.AddListener(DelegateSupport.ConvertDelegate<UnityAction>(new Action(() =>
                {
                    OnToggleClicked(capturedItem);
                })));
                rowBtn.onClick = click;
                rowBtn.interactable = true;
            }

            _modMenuRowObjs.Add(rowObj);
        }

        // Add clean "Voltar" button at the bottom of the same list
        var backObj = UnityEngine.Object.Instantiate(_modsButtonObj, _buttonContainer);
        backObj.name = $"{ModRowPrefix}Back";
        backObj.SetActive(false);

        StripLocalizers(backObj);
        HideExtraChildIcons(backObj);
        SetButtonText(backObj, "◀ Voltar");

        var backBtn = backObj.GetComponent<Button>() ?? backObj.GetComponentInChildren<Button>(true);
        if (backBtn != null)
        {
            var click = new Button.ButtonClickedEvent();
            click.AddListener(DelegateSupport.ConvertDelegate<UnityAction>(new Action(CloseInternal)));
            backBtn.onClick = click;
            backBtn.interactable = true;
        }

        _modMenuRowObjs.Add(backObj);
    }

    [HideFromIl2Cpp]
    private void CloseInternal()
    {
        if (!_isOpen) return;

        _isOpen = false;
        _blockPauseBackUntil = Time.unscaledTime + 0.25f;

        // 1. Hide all Mod Menu rows
        for (int i = 0; i < _modMenuRowObjs.Count; i++)
        {
            if (_modMenuRowObjs[i] != null)
            {
                _modMenuRowObjs[i].SetActive(false);
            }
        }

        // 2. Restore all original Pause Menu buttons exactly as they were
        for (int i = 0; i < _hiddenPauseChildren.Count; i++)
        {
            if (_hiddenPauseChildren[i] != null)
            {
                _hiddenPauseChildren[i].SetActive(true);
            }
        }
        _hiddenPauseChildren.Clear();

        // 3. Restore original farm title plaque
        if (_injectedPauseScreen != null)
        {
            try
            {
                if (_injectedPauseScreen.FarmTitleLabel != null && !string.IsNullOrEmpty(_originalTitleText))
                {
                    _injectedPauseScreen.FarmTitleLabel.text = _originalTitleText;
                }
                _injectedPauseScreen.UpdateTitle();
            }
            catch { }
        }

        if (_buttonContainer != null)
        {
            RebuildLayout(_buttonContainer);
            if (_buttonContainer.parent != null) RebuildLayout(_buttonContainer.parent);
        }

        if (_modsButtonObj != null)
        {
            SelectUiObject(_modsButtonObj);
        }
    }

    [HideFromIl2Cpp]
    private void ResetState()
    {
        _isOpen = false;
        _injectedPauseScreen = null;
        _buttonContainer = null;
        _modsButtonObj = null;
        _originalTitleText = null;
        _hiddenPauseChildren.Clear();
        _modMenuRowObjs.Clear();
        _toggleItems.Clear();
    }

    [HideFromIl2Cpp]
    private static bool IsModRow(GameObject go)
    {
        return go != null && go.name != null && go.name.StartsWith(ModRowPrefix, StringComparison.Ordinal);
    }

    [HideFromIl2Cpp]
    private static void OnToggleClicked(ModToggleItem item)
    {
        if (item == null || item.ConfigEntry == null) return;

        item.ConfigEntry.Value = !item.ConfigEntry.Value;

        try
        {
            Plugin.Instance?.Config?.Save();
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"Erro ao salvar configuração: {ex.Message}");
        }

        RefreshToggleLabel(item);
        BlueprintHudBridge.RequestHudRefresh();
        Plugin.Logger?.LogInfo($"Mod Menu: '{item.Label}' -> {(item.ConfigEntry.Value ? "Ativado" : "Desativado")}");
    }

    [HideFromIl2Cpp]
    private static void RefreshToggleLabel(ModToggleItem item)
    {
        if (item == null || item.TextComp == null || item.ConfigEntry == null) return;

        bool enabled = item.ConfigEntry.Value;
        string stateTag = enabled
            ? "<color=#1B6E2D><b>Ativado</b></color>"
            : "<color=#A82424><b>Desativado</b></color>";

        item.TextComp.text = $"{item.Label}  —  {stateTag}";
    }

    [HideFromIl2Cpp]
    private static Transform FindMainMenuButtonContainer(Transform root, Button excludeButton, out Button templateButton)
    {
        templateButton = null;
        var allButtons = root.GetComponentsInChildren<Button>(true);
        if (allButtons == null || allButtons.Length == 0) return null;

        var counts = new Dictionary<IntPtr, (Transform parent, int count, Button sample, bool isVertical)>();

        for (int i = 0; i < allButtons.Length; i++)
        {
            var btn = allButtons[i];
            if (btn == null || btn == excludeButton) continue;
            if (btn.gameObject.name == ModsButtonName || IsModRow(btn.gameObject)) continue;

            var parent = btn.transform.parent;
            if (parent == null) continue;

            var tmp = GetPrimaryText(btn.gameObject);
            if (tmp == null) continue;

            IntPtr key = parent.Pointer;
            if (!counts.TryGetValue(key, out var info))
            {
                bool isVert = parent.GetComponent<VerticalLayoutGroup>() != null;
                info = (parent, 0, btn, isVert);
            }
            info.count++;
            // Prefer a later button (like "Sair" / plain button) as the cleanest template
            info.sample = btn;
            counts[key] = info;
        }

        Transform bestParent = null;
        int bestScore = -1;
        Button bestSample = null;

        foreach (var kvp in counts)
        {
            var info = kvp.Value;
            int score = info.count + (info.isVertical ? 10 : 0);
            if (score > bestScore)
            {
                bestScore = score;
                bestParent = info.parent;
                bestSample = info.sample;
            }
        }

        templateButton = bestSample;
        return bestParent;
    }

    [HideFromIl2Cpp]
    private static void HideExtraChildIcons(GameObject buttonObj)
    {
        if (buttonObj == null) return;
        try
        {
            var rootImg = buttonObj.GetComponent<Image>();
            var imgs = buttonObj.GetComponentsInChildren<Image>(true);
            if (imgs == null) return;

            for (int i = 0; i < imgs.Length; i++)
            {
                var img = imgs[i];
                if (img == null || img == rootImg) continue;

                // Hide small icon sub-images (like gear/backpack/play icons) while keeping full-size background/highlight images
                var rt = img.rectTransform;
                if (rt != null && rt.rect.width > 0f && rt.rect.width < 64f && rt.rect.height > 0f && rt.rect.height < 64f)
                {
                    img.gameObject.SetActive(false);
                }
            }
        }
        catch { }
    }

    [HideFromIl2Cpp]
    private static TextMeshProUGUI GetPrimaryText(GameObject go)
    {
        if (go == null) return null;
        var tmps = go.GetComponentsInChildren<TextMeshProUGUI>(true);
        if (tmps == null || tmps.Length == 0) return null;
        return tmps[tmps.Length - 1];
    }

    [HideFromIl2Cpp]
    private static void SetButtonText(GameObject go, string text)
    {
        if (go == null) return;
        var tmps = go.GetComponentsInChildren<TextMeshProUGUI>(true);
        if (tmps == null || tmps.Length == 0) return;
        for (int i = 0; i < tmps.Length; i++)
        {
            if (tmps[i] != null) tmps[i].text = (i == tmps.Length - 1) ? text : string.Empty;
        }
    }

    [HideFromIl2Cpp]
    private static void StripLocalizers(GameObject root)
    {
        DestroyAllImmediate<UILocalizeLabel>(root);
        DestroyAllImmediate<UILocalizeLabel_Dialog>(root);
        DestroyAllImmediate<UILocalizeLabel_PS4>(root);
        DestroyAllImmediate<UILocalizeLabel_Sprite>(root);
        DestroyAllImmediate<UILocalizeSprite>(root);
    }

    [HideFromIl2Cpp]
    private static void DestroyAllImmediate<T>(GameObject root) where T : Component
    {
        try
        {
            var comps = root.GetComponentsInChildren<T>(true);
            if (comps == null) return;
            for (int i = 0; i < comps.Length; i++)
            {
                if (comps[i] != null) UnityEngine.Object.DestroyImmediate(comps[i]);
            }
        }
        catch { }
    }

    [HideFromIl2Cpp]
    private static void RebuildLayout(Transform t)
    {
        try
        {
            var rt = t != null ? t.TryCast<RectTransform>() : null;
            if (rt != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
            }
        }
        catch { }
    }

    [HideFromIl2Cpp]
    private static void SelectUiObject(GameObject go)
    {
        try
        {
            if (go != null && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(go);
            }
        }
        catch { }
    }
}
