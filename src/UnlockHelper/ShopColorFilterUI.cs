using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Logic.Farm;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace UnlockHelper;

/// <summary>
/// Renders a 100% native Unity UI color swatch bar + [V] footer cycle button inside ShopFarmScreen
/// whenever the custom "Cores" tab is active.
/// Uses WorldCorners of the item ScrollRect projected onto the Shop root so no Mask or HorizontalLayoutGroup
/// can ever clip or squish the swatch bar on 16:9 or Ultrawide displays.
/// </summary>
public class ShopColorFilterUI : MonoBehaviour
{
    private const int VK_V = 0x56;
    private const float BarHeight = 42f;
    private const string BarName = "UnlockHelper_ColorFilterBar";
    private const string FooterBtnName = "UnlockHelper_ColorFooterBtn";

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

    public ShopColorFilterUI(IntPtr ptr) : base(ptr) { }

    internal static ShopColorFilterUI Instance { get; private set; }
    internal static ShopColorFilter CurrentFilter { get; private set; } = ShopColorFilter.All;

    private ShopFarmScreen _boundShop;
    private RectTransform _shopRt;
    private ScrollRect _scrollRect;
    private RectTransform _scrollRt;
    private float _origScrollOffsetMaxY;
    private bool _scrollShifted;
    private bool _needsBarAlign;

    private GameObject _barObj;
    private RectTransform _barRt;
    private TextMeshProUGUI _statusLabel;
    private GameObject _footerBtnObj;

    private readonly Dictionary<ShopColorFilter, (Image ring, Image fill, GameObject obj)> _swatchVisuals = new();

    private static Sprite _circleSprite;
    private static Sprite _roundedRectSprite;

    private bool _vWasDown;
    private bool _lastGamepadState;
    private float _nextShopScanTime;
    private float _diagLogAtTime;
    private bool _diagPending;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        RestoreScrollLayout();
        if (Instance == this) Instance = null;
    }

    internal static void OnShopCategoryChanged(ShopFarmScreen shop)
    {
        Instance?.SyncForShop(shop);
    }

    private void Update()
    {
        if (_boundShop == null)
        {
            if (Time.unscaledTime >= _nextShopScanTime)
            {
                _nextShopScanTime = Time.unscaledTime + 0.25f;
                try
                {
                    var found = UnityEngine.Object.FindObjectOfType<ShopFarmScreen>();
                    if (found != null && found.gameObject != null && found.gameObject.activeInHierarchy &&
                        ShopBadgePatch.IsShopOnColorsTab(found))
                    {
                        SyncForShop(found);
                    }
                }
                catch { }
            }
            return;
        }

        bool shopAlive = false;
        try
        {
            shopAlive = _boundShop.gameObject != null && _boundShop.gameObject.activeInHierarchy;
        }
        catch { shopAlive = false; }

        if (!shopAlive)
        {
            HideUI("shopAlive=false");
            _boundShop = null;
            _vWasDown = false;
            return;
        }

        bool onColorsTab = ShopBadgePatch.IsShopOnColorsTab(_boundShop);
        if (!onColorsTab)
        {
            if ((_barObj != null && _barObj.activeSelf) || (_footerBtnObj != null && _footerBtnObj.activeSelf))
            {
                HideUI($"notColorsTab(curCat={_boundShop.currentCategory})");
            }
            _vWasDown = false;
            return;
        }

        // Ensure bar & footer stay shown and scroll shifted whenever on the Colors tab
        if (_barObj == null || !_barObj.activeSelf || (_footerBtnObj != null && !_footerBtnObj.activeSelf))
        {
            SyncForShop(_boundShop);
        }

        if (_needsBarAlign)
        {
            AlignBarOverScrollTop();
        }

        if (_diagPending && Time.unscaledTime >= _diagLogAtTime)
        {
            _diagPending = false;
            LogDiagnosticSnapshot();
        }

        if (GamepadHelper.IsGamepad != _lastGamepadState)
        {
            _lastGamepadState = GamepadHelper.IsGamepad;
            RefreshSwatchVisuals();
        }

        if (!Application.isFocused || !_boundShop.interactable)
        {
            _vWasDown = false;
            return;
        }

        bool vDown = IsKeyDown(VK_V);
        bool padNext = GamepadHelper.ConsumeSinglePress(XboxBtn.RS, 0.18f) || GamepadHelper.RStickRightRepeated;
        bool padPrev = GamepadHelper.RStickLeftRepeated;

        if ((vDown && !_vWasDown) || padNext)
        {
            CycleColorByStep(_boundShop, 1);
        }
        else if (padPrev)
        {
            CycleColorByStep(_boundShop, -1);
        }
        _vWasDown = vDown;
    }

    [HideFromIl2Cpp]
    private void LogDiagnosticSnapshot()
    {
        try
        {
            string barInfo = _barObj == null
                ? "null"
                : $"activeSelf={_barObj.activeSelf}, activeHier={_barObj.activeInHierarchy}, pos={_barRt?.localPosition}, size={_barRt?.rect.size}, sib={_barObj.transform.GetSiblingIndex()}/{_barObj.transform.parent?.childCount}";
            string footerInfo = _footerBtnObj == null
                ? "null"
                : $"activeSelf={_footerBtnObj.activeSelf}, activeHier={_footerBtnObj.activeInHierarchy}, parent='{_footerBtnObj.transform.parent?.name}'(active={_footerBtnObj.transform.parent?.gameObject.activeInHierarchy})";
            string scrollInfo = _scrollRt == null ? "null" : $"offsetMaxY={_scrollRt.offsetMax.y:0.#}";
            Plugin.Logger?.LogInfo($"ShopColorFilterUI SNAPSHOT (+0.4s): curCat={_boundShop?.currentCategory} | bar=[{barInfo}] | footer=[{footerInfo}] | scroll=[{scrollInfo}]");
        }
        catch { }
    }

    [HideFromIl2Cpp]
    private void SyncForShop(ShopFarmScreen shop)
    {
        if (shop == null || shop.gameObject == null) return;

        bool onColorsTab = ShopBadgePatch.IsShopOnColorsTab(shop);
        if (!onColorsTab)
        {
            if (_boundShop == shop) HideUI($"SyncForShop(curCat={shop.currentCategory})");
            return;
        }

        try
        {
            ColorVariantCatalog.EnsureRefreshed(FarmData.CurrentFarm);
            EnsureBuilt(shop);
            ShowUI();
            RefreshSwatchVisuals();
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"ShopColorFilterUI SyncForShop erro: {ex.Message}");
        }
    }

    [HideFromIl2Cpp]
    private void SelectColor(ShopFarmScreen shop, ShopColorFilter filter)
    {
        if (CurrentFilter == filter) return;

        CurrentFilter = filter;
        RefreshSwatchVisuals();

        try
        {
            if (shop != null && shop.gameObject != null && shop.gameObject.activeInHierarchy)
            {
                if (ShopBadgePatch.TryGetColorsTabIndex(shop, out int colorsIdx))
                {
                    shop.setCategory(colorsIdx, true);
                }
                else
                {
                    shop.RefreshCurrentCategory();
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"ShopColorFilterUI RefreshCurrentCategory erro: {ex.Message}");
        }
    }

    [HideFromIl2Cpp]
    private void CycleNextColor(ShopFarmScreen shop)
    {
        CycleColorByStep(shop, 1);
    }

    [HideFromIl2Cpp]
    private void CycleColorByStep(ShopFarmScreen shop, int direction)
    {
        ColorVariantCatalog.EnsureRefreshed(FarmData.CurrentFarm);

        int len = ColorVariantCatalog.Swatches.Length;
        int idx = 0;
        for (int i = 0; i < len; i++)
        {
            if (ColorVariantCatalog.Swatches[i].Filter == CurrentFilter)
            {
                idx = i;
                break;
            }
        }

        int dir = direction >= 0 ? 1 : -1;
        for (int step = 1; step <= len; step++)
        {
            int nextIdx = ((idx + step * dir) % len + len) % len;
            var candidate = ColorVariantCatalog.Swatches[nextIdx].Filter;
            if (candidate == ShopColorFilter.All || ColorVariantCatalog.GetCountForFilter(candidate) > 0)
            {
                SelectColor(shop, candidate);
                return;
            }
        }
    }

    [HideFromIl2Cpp]
    private void EnsureBuilt(ShopFarmScreen shop)
    {
        if (_boundShop == shop && _barObj != null) return;

        RestoreScrollLayout();
        _swatchVisuals.Clear();
        _boundShop = shop;
        _shopRt = shop.GetComponent<RectTransform>() ?? shop.transform.TryCast<RectTransform>();
        _scrollRect = null;
        _scrollRt = null;
        _barObj = null;
        _barRt = null;
        _footerBtnObj = null;

        // Locate the ScrollRect containing the shop's item grid
        Transform rootSearch = shop.ButtonRoot != null ? shop.ButtonRoot : shop.transform;
        _scrollRect = rootSearch.GetComponentInParent<ScrollRect>() ?? shop.GetComponentInChildren<ScrollRect>(true);
        if (_scrollRect != null)
        {
            _scrollRt = _scrollRect.GetComponent<RectTransform>();
            if (_scrollRt != null)
            {
                _origScrollOffsetMaxY = _scrollRt.offsetMax.y;
            }
        }

        if (_shopRt == null) return;

        // Grab an existing TMP component to clone cleanly (avoids LiberationSans SDF warning)
        TextMeshProUGUI sampleTmp = shop.GetComponentInChildren<TextMeshProUGUI>(true);
        EnsureProceduralSprites();

        var existingBar = shop.transform.Find(BarName);
        if (existingBar != null)
        {
            UnityEngine.Object.Destroy(existingBar.gameObject);
        }

        // Attach directly to the Shop root (outside Masks and HorizontalLayoutGroups) so it is NEVER clipped or squished
        _barObj = new GameObject(BarName);
        _barObj.transform.SetParent(shop.transform, false);
        _barObj.SetActive(false);

        _barRt = _barObj.AddComponent<RectTransform>();
        _barRt.anchorMin = new Vector2(0.5f, 0.5f);
        _barRt.anchorMax = new Vector2(0.5f, 0.5f);
        _barRt.pivot = new Vector2(0.5f, 1f);
        _barRt.sizeDelta = new Vector2(760f, BarHeight);

        var ignoreLe = _barObj.AddComponent<LayoutElement>();
        ignoreLe.ignoreLayout = true;

        var barBg = _barObj.AddComponent<Image>();
        barBg.sprite = _roundedRectSprite;
        barBg.type = Image.Type.Sliced;
        barBg.color = new Color(0.32f, 0.18f, 0.08f, 0.94f);

        var hlg = _barObj.AddComponent<HorizontalLayoutGroup>();
        hlg.spacing = 7f;
        hlg.padding = new RectOffset(12, 12, 5, 5);
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = false;
        hlg.childControlHeight = false;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        for (int i = 0; i < ColorVariantCatalog.Swatches.Length; i++)
        {
            var sw = ColorVariantCatalog.Swatches[i];
            if (sw.Filter == ShopColorFilter.All)
            {
                CreateAllPillButton(shop, sw, sampleTmp);
            }
            else
            {
                CreateColorCircleButton(shop, sw);
            }
        }

        // Right-side status label showing active color name & count
        var labelObj = CreateCleanTmpObject("StatusLabel", _barObj.transform, sampleTmp, out _statusLabel);
        var labelRt = labelObj.GetComponent<RectTransform>() ?? labelObj.AddComponent<RectTransform>();
        labelRt.anchorMin = new Vector2(0f, 0.5f);
        labelRt.anchorMax = new Vector2(0f, 0.5f);
        labelRt.pivot = new Vector2(0f, 0.5f);
        labelRt.sizeDelta = new Vector2(180f, 30f);

        if (_statusLabel != null)
        {
            _statusLabel.alignment = TextAlignmentOptions.MidlineLeft;
            _statusLabel.enableAutoSizing = false;
            _statusLabel.fontSize = 16f;
            _statusLabel.fontStyle = FontStyles.Bold;
            _statusLabel.color = new Color(1.0f, 0.95f, 0.82f, 1f);
            _statusLabel.enableWordWrapping = false;
            _statusLabel.raycastTarget = false;
        }

        BuildFooterButton(shop);
        _needsBarAlign = true;
    }

    [HideFromIl2Cpp]
    private void AlignBarOverScrollTop()
    {
        if (_barObj == null || _barRt == null || _shopRt == null)
        {
            _needsBarAlign = false;
            return;
        }

        try
        {
            Canvas.ForceUpdateCanvases();

            if (_scrollRt != null)
            {
                // Measure the unshifted top edge of the ScrollRect in shop-local coordinates
                var corners = new Il2CppStructArray<Vector3>(4);
                _scrollRt.GetWorldCorners(corners);
                // corners[1] = top-left, corners[2] = top-right (currently shifted down if _scrollShifted)
                Vector3 tl = _shopRt.InverseTransformPoint(corners[1]);
                Vector3 tr = _shopRt.InverseTransformPoint(corners[2]);
                float width = Math.Abs(tr.x - tl.x);

                if (width > 100f)
                {
                    float topY = _scrollShifted ? (tl.y + BarHeight + 4f) : tl.y;
                    float centerX = (tl.x + tr.x) * 0.5f;

                    _barRt.anchorMin = new Vector2(0.5f, 0.5f);
                    _barRt.anchorMax = new Vector2(0.5f, 0.5f);
                    _barRt.pivot = new Vector2(0.5f, 1f);
                    _barRt.sizeDelta = new Vector2(Math.Max(560f, width - 8f), BarHeight);
                    _barRt.localPosition = new Vector3(centerX, topY - 2f, 0f);
                    _barObj.transform.SetAsLastSibling();

                    _needsBarAlign = false;
                    Plugin.Logger?.LogInfo($"ShopColorFilterUI alinhado: width={_barRt.sizeDelta.x:0.#}, pos=({centerX:0.#},{topY - 2f:0.#}), footerActive={_footerBtnObj != null && _footerBtnObj.activeInHierarchy}");
                }
            }
        }
        catch (Exception ex)
        {
            _needsBarAlign = false;
            Plugin.Logger?.LogWarning($"ShopColorFilterUI AlignBarOverScrollTop erro: {ex.Message}");
        }
    }

    [HideFromIl2Cpp]
    private void CreateAllPillButton(ShopFarmScreen shop, ColorSwatchInfo sw, TextMeshProUGUI sampleTmp)
    {
        var btnObj = new GameObject("Swatch_All");
        btnObj.transform.SetParent(_barObj.transform, false);
        var rt = btnObj.AddComponent<RectTransform>();
        rt.sizeDelta = new Vector2(72f, 30f);

        var ringImg = btnObj.AddComponent<Image>();
        ringImg.sprite = _roundedRectSprite;
        ringImg.type = Image.Type.Sliced;
        ringImg.color = new Color(1.0f, 0.88f, 0.32f, 1f);

        var innerObj = new GameObject("Inner");
        innerObj.transform.SetParent(btnObj.transform, false);
        var innerRt = innerObj.AddComponent<RectTransform>();
        innerRt.anchorMin = Vector2.zero;
        innerRt.anchorMax = Vector2.one;
        innerRt.offsetMin = new Vector2(2.5f, 2.5f);
        innerRt.offsetMax = new Vector2(-2.5f, -2.5f);

        var fillImg = innerObj.AddComponent<Image>();
        fillImg.sprite = _roundedRectSprite;
        fillImg.type = Image.Type.Sliced;
        fillImg.color = sw.SwatchColor;
        fillImg.raycastTarget = false;

        var txtObj = CreateCleanTmpObject("Text", innerObj.transform, sampleTmp, out var tmp);
        var txtRt = txtObj.GetComponent<RectTransform>() ?? txtObj.AddComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = Vector2.zero;
        txtRt.offsetMax = Vector2.zero;

        if (tmp != null)
        {
            tmp.text = sw.Label;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableAutoSizing = false;
            tmp.fontSize = 14f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = new Color(0.22f, 0.12f, 0.06f, 1f);
            tmp.raycastTarget = false;
        }

        var btn = btnObj.AddComponent<Button>();
        btn.targetGraphic = fillImg;
        var capturedShop = shop;
        var click = new Button.ButtonClickedEvent();
        click.AddListener(DelegateSupport.ConvertDelegate<UnityAction>(new Action(() =>
        {
            SelectColor(capturedShop, ShopColorFilter.All);
        })));
        btn.onClick = click;

        _swatchVisuals[ShopColorFilter.All] = (ringImg, fillImg, btnObj);
    }

    [HideFromIl2Cpp]
    private void CreateColorCircleButton(ShopFarmScreen shop, ColorSwatchInfo sw)
    {
        var btnObj = new GameObject($"Swatch_{sw.Filter}");
        btnObj.transform.SetParent(_barObj.transform, false);
        var rt = btnObj.AddComponent<RectTransform>();
        rt.sizeDelta = new Vector2(30f, 30f);

        var ringImg = btnObj.AddComponent<Image>();
        ringImg.sprite = _circleSprite;
        ringImg.color = new Color(0.20f, 0.11f, 0.06f, 0.90f);

        var innerObj = new GameObject("Fill");
        innerObj.transform.SetParent(btnObj.transform, false);
        var innerRt = innerObj.AddComponent<RectTransform>();
        innerRt.anchorMin = Vector2.zero;
        innerRt.anchorMax = Vector2.one;
        innerRt.offsetMin = new Vector2(3.5f, 3.5f);
        innerRt.offsetMax = new Vector2(-3.5f, -3.5f);

        var fillImg = innerObj.AddComponent<Image>();
        fillImg.sprite = _circleSprite;
        fillImg.color = sw.SwatchColor;
        fillImg.raycastTarget = false;

        var btn = btnObj.AddComponent<Button>();
        btn.targetGraphic = fillImg;
        var capturedShop = shop;
        var capturedFilter = sw.Filter;
        var click = new Button.ButtonClickedEvent();
        click.AddListener(DelegateSupport.ConvertDelegate<UnityAction>(new Action(() =>
        {
            SelectColor(capturedShop, capturedFilter);
        })));
        btn.onClick = click;

        _swatchVisuals[sw.Filter] = (ringImg, fillImg, btnObj);
    }

    [HideFromIl2Cpp]
    private void BuildFooterButton(ShopFarmScreen shop)
    {
        // Prefer VariantButton or SortSelector's active footer container so the cloned button is guaranteed visible
        GameObject template = null;
        if (shop.VariantButton != null && shop.VariantButton.gameObject != null)
        {
            template = shop.VariantButton.gameObject;
        }
        else if (shop.StatsButton != null)
        {
            template = shop.StatsButton;
        }

        if (template == null || template.transform == null || template.transform.parent == null) return;

        Transform footerParent = template.transform.parent;
        var existing = footerParent.Find(FooterBtnName);
        if (existing != null)
        {
            UnityEngine.Object.Destroy(existing.gameObject);
        }

        _footerBtnObj = UnityEngine.Object.Instantiate(template, footerParent);
        _footerBtnObj.name = FooterBtnName;
        _footerBtnObj.SetActive(false);

        int targetIdx = Math.Min(footerParent.childCount - 1, template.transform.GetSiblingIndex() + 1);
        _footerBtnObj.transform.SetSiblingIndex(targetIdx);

        StripLocalizers(_footerBtnObj);

        // Ensure no hidden CanvasGroup or LayoutElement prevents rendering
        var cg = _footerBtnObj.GetComponent<CanvasGroup>();
        if (cg != null)
        {
            cg.alpha = 1f;
            cg.interactable = true;
            cg.blocksRaycasts = true;
        }

        var uiBtn = _footerBtnObj.GetComponent<Button>() ?? _footerBtnObj.GetComponentInChildren<Button>(true);
        if (uiBtn != null)
        {
            var capturedShop = shop;
            var click = new Button.ButtonClickedEvent();
            click.AddListener(DelegateSupport.ConvertDelegate<UnityAction>(new Action(() =>
            {
                CycleNextColor(capturedShop);
            })));
            uiBtn.onClick = click;
            uiBtn.interactable = true;
        }
    }

    [HideFromIl2Cpp]
    private void ShowUI()
    {
        if (_scrollRt != null && !_scrollShifted)
        {
            _scrollRt.offsetMax = new Vector2(_scrollRt.offsetMax.x, _origScrollOffsetMaxY - (BarHeight + 4f));
            _scrollShifted = true;
        }

        if (_barObj != null && !_barObj.activeSelf)
        {
            _barObj.SetActive(true);
        }

        if (_barObj != null)
        {
            _barObj.transform.SetAsLastSibling();
            _needsBarAlign = true;
        }

        if (_footerBtnObj != null && !_footerBtnObj.activeSelf)
        {
            _footerBtnObj.SetActive(true);
            RebuildParentLayout(_footerBtnObj.transform);
        }

        AlignBarOverScrollTop();
        _diagPending = true;
        _diagLogAtTime = Time.unscaledTime + 0.40f;
    }

    [HideFromIl2Cpp]
    private void HideUI(string reason)
    {
        bool wasVisible = (_barObj != null && _barObj.activeSelf) || (_footerBtnObj != null && _footerBtnObj.activeSelf);
        if (wasVisible)
        {
            Plugin.Logger?.LogInfo($"ShopColorFilterUI HideUI: reason={reason}");
        }

        if (_barObj != null && _barObj.activeSelf)
        {
            _barObj.SetActive(false);
        }

        RestoreScrollLayout();

        if (_footerBtnObj != null && _footerBtnObj.activeSelf)
        {
            _footerBtnObj.SetActive(false);
            RebuildParentLayout(_footerBtnObj.transform);
        }
    }

    [HideFromIl2Cpp]
    private void RestoreScrollLayout()
    {
        if (_scrollShifted && _scrollRt != null)
        {
            try
            {
                _scrollRt.offsetMax = new Vector2(_scrollRt.offsetMax.x, _origScrollOffsetMaxY);
            }
            catch { }
        }
        _scrollShifted = false;
    }

    [HideFromIl2Cpp]
    private void RefreshSwatchVisuals()
    {
        Color ringActive = new Color(1.0f, 0.90f, 0.28f, 1f);
        Color ringNormal = new Color(0.20f, 0.11f, 0.06f, 0.90f);

        for (int i = 0; i < ColorVariantCatalog.Swatches.Length; i++)
        {
            var sw = ColorVariantCatalog.Swatches[i];
            if (!_swatchVisuals.TryGetValue(sw.Filter, out var vis)) continue;

            bool isSelected = sw.Filter == CurrentFilter;
            int count = ColorVariantCatalog.GetCountForFilter(sw.Filter);
            bool hasAny = sw.Filter == ShopColorFilter.All || count > 0;

            if (vis.ring != null)
            {
                vis.ring.color = isSelected ? ringActive : ringNormal;
            }

            if (vis.fill != null)
            {
                var c = sw.SwatchColor;
                c.a = hasAny || isSelected ? 1.0f : 0.34f;
                vis.fill.color = c;
            }

            if (vis.obj != null)
            {
                vis.obj.transform.localScale = isSelected ? new Vector3(1.12f, 1.12f, 1f) : Vector3.one;
            }
        }

        var activeInfo = ColorVariantCatalog.GetSwatchInfo(CurrentFilter);
        int activeCount = ColorVariantCatalog.GetCountForFilter(CurrentFilter);
        bool pad = GamepadHelper.IsGamepad;
        _lastGamepadState = pad;

        if (_statusLabel != null)
        {
            _statusLabel.text = pad
                ? $"{GamepadHelper.GetTmpSprite(XboxBtn.RS)} {activeInfo.Label} ({activeCount})"
                : $"{activeInfo.Label} ({activeCount})";
        }

        if (_footerBtnObj != null)
        {
            SetFooterButtonText(_footerBtnObj, "V", GamepadHelper.GetTmpSprite(XboxBtn.RS), $"Cor: {activeInfo.Label}", pad);
            RebuildParentLayout(_footerBtnObj.transform);
        }
    }

    [HideFromIl2Cpp]
    private static GameObject CreateCleanTmpObject(string name, Transform parent, TextMeshProUGUI sampleTmp, out TextMeshProUGUI tmp)
    {
        GameObject obj;
        if (sampleTmp != null)
        {
            obj = UnityEngine.Object.Instantiate(sampleTmp.gameObject, parent);
            obj.name = name;
            StripLocalizers(obj);
            tmp = obj.GetComponent<TextMeshProUGUI>();
        }
        else
        {
            obj = new GameObject(name);
            obj.SetActive(false);
            obj.transform.SetParent(parent, false);
            tmp = obj.AddComponent<TextMeshProUGUI>();
            obj.SetActive(true);
        }
        return obj;
    }

    [HideFromIl2Cpp]
    private static void SetFooterButtonText(GameObject btnObj, string kbKeyLabel, string xboxSpriteTag, string actionLabel, bool isGamepad)
    {
        var tmps = btnObj.GetComponentsInChildren<TextMeshProUGUI>(true);
        if (tmps == null || tmps.Length == 0) return;

        if (tmps.Length == 1)
        {
            tmps[0].text = isGamepad
                ? $"{xboxSpriteTag} {actionLabel}"
                : $"[{kbKeyLabel}] {actionLabel}";
        }
        else
        {
            tmps[0].text = isGamepad ? xboxSpriteTag : kbKeyLabel;
            tmps[1].text = actionLabel;
            for (int i = 2; i < tmps.Length; i++)
            {
                if (tmps[i] != null) tmps[i].text = string.Empty;
            }
        }
    }

    [HideFromIl2Cpp]
    private static void EnsureProceduralSprites()
    {
        if (_circleSprite == null)
        {
            const int sz = 64;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;
            float center = (sz - 1) * 0.5f;
            float radius = sz * 0.48f;

            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01((radius - dist) * 1.4f + 0.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            _circleSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f);
            _circleSprite.hideFlags = HideFlags.HideAndDontSave;
        }

        if (_roundedRectSprite == null)
        {
            const int sz = 32;
            const int r = 8;
            var tex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
            tex.hideFlags = HideFlags.HideAndDontSave;

            for (int y = 0; y < sz; y++)
            {
                for (int x = 0; x < sz; x++)
                {
                    float cx = Mathf.Clamp(x, r, sz - 1 - r);
                    float cy = Mathf.Clamp(y, r, sz - 1 - r);
                    float dist = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    float alpha = Mathf.Clamp01((r - dist) * 1.4f + 0.5f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            _roundedRectSprite = Sprite.Create(tex, new Rect(0, 0, sz, sz), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
            _roundedRectSprite.hideFlags = HideFlags.HideAndDontSave;
        }
    }

    [HideFromIl2Cpp]
    private static void RebuildParentLayout(Transform t)
    {
        try
        {
            var parentRt = t != null && t.parent != null ? t.parent.TryCast<RectTransform>() : null;
            if (parentRt != null) LayoutRebuilder.ForceRebuildLayoutImmediate(parentRt);
        }
        catch { }
    }

    [HideFromIl2Cpp]
    private static void StripLocalizers(GameObject root)
    {
        DestroyAll<UILocalizeLabel>(root);
        DestroyAll<UILocalizeLabel_Dialog>(root);
        DestroyAll<UILocalizeLabel_PS4>(root);
        DestroyAll<UILocalizeLabel_Sprite>(root);
        DestroyAll<UILocalizeSprite>(root);
    }

    [HideFromIl2Cpp]
    private static void DestroyAll<T>(GameObject root) where T : Component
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
}
