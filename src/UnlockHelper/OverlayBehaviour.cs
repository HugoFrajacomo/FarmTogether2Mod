using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.Attributes;
using Logic;
using UnityEngine;

namespace UnlockHelper;

public class OverlayBehaviour : MonoBehaviour
{
    private const int VK_F8 = 0x77;
    private const int VK_F9 = 0x78;
    private const int ItemsPerPage = 6;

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

    public OverlayBehaviour(IntPtr ptr) : base(ptr) { }

    private enum CategoryFilter
    {
        All,
        Crop,
        Tree,
        Flower,
        Animal,
        Pond,
        Herb,
        Other
    }

    private enum SortMode
    {
        ClosestToUnlock,
        UnplantedFirst
    }

    private bool _visible = false;
    private bool _minimized = false;
    private bool _onlyCurrentSeason = true;
    private bool _onlyUnlockedSources = true;
    private CategoryFilter _category = CategoryFilter.All;
    private SortMode _sortMode = SortMode.ClosestToUnlock;

    private float _nextRefreshTime = 0f;
    private bool _f8WasDown = false;
    private bool _f9WasDown = false;
    private bool _onGuiErrorLogged = false;

#if STEAMDECK
    private Rect _panelRect = new Rect(20f, 80f, 440f, 504f);
#else
    private Rect _panelRect = new Rect(20f, 90f, 390f, 474f);
#endif
    private bool _dragging = false;
    private Vector2 _dragOffset;
    private int _scrollOffset = 0;

    private readonly List<UnlockEntry> _filtered = new();

    private bool _stylesInit = false;
    private Texture2D _texBg;
    private Texture2D _texHeader;
    private Texture2D _texCard;
    private Texture2D _texCardDim;
    private Texture2D _texBarBg;
    private Texture2D _texBarFill;
    private Texture2D _texBtnNormal;
    private Texture2D _texBtnActive;
    private Texture2D _texBorder;

    private GUIStyle _boxBg;
    private GUIStyle _boxHeader;
    private GUIStyle _boxCard;
    private GUIStyle _boxCardDim;
    private GUIStyle _boxBarBg;
    private GUIStyle _boxBarFill;
    private GUIStyle _boxBorder;

    private GUIStyle _styleTitle;
    private GUIStyle _styleSeason;
    private GUIStyle _styleBtn;
    private GUIStyle _styleBtnActive;
    private GUIStyle _styleItemName;
    private GUIStyle _styleItemLevel;
    private GUIStyle _styleTarget;
    private GUIStyle _stylePlantedOk;
    private GUIStyle _stylePlantedZero;
    private GUIStyle _styleFooter;
    private GUIStyle _styleEmpty;

    private void Start()
    {
        _visible = Plugin.ShowOnStart?.Value ?? false;
        _onlyCurrentSeason = Plugin.DefaultOnlyCurrentSeason?.Value ?? true;
        _onlyUnlockedSources = Plugin.DefaultOnlyUnlockedSources?.Value ?? true;

        if (Screen.width > 500)
        {
            _panelRect.x = Screen.width - _panelRect.width - 20f;
            _panelRect.y = 90f;
        }
    }

    private void Update()
    {
        if (Plugin.EnableUnlockOverlay != null && !Plugin.EnableUnlockOverlay.Value)
        {
            _visible = false;
            _lastVisibleOverlay = false;
            _f8WasDown = false;
            _f9WasDown = false;
            return;
        }

        if (Application.isFocused)
        {
            bool f8Down = IsKeyDown(VK_F8);
            bool padToggle = !BlueprintLibraryUI.IsOpen && !ModMenuBehaviour.IsOpen && !EventUnlockerUI.IsOpen &&
                             GamepadHelper.ConsumeChordPress(XboxBtn.LS, XboxBtn.LB, 0.28f);
            if ((f8Down && !_f8WasDown) || padToggle)
            {
                _visible = !_visible;
            }
            _f8WasDown = f8Down;

            bool f9Down = IsKeyDown(VK_F9);
            bool padMinimize = !BlueprintLibraryUI.IsOpen && !ModMenuBehaviour.IsOpen && !EventUnlockerUI.IsOpen &&
                               GamepadHelper.ConsumeChordPress(XboxBtn.LS, XboxBtn.RS, 0.28f);
            if ((f9Down && !_f9WasDown) || padMinimize)
            {
                if (!_visible) _visible = true;
                else _minimized = !_minimized;
            }
            _f9WasDown = f9Down;

            if (_visible && !_minimized && UnlockTracker.HasActiveFarm && !BlueprintLibraryUI.IsOpen && !ModMenuBehaviour.IsOpen && !EventUnlockerUI.IsOpen)
            {
                HandleGamepadOverlayControls();
            }
        }
        else
        {
            _f8WasDown = false;
            _f9WasDown = false;
        }

        if (Time.unscaledTime >= _nextRefreshTime)
        {
            _nextRefreshTime = Time.unscaledTime + 1.0f;
            UnlockTracker.Refresh();
            RebuildFilteredList();
        }
    }

    [HideFromIl2Cpp]
    private void HandleGamepadOverlayControls()
    {
        int maxOffset = Math.Max(0, _filtered.Count - ItemsPerPage);

        if (GamepadHelper.ConsumeChordPress(XboxBtn.LS, XboxBtn.DPadUp, 0.22f))
        {
            _scrollOffset = Math.Max(0, _scrollOffset - ItemsPerPage);
            return;
        }
        if (GamepadHelper.ConsumeChordPress(XboxBtn.LS, XboxBtn.DPadDown, 0.22f))
        {
            _scrollOffset = Math.Min(maxOffset, _scrollOffset + ItemsPerPage);
            return;
        }
        if (GamepadHelper.ConsumeChordPress(XboxBtn.LS, XboxBtn.DPadLeft, 0.22f))
        {
            int count = Enum.GetValues(typeof(CategoryFilter)).Length;
            _category = (CategoryFilter)(((int)_category - 1 + count) % count);
            _scrollOffset = 0;
            RebuildFilteredList();
            return;
        }
        if (GamepadHelper.ConsumeChordPress(XboxBtn.LS, XboxBtn.DPadRight, 0.22f))
        {
            int count = Enum.GetValues(typeof(CategoryFilter)).Length;
            _category = (CategoryFilter)(((int)_category + 1) % count);
            _scrollOffset = 0;
            RebuildFilteredList();
            return;
        }
        if (GamepadHelper.ConsumeChordPress(XboxBtn.LS, XboxBtn.A, 0.28f))
        {
            // Cycle through the 3 most useful filter/sort states
            if (_onlyCurrentSeason && _sortMode == SortMode.ClosestToUnlock)
            {
                _sortMode = SortMode.UnplantedFirst;
            }
            else if (_onlyCurrentSeason && _sortMode == SortMode.UnplantedFirst)
            {
                _onlyCurrentSeason = false;
                _sortMode = SortMode.ClosestToUnlock;
            }
            else
            {
                _onlyCurrentSeason = true;
                _sortMode = SortMode.ClosestToUnlock;
            }
            _scrollOffset = 0;
            RebuildFilteredList();
        }
    }

    [HideFromIl2Cpp]
    private void RebuildFilteredList()
    {
        _filtered.Clear();
        var all = UnlockTracker.Entries;
        for (int i = 0; i < all.Count; i++)
        {
            var e = all[i];
            if (_onlyUnlockedSources && !e.IsSourceUnlocked) continue;
            if (_onlyCurrentSeason && !e.CanPlantNow) continue;
            if (!MatchesCategory(e, _category)) continue;
            _filtered.Add(e);
        }

        _filtered.Sort(CompareEntries);

        int maxOffset = Math.Max(0, _filtered.Count - ItemsPerPage);
        if (_scrollOffset > maxOffset) _scrollOffset = maxOffset;
        if (_scrollOffset < 0) _scrollOffset = 0;
    }

    [HideFromIl2Cpp]
    private int CompareEntries(UnlockEntry a, UnlockEntry b)
    {
        int seasonCmp = b.CanPlantNow.CompareTo(a.CanPlantNow);
        if (seasonCmp != 0) return seasonCmp;

        if (_sortMode == SortMode.UnplantedFirst)
        {
            bool aZero = a.PlantedCount == 0;
            bool bZero = b.PlantedCount == 0;
            int zeroCmp = bZero.CompareTo(aZero);
            if (zeroCmp != 0) return zeroCmp;
        }

        int lvlCmp = a.LevelsRemaining.CompareTo(b.LevelsRemaining);
        if (lvlCmp != 0) return lvlCmp;

        int progCmp = b.XpProgress.CompareTo(a.XpProgress);
        if (progCmp != 0) return progCmp;

        return string.Compare(a.SourceName, b.SourceName, StringComparison.OrdinalIgnoreCase);
    }

    [HideFromIl2Cpp]
    private static bool MatchesCategory(UnlockEntry e, CategoryFilter filter)
    {
        return filter switch
        {
            CategoryFilter.All => true,
            CategoryFilter.Crop => e.Category == ShopItemType.Crop,
            CategoryFilter.Tree => e.Category == ShopItemType.Tree,
            CategoryFilter.Flower => e.Category == ShopItemType.Flower,
            CategoryFilter.Animal => e.Category == ShopItemType.Animal,
            CategoryFilter.Pond => e.Category == ShopItemType.Pond,
            CategoryFilter.Herb => e.Category == ShopItemType.Herb,
            CategoryFilter.Other => e.Category != ShopItemType.Crop &&
                                    e.Category != ShopItemType.Tree &&
                                    e.Category != ShopItemType.Flower &&
                                    e.Category != ShopItemType.Animal &&
                                    e.Category != ShopItemType.Pond &&
                                    e.Category != ShopItemType.Herb,
            _ => true
        };
    }

    public static bool IsPointInsideOverlay(Vector2 guiPoint)
    {
        return _lastVisibleOverlay && _lastOverlayRect.Contains(guiPoint);
    }

    public static bool IsMouseInsideOverlay()
    {
        return _lastVisibleOverlay && _lastMouseInsideOverlay;
    }

    private static bool _lastVisibleOverlay = false;
    private static bool _lastMouseInsideOverlay = false;
    private static Rect _lastOverlayRect;

    private void OnGUI()
    {
        if ((Plugin.EnableUnlockOverlay != null && !Plugin.EnableUnlockOverlay.Value) || !_visible || !UnlockTracker.HasActiveFarm)
        {
            _lastVisibleOverlay = false;
            _lastMouseInsideOverlay = false;
            return;
        }

        try
        {
            DrawOverlay();
        }
        catch (Exception ex)
        {
            if (!_onGuiErrorLogged)
            {
                _onGuiErrorLogged = true;
                Plugin.Logger?.LogError($"Erro ao desenhar overlay: {ex}");
            }
        }
    }

    [HideFromIl2Cpp]
    private void DrawOverlay()
    {
        EnsureStyles();

        float w = _panelRect.width;
        float h = _minimized ? 34f : _panelRect.height;

        float x = Mathf.Clamp(_panelRect.x, 4f, Mathf.Max(4f, Screen.width - w - 4f));
        float y = Mathf.Clamp(_panelRect.y, 4f, Mathf.Max(4f, Screen.height - h - 4f));
        _panelRect.x = x;
        _panelRect.y = y;

        Rect panelRect = new Rect(x, y, w, h);
        _lastVisibleOverlay = true;
        _lastOverlayRect = panelRect;
        var ev = Event.current;
        if (ev != null)
        {
            _lastMouseInsideOverlay = panelRect.Contains(ev.mousePosition);
        }

        HandleDraggingAndScroll(new Rect(x, y, w - 54f, 32f), panelRect);

        // Background + border + header (pure absolute-rect GUI.Box — zero GUILayout/GUIClip!)
        GUI.Box(new Rect(x - 1f, y - 1f, w + 2f, h + 2f), GUIContent.none, _boxBorder);
        GUI.Box(panelRect, GUIContent.none, _boxBg);
        GUI.Box(new Rect(x, y, w, 32f), GUIContent.none, _boxHeader);

        // Header text & buttons
        GUI.Label(new Rect(x + 8f, y, 165f, 32f), GUIContent.Temp($"Unlock Helper ({_filtered.Count})"), _styleTitle);
        GUI.Label(new Rect(x + 170f, y, w - 228f, 32f),
            GUIContent.Temp($"{UnlockTracker.GetSeasonName(UnlockTracker.CurrentSeason)} • Faz.{UnlockTracker.CurrentFarmLevel}"),
            _styleSeason);

        if (GUI.Button(new Rect(x + w - 50f, y + 5f, 22f, 22f), GUIContent.Temp(_minimized ? "+" : "_"), _styleBtn))
        {
            _minimized = !_minimized;
        }
        if (GUI.Button(new Rect(x + w - 26f, y + 5f, 22f, 22f), GUIContent.Temp("X"), _styleBtn))
        {
            _visible = false;
        }

        if (_minimized) return;

        bool filterChanged = false;
        float pad = 6f;
        float innerW = w - pad * 2f;
        float btnW4 = (innerW - 9f) / 4f;

        // Category Row 1
        float cy = y + 36f;
        filterChanged |= DrawCategoryBtn(new Rect(x + pad + (btnW4 + 3f) * 0, cy, btnW4, 21f), "Tudo", CategoryFilter.All);
        filterChanged |= DrawCategoryBtn(new Rect(x + pad + (btnW4 + 3f) * 1, cy, btnW4, 21f), "Plantas", CategoryFilter.Crop);
        filterChanged |= DrawCategoryBtn(new Rect(x + pad + (btnW4 + 3f) * 2, cy, btnW4, 21f), "Árvores", CategoryFilter.Tree);
        filterChanged |= DrawCategoryBtn(new Rect(x + pad + (btnW4 + 3f) * 3, cy, btnW4, 21f), "Flores", CategoryFilter.Flower);

        // Category Row 2
        cy += 24f;
        filterChanged |= DrawCategoryBtn(new Rect(x + pad + (btnW4 + 3f) * 0, cy, btnW4, 21f), "Animais", CategoryFilter.Animal);
        filterChanged |= DrawCategoryBtn(new Rect(x + pad + (btnW4 + 3f) * 1, cy, btnW4, 21f), "Peixes", CategoryFilter.Pond);
        filterChanged |= DrawCategoryBtn(new Rect(x + pad + (btnW4 + 3f) * 2, cy, btnW4, 21f), "Ervas", CategoryFilter.Herb);
        filterChanged |= DrawCategoryBtn(new Rect(x + pad + (btnW4 + 3f) * 3, cy, btnW4, 21f), "Outros", CategoryFilter.Other);

        // Toggles & Sort Row
        cy += 25f;
        float btnW3 = (innerW - 6f) / 3f;
        if (GUI.Button(new Rect(x + pad, cy, btnW3, 22f),
            GUIContent.Temp(_onlyCurrentSeason ? "✓ Estação atual" : "Todas estações"),
            _onlyCurrentSeason ? _styleBtnActive : _styleBtn))
        {
            _onlyCurrentSeason = !_onlyCurrentSeason;
            filterChanged = true;
        }

        if (GUI.Button(new Rect(x + pad + btnW3 + 3f, cy, btnW3, 22f),
            GUIContent.Temp(_onlyUnlockedSources ? "✓ Já liberados" : "Incluir travados"),
            _onlyUnlockedSources ? _styleBtnActive : _styleBtn))
        {
            _onlyUnlockedSources = !_onlyUnlockedSources;
            filterChanged = true;
        }

        string sortLabel = _sortMode == SortMode.ClosestToUnlock ? "Ord: +Perto" : "Ord: 0 Plant.";
        if (GUI.Button(new Rect(x + pad + (btnW3 + 3f) * 2f, cy, btnW3, 22f), GUIContent.Temp(sortLabel), _styleBtn))
        {
            _sortMode = _sortMode == SortMode.ClosestToUnlock ? SortMode.UnplantedFirst : SortMode.ClosestToUnlock;
            filterChanged = true;
        }

        if (filterChanged)
        {
            _scrollOffset = 0;
            RebuildFilteredList();
        }

        // Item list area (fixed 6 cards per view with scroll wheel & up/down buttons)
        cy += 28f;
        if (_filtered.Count == 0)
        {
            GUI.Label(new Rect(x + pad, cy + 40f, innerW, 24f),
                GUIContent.Temp("Nenhum item pendente com estes filtros!"),
                _styleEmpty);
        }
        else
        {
            int end = Math.Min(_filtered.Count, _scrollOffset + ItemsPerPage);
            for (int i = _scrollOffset; i < end; i++)
            {
                DrawItemCard(new Rect(x + pad, cy, innerW, 50f), _filtered[i]);
                cy += 54f;
            }
        }

        // Pagination / Scroll bar row
        float navY = y + h - 44f;
        int maxOffset = Math.Max(0, _filtered.Count - ItemsPerPage);
        if (maxOffset > 0)
        {
            if (GUI.Button(new Rect(x + pad, navY, 76f, 20f), GUIContent.Temp("▲ Anterior"), _styleBtn))
            {
                _scrollOffset = Math.Max(0, _scrollOffset - ItemsPerPage);
            }

            int shownStart = _scrollOffset + 1;
            int shownEnd = Math.Min(_filtered.Count, _scrollOffset + ItemsPerPage);
            GUI.Label(new Rect(x + pad + 80f, navY, innerW - 160f, 20f),
                GUIContent.Temp($"Mostrando {shownStart}-{shownEnd} de {_filtered.Count}"),
                _styleFooter);

            if (GUI.Button(new Rect(x + w - pad - 76f, navY, 76f, 20f), GUIContent.Temp("Próximo ▼"), _styleBtn))
            {
                _scrollOffset = Math.Min(maxOffset, _scrollOffset + ItemsPerPage);
            }
        }

        // Footer
        string footerText = GamepadHelper.IsGamepad
            ? $"{GamepadHelper.GetImguiBadge(XboxBtn.LS)}+<b>[LB]</b> Ver • <b>[RS]</b> Min • <b>[↕]</b> Rolar • <b>[↔]</b> Aba • {GamepadHelper.GetImguiBadge(XboxBtn.A)} Filtro"
            : "F8: Ocultar/Mostrar  •  F9: Minimizar  •  Arraste pelo topo";
        GUI.Label(new Rect(x + pad, y + h - 22f, innerW, 20f),
            GUIContent.Temp(footerText),
            _styleFooter);
    }

    [HideFromIl2Cpp]
    private bool DrawCategoryBtn(Rect rect, string label, CategoryFilter cat)
    {
        bool active = _category == cat;
        if (GUI.Button(rect, GUIContent.Temp(label), active ? _styleBtnActive : _styleBtn))
        {
            if (_category != cat)
            {
                _category = cat;
                return true;
            }
        }
        return false;
    }

    [HideFromIl2Cpp]
    private void DrawItemCard(Rect cardRect, UnlockEntry entry)
    {
        GUI.Box(cardRect, GUIContent.none, entry.CanPlantNow ? _boxCard : _boxCardDim);

        string nameLine = entry.SourceName;
        if (!entry.CanPlantNow)
        {
            nameLine += $" [{UnlockTracker.FormatSeasonMask(entry.PlantSeasonMask)}]";
        }
        else if (!entry.IsSourceUnlocked)
        {
            nameLine += " [Travado]";
        }
        GUI.Label(new Rect(cardRect.x + 8f, cardRect.y + 3f, cardRect.width - 148f, 18f),
            GUIContent.Temp(nameLine), _styleItemName);

        if (entry.IsFarmItem)
        {
            string plantedText = entry.PlantedCount > 0 ? $"Plant.: {entry.PlantedCount}" : "Não plantado";
            GUI.Label(new Rect(cardRect.x + cardRect.width - 142f, cardRect.y + 3f, 76f, 18f),
                GUIContent.Temp(plantedText), entry.PlantedCount > 0 ? _stylePlantedOk : _stylePlantedZero);
        }

        string lvlText = $"Nv.{entry.CurrentLevel}/{entry.NextRequiredLevel}";
        GUI.Label(new Rect(cardRect.x + cardRect.width - 66f, cardRect.y + 3f, 60f, 18f),
            GUIContent.Temp(lvlText), _styleItemLevel);

        Rect barBg = new Rect(cardRect.x + 8f, cardRect.y + 23f, cardRect.width - 16f, 5f);
        GUI.Box(barBg, GUIContent.none, _boxBarBg);
        if (entry.XpProgress > 0.005f)
        {
            Rect barFill = new Rect(barBg.x, barBg.y, barBg.width * entry.XpProgress, barBg.height);
            GUI.Box(barFill, GUIContent.none, _boxBarFill);
        }

        if (entry.Targets.Count > 0)
        {
            var first = entry.Targets[0];
            string targetText = $"→ {first.TargetName}";
            if (!first.MeetsFarmLevel)
            {
                targetText += $" (Faz. Nv.{first.TargetFarmMinLevel})";
            }
            if (entry.Targets.Count > 1)
            {
                targetText += $"  +{entry.Targets.Count - 1} outro(s)";
            }

            GUI.Label(new Rect(cardRect.x + 8f, cardRect.y + 30f, cardRect.width - 16f, 18f),
                GUIContent.Temp(targetText), _styleTarget);
        }
    }

    [HideFromIl2Cpp]
    private void HandleDraggingAndScroll(Rect dragBar, Rect panelRect)
    {
        var ev = Event.current;
        if (ev == null) return;

        if (ev.type == EventType.MouseDown && ev.button == 0 && dragBar.Contains(ev.mousePosition))
        {
            _dragging = true;
            _dragOffset = ev.mousePosition - new Vector2(_panelRect.x, _panelRect.y);
            ev.Use();
        }
        else if (ev.type == EventType.MouseDrag && _dragging)
        {
            _panelRect.x = ev.mousePosition.x - _dragOffset.x;
            _panelRect.y = ev.mousePosition.y - _dragOffset.y;
            ev.Use();
        }
        else if (ev.type == EventType.MouseUp && _dragging)
        {
            _dragging = false;
            ev.Use();
        }
        else if (!_minimized && ev.type == EventType.ScrollWheel && panelRect.Contains(ev.mousePosition))
        {
            int maxOffset = Math.Max(0, _filtered.Count - ItemsPerPage);
            if (maxOffset > 0)
            {
                int delta = ev.delta.y > 0f ? 1 : -1;
                _scrollOffset = Math.Clamp(_scrollOffset + delta, 0, maxOffset);
                ev.Use();
            }
        }
    }

    [HideFromIl2Cpp]
    private void EnsureStyles()
    {
        if (_stylesInit && _texBg != null) return;

        _texBg = MakeTex(new Color(0.08f, 0.10f, 0.14f, 0.90f));
        _texHeader = MakeTex(new Color(0.12f, 0.16f, 0.22f, 0.96f));
        _texCard = MakeTex(new Color(0.14f, 0.18f, 0.24f, 0.90f));
        _texCardDim = MakeTex(new Color(0.11f, 0.13f, 0.17f, 0.72f));
        _texBarBg = MakeTex(new Color(0.06f, 0.08f, 0.11f, 1.0f));
        _texBarFill = MakeTex(new Color(0.32f, 0.78f, 0.45f, 1.0f));
        _texBtnNormal = MakeTex(new Color(0.18f, 0.22f, 0.29f, 0.95f));
        _texBtnActive = MakeTex(new Color(0.22f, 0.54f, 0.36f, 0.98f));
        _texBorder = MakeTex(new Color(0.28f, 0.36f, 0.48f, 0.85f));

        _boxBg = MakeBoxStyle(_texBg);
        _boxHeader = MakeBoxStyle(_texHeader);
        _boxCard = MakeBoxStyle(_texCard);
        _boxCardDim = MakeBoxStyle(_texCardDim);
        _boxBarBg = MakeBoxStyle(_texBarBg);
        _boxBarFill = MakeBoxStyle(_texBarFill);
        _boxBorder = MakeBoxStyle(_texBorder);

        _styleTitle = new GUIStyle(GUI.skin.label)
        {
#if STEAMDECK
            fontSize = 15,
#else
            fontSize = 13,
#endif
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        _styleTitle.normal.textColor = new Color(0.95f, 0.97f, 1.0f);

        _styleSeason = new GUIStyle(GUI.skin.label)
        {
#if STEAMDECK
            fontSize = 13,
#else
            fontSize = 11,
#endif
            alignment = TextAnchor.MiddleRight
        };
        _styleSeason.normal.textColor = new Color(0.68f, 0.86f, 1.0f);

        _styleBtn = new GUIStyle(GUI.skin.button)
        {
#if STEAMDECK
            fontSize = 12,
#else
            fontSize = 11,
#endif
            alignment = TextAnchor.MiddleCenter,
            padding = new RectOffset(4, 4, 2, 2)
        };
        _styleBtn.normal.background = _texBtnNormal;
        _styleBtn.hover.background = _texHeader;
        _styleBtn.active.background = _texBtnActive;
        _styleBtn.normal.textColor = new Color(0.88f, 0.92f, 0.96f);
        _styleBtn.hover.textColor = Color.white;

        _styleBtnActive = new GUIStyle(_styleBtn)
        {
            fontStyle = FontStyle.Bold
        };
        _styleBtnActive.normal.background = _texBtnActive;
        _styleBtnActive.hover.background = _texBtnActive;
        _styleBtnActive.normal.textColor = Color.white;

        _styleItemName = new GUIStyle(GUI.skin.label)
        {
#if STEAMDECK
            fontSize = 14,
#else
            fontSize = 12,
#endif
            fontStyle = FontStyle.Bold,
            clipping = TextClipping.Clip
        };
        _styleItemName.normal.textColor = new Color(0.96f, 0.97f, 0.99f);

        _styleItemLevel = new GUIStyle(GUI.skin.label)
        {
#if STEAMDECK
            fontSize = 14,
#else
            fontSize = 12,
#endif
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleRight
        };
        _styleItemLevel.normal.textColor = new Color(0.55f, 0.92f, 1.0f);

        _stylePlantedOk = new GUIStyle(GUI.skin.label)
        {
#if STEAMDECK
            fontSize = 12,
#else
            fontSize = 10,
#endif
            alignment = TextAnchor.MiddleRight
        };
        _stylePlantedOk.normal.textColor = new Color(0.55f, 0.90f, 0.62f);

        _stylePlantedZero = new GUIStyle(GUI.skin.label)
        {
#if STEAMDECK
            fontSize = 12,
#else
            fontSize = 10,
#endif
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleRight
        };
        _stylePlantedZero.normal.textColor = new Color(1.0f, 0.62f, 0.38f);

        _styleTarget = new GUIStyle(GUI.skin.label)
        {
#if STEAMDECK
            fontSize = 13,
#else
            fontSize = 11,
#endif
            clipping = TextClipping.Clip
        };
        _styleTarget.normal.textColor = new Color(0.75f, 0.84f, 0.94f);

        _styleFooter = new GUIStyle(GUI.skin.label)
        {
#if STEAMDECK
            fontSize = 12,
#else
            fontSize = 10,
#endif
            alignment = TextAnchor.MiddleCenter,
            richText = true
        };
        _styleFooter.normal.textColor = new Color(0.58f, 0.66f, 0.76f);

        _styleEmpty = new GUIStyle(GUI.skin.label)
        {
#if STEAMDECK
            fontSize = 14,
#else
            fontSize = 12,
#endif
            alignment = TextAnchor.MiddleCenter
        };
        _styleEmpty.normal.textColor = new Color(0.65f, 0.75f, 0.85f);

        _stylesInit = true;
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
