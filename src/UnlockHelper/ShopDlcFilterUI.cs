using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Core;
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
/// Renders a native Unity UI DLC filter pill bar + [V] / [RS] footer cycle button inside ShopFarmScreen
/// whenever the custom "DLCs" (preview-only) tab is active.
/// Uses WorldCorners of the item ScrollRect projected onto the Shop root for clean 16:9 and Ultrawide layout.
/// </summary>
public class ShopDlcFilterUI : MonoBehaviour
{
    private const int VK_V = 0x56;
    private const float BarHeight = 42f;
    private const string BarName = "UnlockHelper_DlcFilterBar";
    private const string FooterBtnName = "UnlockHelper_DlcFooterBtn";

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    public ShopDlcFilterUI(IntPtr ptr) : base(ptr) { }

    internal static ShopDlcFilterUI Instance { get; private set; }
    internal static GameDLCs CurrentFilter { get; private set; } = GameDLCs.None;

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

    private readonly Dictionary<GameDLCs, (Image ring, Image fill, GameObject obj)> _pillVisuals = new();
    private readonly List<GameDLCs> _pillOrder = new();

    private static Sprite _roundedRectSprite;

    private bool _vWasDown;
    private bool _lastGamepadState;
    private float _nextShopScanTime;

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
                        ShopBadgePatch.IsShopOnDlcTab(found))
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
            HideUI();
            _boundShop = null;
            _vWasDown = false;
            return;
        }

        bool onDlcTab = ShopBadgePatch.IsShopOnDlcTab(_boundShop);
        if (!onDlcTab)
        {
            if ((_barObj != null && _barObj.activeSelf) || (_footerBtnObj != null && _footerBtnObj.activeSelf))
            {
                HideUI();
            }
            _vWasDown = false;
            return;
        }

        if (_barObj == null || !_barObj.activeSelf || (_footerBtnObj != null && !_footerBtnObj.activeSelf))
        {
            SyncForShop(_boundShop);
        }

        if (_needsBarAlign)
        {
            AlignBarOverScrollTop();
        }

        if (GamepadHelper.IsGamepad != _lastGamepadState)
        {
            _lastGamepadState = GamepadHelper.IsGamepad;
            RefreshPillVisuals();
        }

        if (!Application.isFocused || !_boundShop.interactable)
        {
            _vWasDown = false;
            return;
        }

        bool vDown = (GetAsyncKeyState(VK_V) & 0x8000) != 0;
        bool padNext = GamepadHelper.ConsumeSinglePress(XboxBtn.RS, 0.18f) || GamepadHelper.RStickRightRepeated;
        bool padPrev = GamepadHelper.RStickLeftRepeated;

        if ((vDown && !_vWasDown) || padNext)
        {
            CycleDlcByStep(_boundShop, 1);
        }
        else if (padPrev)
        {
            CycleDlcByStep(_boundShop, -1);
        }
        _vWasDown = vDown;
    }

    [HideFromIl2Cpp]
    private void SyncForShop(ShopFarmScreen shop)
    {
        if (shop == null || shop.gameObject == null) return;

        bool onDlcTab = ShopBadgePatch.IsShopOnDlcTab(shop);
        if (!onDlcTab)
        {
            if (_boundShop == shop) HideUI();
            return;
        }

        try
        {
            DlcPreviewCatalog.EnsureRefreshed(FarmData.CurrentFarm);
            if (CurrentFilter != GameDLCs.None && DlcPreviewCatalog.GetCountForDlc(CurrentFilter) == 0)
            {
                CurrentFilter = GameDLCs.None;
            }

            EnsureBuilt(shop);
            ShowUI();
            RefreshPillVisuals();
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"ShopDlcFilterUI SyncForShop erro: {ex.Message}");
        }
    }

    [HideFromIl2Cpp]
    private void SelectDlc(ShopFarmScreen shop, GameDLCs filter)
    {
        if (CurrentFilter == filter) return;

        CurrentFilter = filter;
        RefreshPillVisuals();

        try
        {
            if (shop != null && shop.gameObject != null && shop.gameObject.activeInHierarchy)
            {
                if (ShopBadgePatch.TryGetDlcTabIndex(shop, out int dlcIdx))
                {
                    shop.setCategory(dlcIdx, true);
                }
                else
                {
                    shop.RefreshCurrentCategory();
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"ShopDlcFilterUI SelectDlc erro: {ex.Message}");
        }
    }

    [HideFromIl2Cpp]
    private void CycleDlcByStep(ShopFarmScreen shop, int direction)
    {
        if (_pillOrder.Count <= 1) return;

        int idx = _pillOrder.IndexOf(CurrentFilter);
        if (idx < 0) idx = 0;

        int dir = direction >= 0 ? 1 : -1;
        int nextIdx = ((idx + dir) % _pillOrder.Count + _pillOrder.Count) % _pillOrder.Count;
        SelectDlc(shop, _pillOrder[nextIdx]);
    }

    [HideFromIl2Cpp]
    private void EnsureBuilt(ShopFarmScreen shop)
    {
        if (_boundShop == shop && _barObj != null) return;

        RestoreScrollLayout();
        _pillVisuals.Clear();
        _pillOrder.Clear();
        _boundShop = shop;
        _shopRt = shop.GetComponent<RectTransform>() ?? shop.transform.TryCast<RectTransform>();
        _scrollRect = null;
        _scrollRt = null;
        _barObj = null;
        _barRt = null;
        _footerBtnObj = null;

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

        TextMeshProUGUI sampleTmp = shop.GetComponentInChildren<TextMeshProUGUI>(true);
        EnsureProceduralSprites();

        var existingBar = shop.transform.Find(BarName);
        if (existingBar != null)
        {
            UnityEngine.Object.Destroy(existingBar.gameObject);
        }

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
        hlg.spacing = 6f;
        hlg.padding = new RectOffset(10, 10, 5, 5);
        hlg.childAlignment = TextAnchor.MiddleLeft;
        hlg.childControlWidth = false;
        hlg.childControlHeight = false;
        hlg.childForceExpandWidth = false;
        hlg.childForceExpandHeight = false;

        var dlcs = DlcPreviewCatalog.AvailableDlcs;
        if (dlcs.Count > 0)
        {
            _pillOrder.Add(GameDLCs.None);
            CreateDlcPillButton(shop, GameDLCs.None, "Todas", 68f, sampleTmp);

            for (int i = 0; i < dlcs.Count; i++)
            {
                var info = dlcs[i];
                _pillOrder.Add(info.Dlc);
                float pillW = Mathf.Clamp(info.Name.Length * 8.5f + 22f, 74f, 146f);
                CreateDlcPillButton(shop, info.Dlc, info.Name, pillW, sampleTmp);
            }
        }

        var labelObj = CreateCleanTmpObject("StatusLabel", _barObj.transform, sampleTmp, out _statusLabel);
        var labelRt = labelObj.GetComponent<RectTransform>() ?? labelObj.AddComponent<RectTransform>();
        labelRt.anchorMin = new Vector2(0f, 0.5f);
        labelRt.anchorMax = new Vector2(0f, 0.5f);
        labelRt.pivot = new Vector2(0f, 0.5f);
        labelRt.sizeDelta = new Vector2(360f, 30f);

        if (_statusLabel != null)
        {
            _statusLabel.alignment = TextAlignmentOptions.MidlineLeft;
            _statusLabel.enableAutoSizing = true;
            _statusLabel.fontSizeMin = 11f;
            _statusLabel.fontSizeMax = 15f;
            _statusLabel.fontStyle = FontStyles.Bold;
            _statusLabel.color = new Color(1.0f, 0.94f, 0.78f, 1f);
            _statusLabel.enableWordWrapping = false;
            _statusLabel.raycastTarget = false;
        }

        BuildFooterButton(shop);
        _needsBarAlign = true;
    }

    [HideFromIl2Cpp]
    private void CreateDlcPillButton(ShopFarmScreen shop, GameDLCs dlc, string label, float width, TextMeshProUGUI sampleTmp)
    {
        var btnObj = new GameObject($"DlcPill_{dlc}");
        btnObj.transform.SetParent(_barObj.transform, false);
        var rt = btnObj.AddComponent<RectTransform>();
        rt.sizeDelta = new Vector2(width, 30f);

        var ringImg = btnObj.AddComponent<Image>();
        ringImg.sprite = _roundedRectSprite;
        ringImg.type = Image.Type.Sliced;
        ringImg.color = new Color(0.20f, 0.11f, 0.06f, 0.90f);

        var innerObj = new GameObject("Inner");
        innerObj.transform.SetParent(btnObj.transform, false);
        var innerRt = innerObj.AddComponent<RectTransform>();
        innerRt.anchorMin = Vector2.zero;
        innerRt.anchorMax = Vector2.one;
        innerRt.offsetMin = new Vector2(2.2f, 2.2f);
        innerRt.offsetMax = new Vector2(-2.2f, -2.2f);

        var fillImg = innerObj.AddComponent<Image>();
        fillImg.sprite = _roundedRectSprite;
        fillImg.type = Image.Type.Sliced;
        fillImg.color = new Color(0.95f, 0.89f, 0.74f, 1f);
        fillImg.raycastTarget = false;

        var txtObj = CreateCleanTmpObject("Text", innerObj.transform, sampleTmp, out var tmp);
        var txtRt = txtObj.GetComponent<RectTransform>() ?? txtObj.AddComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = new Vector2(4f, 0f);
        txtRt.offsetMax = new Vector2(-4f, 0f);

        if (tmp != null)
        {
            tmp.text = label;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 10f;
            tmp.fontSizeMax = 13.5f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = new Color(0.22f, 0.12f, 0.06f, 1f);
            tmp.enableWordWrapping = false;
            tmp.raycastTarget = false;
        }

        var btn = btnObj.AddComponent<Button>();
        btn.targetGraphic = fillImg;
        var capturedShop = shop;
        var capturedDlc = dlc;
        var click = new Button.ButtonClickedEvent();
        click.AddListener(DelegateSupport.ConvertDelegate<UnityAction>(new Action(() =>
        {
            SelectDlc(capturedShop, capturedDlc);
        })));
        btn.onClick = click;

        _pillVisuals[dlc] = (ringImg, fillImg, btnObj);
    }

    [HideFromIl2Cpp]
    private void BuildFooterButton(ShopFarmScreen shop)
    {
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
                CycleDlcByStep(capturedShop, 1);
            })));
            uiBtn.onClick = click;
            uiBtn.interactable = true;
        }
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
                var corners = new Il2CppStructArray<Vector3>(4);
                _scrollRt.GetWorldCorners(corners);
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
                }
            }
        }
        catch (Exception ex)
        {
            _needsBarAlign = false;
            Plugin.Logger?.LogWarning($"ShopDlcFilterUI AlignBarOverScrollTop erro: {ex.Message}");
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

        bool showFooter = _pillOrder.Count > 1;
        if (_footerBtnObj != null && _footerBtnObj.activeSelf != showFooter)
        {
            _footerBtnObj.SetActive(showFooter);
            RebuildParentLayout(_footerBtnObj.transform);
        }

        AlignBarOverScrollTop();
    }

    [HideFromIl2Cpp]
    private void HideUI()
    {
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
    private void RefreshPillVisuals()
    {
        Color ringActive = new Color(1.0f, 0.88f, 0.26f, 1f);
        Color ringNormal = new Color(0.20f, 0.11f, 0.06f, 0.90f);
        Color fillActive = new Color(1.0f, 0.96f, 0.80f, 1f);
        Color fillNormal = new Color(0.90f, 0.82f, 0.66f, 0.95f);

        foreach (var kvp in _pillVisuals)
        {
            bool isSel = kvp.Key == CurrentFilter;
            if (kvp.Value.ring != null) kvp.Value.ring.color = isSel ? ringActive : ringNormal;
            if (kvp.Value.fill != null) kvp.Value.fill.color = isSel ? fillActive : fillNormal;
            if (kvp.Value.obj != null) kvp.Value.obj.transform.localScale = isSel ? new Vector3(1.05f, 1.05f, 1f) : Vector3.one;
        }

        bool pad = GamepadHelper.IsGamepad;
        _lastGamepadState = pad;

        string activeName = DlcPreviewCatalog.GetDlcDisplayName(CurrentFilter);
        int activeCount = DlcPreviewCatalog.GetCountForDlc(CurrentFilter);

        if (_statusLabel != null)
        {
            if (DlcPreviewCatalog.TotalCount == 0)
            {
                _statusLabel.text = "Nenhuma DLC não adquirida nos arquivos atuais";
            }
            else
            {
                _statusLabel.text = pad
                    ? $"{GamepadHelper.GetTmpSprite(XboxBtn.RS)} {activeName} ({activeCount}) • Somente visualização"
                    : $"{activeName} ({activeCount}) • Somente visualização";
            }
        }

        if (_footerBtnObj != null && _footerBtnObj.activeSelf)
        {
            SetFooterButtonText(_footerBtnObj, "V", GamepadHelper.GetTmpSprite(XboxBtn.RS), $"DLC: {activeName}", pad);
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
        if (_roundedRectSprite != null) return;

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
