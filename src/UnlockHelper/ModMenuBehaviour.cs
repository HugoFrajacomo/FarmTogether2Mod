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
    private const int ItemsPerPage = 8;
    private const string ModsButtonName = "UnlockHelper_ModsButton";
    private const string ModRowPrefix = "UnlockHelper_ModRow_";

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

    public ModMenuBehaviour(IntPtr ptr) : base(ptr) { }

    internal static ModMenuBehaviour Instance { get; private set; }
    internal static PauseScreen ActivePauseScreen { get; set; }
    internal static bool IsOpen => Instance != null && Instance._isOpen;
    internal static bool ShouldBlockPauseBack => IsOpen || (Instance != null && Time.unscaledTime < Instance._blockPauseBackUntil);

    private sealed class ModToggleItem
    {
        public string Label { get; set; }
        public string GamepadLabel { get; set; }
        public ConfigEntry<bool> ConfigEntry { get; set; }
        public TextMeshProUGUI TextComp { get; set; }
    }

    private PauseScreen _injectedPauseScreen;
    private Transform _buttonContainer;
    private GameObject _modsButtonObj;

    private bool _isOpen;
    private int _currentPage;
    private string _originalTitleText;
    private bool _savedLayoutSpacing;
    private float _originalLayoutSpacing;

    private readonly List<GameObject> _hiddenPauseChildren = new();
    private readonly List<GameObject> _toggleRowObjs = new();
    private readonly List<ModToggleItem> _toggleItems = new();

    private GameObject _navRowObj;
    private Button _prevPageBtn;
    private Button _backNavBtn;
    private Button _nextPageBtn;

    private bool _escWasDown;
    private bool _lastGamepadState;
    private float _blockPauseBackUntil;

    private int TotalPages => Math.Max(1, (_toggleRowObjs.Count + ItemsPerPage - 1) / ItemsPerPage);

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
                if (GamepadHelper.IsGamepad != _lastGamepadState)
                {
                    _lastGamepadState = GamepadHelper.IsGamepad;
                    RefreshCurrentPage(keepSelection: true);
                }

                bool escDown = IsKeyDown(VK_ESCAPE);
                if (escDown && !_escWasDown)
                {
                    CloseInternal();
                }
                else if (TotalPages > 1 && GamepadHelper.ConsumeSinglePress(XboxBtn.LB, 0.16f))
                {
                    ChangePage(-1);
                }
                else if (TotalPages > 1 && GamepadHelper.ConsumeSinglePress(XboxBtn.RB, 0.16f))
                {
                    ChangePage(1);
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
            if (_toggleRowObjs.Count == 0) return;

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

            // 2. Save original farm title plaque text
            if (pauseScreen.FarmTitleLabel != null)
            {
                _originalTitleText = pauseScreen.FarmTitleLabel.text;
            }

            // 3. Keep clean spacing for up to 8 toggles + 1 nav bar row
            var vlg = _buttonContainer.GetComponent<VerticalLayoutGroup>();
            if (vlg != null)
            {
                if (!_savedLayoutSpacing)
                {
                    _originalLayoutSpacing = vlg.spacing;
                    _savedLayoutSpacing = true;
                }
                vlg.spacing = Mathf.Min(_originalLayoutSpacing, 6f);
            }

            _isOpen = true;
            _currentPage = 0;
            _escWasDown = IsKeyDown(VK_ESCAPE);

            RefreshCurrentPage();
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
        if (_toggleRowObjs.Count > 0 && _toggleRowObjs[0] != null && _navRowObj != null) return;

        _toggleRowObjs.Clear();
        _toggleItems.Clear();
        _navRowObj = null;
        _prevPageBtn = null;
        _backNavBtn = null;
        _nextPageBtn = null;

        if (_buttonContainer == null || _modsButtonObj == null) return;

        var defs = new (string label, string padLabel, ConfigEntry<bool> cfg)[]
        {
            ("Indicadores na Loja", "Indicadores na Loja", Plugin.EnableShopBadges),
            ("Ordenação na Loja", "Ordenação na Loja", Plugin.EnableShopSortPriority),
            ("Aba \"Desbloqueios\"", "Aba \"Desbloqueios\"", Plugin.EnableShopUnlocksTab),
            ("Aba \"Cores\" na Loja", "Aba \"Cores\" na Loja", Plugin.EnableShopColorsTab),
            ("Aba \"DLCs\" (Preview)", "Aba \"DLCs\" (Preview)", Plugin.EnableShopDlcPreviewTab),
            ("Detalhes de Desbloqueio", "Detalhes de Desbloqueio", Plugin.EnableShopUnlockDetails),
            ("Lucro e XP por Hora", "Lucro e XP por Hora", Plugin.EnableShopProfitPerHour),
            ("Alertas de Missão na Loja", "Alertas de Missão na Loja", Plugin.EnableShopQuestAlerts),
            ("Overlay Flutuante (F8)", $"Overlay ({GamepadHelper.GetTmpChord(XboxBtn.LS, XboxBtn.LB)})", Plugin.EnableUnlockOverlay),
            ("Copiar e Colar Área (F6)", $"Copiar/Colar ({GamepadHelper.GetTmpChord(XboxBtn.LS, XboxBtn.X)})", Plugin.EnableAreaCopyPaste),
            ("Replicar Placas (F5)", $"Replicar Placas ({GamepadHelper.GetTmpSprite(XboxBtn.RB)})", Plugin.EnableSignSync),
            ("Presets de Blueprints", $"Presets ({GamepadHelper.GetTmpChord(XboxBtn.LS, XboxBtn.RB)})", Plugin.EnableBlueprintPresets),
            ("Alcance Aspersores/Peões", "Alcance Aspersores/Peões", Plugin.EnableCoverageOverlay),
            ("Reciclar Área (F4)", $"Reciclar Área ({GamepadHelper.GetTmpChord(XboxBtn.LS, XboxBtn.B)})", Plugin.EnableAreaRecycle),
            ("Terreno em Área", "Terreno em Área", Plugin.EnableAreaTerraform),
            ("Áreas dos Ajudantes no Mapa", "Áreas dos Ajudantes no Mapa", Plugin.EnableFarmhandMapOverlay),
            ("Itens de Evento (F11)", $"Itens de Evento ({GamepadHelper.GetTmpChord(XboxBtn.LS, XboxBtn.Back)})", Plugin.EnableEventUnlocker)
        };

        float rowHeight = ComputeRowHeight(_modsButtonObj);

        for (int i = 0; i < defs.Length; i++)
        {
            var itemDef = defs[i];
            var rowObj = UnityEngine.Object.Instantiate(_modsButtonObj, _buttonContainer);
            rowObj.name = $"{ModRowPrefix}{i}";
            rowObj.SetActive(false);

            StripLocalizers(rowObj);
            HideExtraChildIcons(rowObj);
            ApplyRowSizing(rowObj, rowHeight);

            var toggleItem = new ModToggleItem
            {
                Label = itemDef.label,
                GamepadLabel = itemDef.padLabel,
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

            _toggleRowObjs.Add(rowObj);
        }

        CreateNavigationRow(rowHeight);
    }

    [HideFromIl2Cpp]
    private void CreateNavigationRow(float rowHeight)
    {
        _navRowObj = new GameObject($"{ModRowPrefix}NavRow");
        _navRowObj.transform.SetParent(_buttonContainer, false);
        _navRowObj.SetActive(false);

        _navRowObj.AddComponent<RectTransform>();

        var hlg = _navRowObj.AddComponent<HorizontalLayoutGroup>();
        hlg.spacing = 6f;
        hlg.childAlignment = TextAnchor.MiddleCenter;
        hlg.childControlWidth = true;
        hlg.childControlHeight = true;
        hlg.childForceExpandWidth = true;
        hlg.childForceExpandHeight = true;

        var navLe = _navRowObj.AddComponent<LayoutElement>();
        navLe.preferredHeight = rowHeight;
        navLe.minHeight = rowHeight;
        navLe.flexibleWidth = 1f;

        _prevPageBtn = CreateNavButton("Prev", "◀ Ant.", 0.95f, rowHeight, () => ChangePage(-1));
        _backNavBtn = CreateNavButton("Back", "Voltar", 1.15f, rowHeight, CloseInternal);
        _nextPageBtn = CreateNavButton("Next", "Próx. ▶", 0.95f, rowHeight, () => ChangePage(1));
    }

    [HideFromIl2Cpp]
    private Button CreateNavButton(string suffix, string text, float flexWidth, float rowHeight, Action onClick)
    {
        var btnObj = UnityEngine.Object.Instantiate(_modsButtonObj, _navRowObj.transform);
        btnObj.name = $"{ModRowPrefix}Nav_{suffix}";
        btnObj.SetActive(true);

        StripLocalizers(btnObj);
        HideExtraChildIcons(btnObj);

        var le = btnObj.GetComponent<LayoutElement>() ?? btnObj.AddComponent<LayoutElement>();
        le.preferredHeight = rowHeight;
        le.minHeight = rowHeight;
        le.minWidth = 60f;
        le.flexibleWidth = flexWidth;

        SetButtonText(btnObj, text);
        var tmp = GetPrimaryText(btnObj);
        if (tmp != null)
        {
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 13f;
            tmp.fontSizeMax = Mathf.Clamp(tmp.fontSize * 0.90f, 16f, 24f);
        }

        var uiBtn = btnObj.GetComponent<Button>() ?? btnObj.GetComponentInChildren<Button>(true);
        if (uiBtn != null)
        {
            var click = new Button.ButtonClickedEvent();
            click.AddListener(DelegateSupport.ConvertDelegate<UnityAction>(onClick));
            uiBtn.onClick = click;
            uiBtn.interactable = true;
        }

        return uiBtn;
    }

    [HideFromIl2Cpp]
    private void ChangePage(int delta)
    {
        if (!_isOpen) return;

        int nextPage = Math.Clamp(_currentPage + delta, 0, TotalPages - 1);
        if (nextPage == _currentPage) return;

        _currentPage = nextPage;
        RefreshCurrentPage();
    }

    [HideFromIl2Cpp]
    private void RefreshCurrentPage(bool keepSelection = false)
    {
        if (!_isOpen || _toggleRowObjs.Count == 0) return;

        bool pad = GamepadHelper.IsGamepad;
        _lastGamepadState = pad;

        int totalPages = TotalPages;
        _currentPage = Math.Clamp(_currentPage, 0, totalPages - 1);

        int start = _currentPage * ItemsPerPage;
        int end = Math.Min(_toggleRowObjs.Count, start + ItemsPerPage);

        GameObject firstVisible = null;
        for (int i = 0; i < _toggleRowObjs.Count; i++)
        {
            var rowObj = _toggleRowObjs[i];
            if (rowObj == null) continue;

            bool visible = i >= start && i < end;
            if (visible)
            {
                RefreshToggleLabel(_toggleItems[i]);
                if (firstVisible == null) firstVisible = rowObj;
            }
            if (rowObj.activeSelf != visible)
            {
                rowObj.SetActive(visible);
            }
        }

        if (_navRowObj != null)
        {
            _navRowObj.transform.SetAsLastSibling();
            _navRowObj.SetActive(true);

            bool multiPage = totalPages > 1;
            if (_prevPageBtn != null)
            {
                _prevPageBtn.gameObject.SetActive(multiPage);
                _prevPageBtn.interactable = _currentPage > 0;
                SetButtonText(_prevPageBtn.gameObject, pad
                    ? $"{GamepadHelper.GetTmpSprite(XboxBtn.LB)} Ant."
                    : "◀ Ant.");
            }
            if (_backNavBtn != null)
            {
                SetButtonText(_backNavBtn.gameObject, pad
                    ? $"{GamepadHelper.GetTmpSprite(XboxBtn.B)} Voltar"
                    : "Voltar");
            }
            if (_nextPageBtn != null)
            {
                _nextPageBtn.gameObject.SetActive(multiPage);
                _nextPageBtn.interactable = _currentPage < totalPages - 1;
                SetButtonText(_nextPageBtn.gameObject, pad
                    ? $"Próx. {GamepadHelper.GetTmpSprite(XboxBtn.RB)}"
                    : "Próx. ▶");
            }
        }

        if (_injectedPauseScreen != null && _injectedPauseScreen.FarmTitleLabel != null)
        {
            _injectedPauseScreen.FarmTitleLabel.text = totalPages > 1
                ? $"MODS ({_currentPage + 1}/{totalPages})"
                : "MODS";
        }

        if (_navRowObj != null) RebuildLayout(_navRowObj.transform);
        if (_buttonContainer != null)
        {
            RebuildLayout(_buttonContainer);
            if (_buttonContainer.parent != null) RebuildLayout(_buttonContainer.parent);
        }

        if (!keepSelection && firstVisible != null)
        {
            SelectUiObject(firstVisible);
        }
    }

    [HideFromIl2Cpp]
    private void CloseInternal()
    {
        if (!_isOpen) return;

        _isOpen = false;
        _blockPauseBackUntil = Time.unscaledTime + 0.25f;

        for (int i = 0; i < _toggleRowObjs.Count; i++)
        {
            if (_toggleRowObjs[i] != null)
            {
                _toggleRowObjs[i].SetActive(false);
            }
        }

        if (_navRowObj != null)
        {
            _navRowObj.SetActive(false);
        }

        for (int i = 0; i < _hiddenPauseChildren.Count; i++)
        {
            if (_hiddenPauseChildren[i] != null)
            {
                _hiddenPauseChildren[i].SetActive(true);
            }
        }
        _hiddenPauseChildren.Clear();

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
            if (_savedLayoutSpacing)
            {
                var vlg = _buttonContainer.GetComponent<VerticalLayoutGroup>();
                if (vlg != null) vlg.spacing = _originalLayoutSpacing;
            }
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
        _currentPage = 0;
        _injectedPauseScreen = null;
        _buttonContainer = null;
        _modsButtonObj = null;
        _originalTitleText = null;
        _savedLayoutSpacing = false;
        _navRowObj = null;
        _prevPageBtn = null;
        _backNavBtn = null;
        _nextPageBtn = null;
        _hiddenPauseChildren.Clear();
        _toggleRowObjs.Clear();
        _toggleItems.Clear();
    }

    [HideFromIl2Cpp]
    private static float ComputeRowHeight(GameObject templateObj)
    {
        try
        {
            var rt = templateObj != null ? templateObj.GetComponent<RectTransform>() : null;
            if (rt != null && rt.rect.height > 10f)
            {
                return Mathf.Clamp(rt.rect.height * 0.86f, 38f, 48f);
            }
        }
        catch { }
        return 42f;
    }

    [HideFromIl2Cpp]
    private static void ApplyRowSizing(GameObject rowObj, float preferredHeight)
    {
        if (rowObj == null) return;
        try
        {
            var le = rowObj.GetComponent<LayoutElement>() ?? rowObj.AddComponent<LayoutElement>();
            le.preferredHeight = preferredHeight;
            le.minHeight = preferredHeight;

            var tmp = GetPrimaryText(rowObj);
            if (tmp != null)
            {
                tmp.enableAutoSizing = true;
                tmp.fontSizeMin = 13f;
                tmp.fontSizeMax = Mathf.Clamp(tmp.fontSize * 0.90f, 16f, 25f);
            }
        }
        catch { }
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

        string displayLabel = (GamepadHelper.IsGamepad && !string.IsNullOrEmpty(item.GamepadLabel))
            ? item.GamepadLabel
            : item.Label;

        item.TextComp.text = $"{displayLabel}  —  {stateTag}";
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
