using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Core;
using Core.Definitions;
using Il2CppInterop.Runtime.Attributes;
using Logic;
using Logic.Definition;
using Logic.Definition.Mine;
using Logic.Definition.Town;
using Logic.Farm;
using UnityEngine;

namespace UnlockHelper;

/// <summary>
/// Dedicated 2-column Event Item Unlocker window (F11 on Keyboard / LS + View on Xbox controller).
/// - Left column: all seasonal events from Core.EventManager.EventList by localized name + unlocked/total count.
/// - Right column: paginated list of individual items (Rewards + AvailableItems) with one-click permanent unlock
///   saved directly to Core.SaveManager.Instance (unlock-only, no re-lock).
/// - Full Mouse + Xbox controller navigation (LB/RB switch event, D-Pad/LS navigate items, LT/RT pages, A unlock, B close).
/// </summary>
public class EventUnlockerUI : MonoBehaviour
{
    private const int VK_F11 = 0x7A;
    private const int VK_ESCAPE = 0x1B;
    private const int ItemsPerPage = 8;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    public EventUnlockerUI(IntPtr ptr) : base(ptr) { }

    internal static EventUnlockerUI Instance { get; private set; }
    internal static bool IsOpen => Instance != null && Instance._visible;
    internal static bool ShouldBlockPause => IsOpen || (Instance != null && Time.unscaledTime < Instance._blockPauseUntil);

    private sealed class EventItemEntry
    {
        public ItemDefinition Definition;
        public int Hash;
        public string DisplayName;
        public string Subtitle;
        public bool IsReward;
        public bool IsUnlocked;
    }

    private sealed class EventGroupEntry
    {
        public SeasonalEvents EventType;
        public string Title;
        public readonly List<EventItemEntry> Items = new();
        public int UnlockedCount;
    }

    private bool _visible;
    private int _selectedEventIndex;
    private int _itemPage;
    private int _selectedRowOnPage;
    private float _blockPauseUntil;
    private float _openInputCooldownUntil;
    private bool _acquiredBusy;
    private LocalPlayer _busyPlayer;

    private readonly List<EventGroupEntry> _events = new();

    private bool _f11WasDown;
    private bool _escWasDown;
    private bool _guiErrorLogged;

    private bool _stylesReady;
    private Texture2D _texWoodOuter;
    private Texture2D _texWoodInner;
    private Texture2D _texWoodDark;
    private Texture2D _texHeader;
    private Texture2D _texCard;
    private Texture2D _texCardSelected;
    private Texture2D _texCardSelectedBorder;
    private Texture2D _texEventBtn;
    private Texture2D _texEventBtnActive;
    private Texture2D _texBtnUnlock;
    private Texture2D _texBtnUnlockHover;
    private Texture2D _texBadgeUnlocked;
    private Texture2D _texBtnNeutral;

    private GUIStyle _boxOuter;
    private GUIStyle _boxInner;
    private GUIStyle _boxPanelDark;
    private GUIStyle _boxHeader;
    private GUIStyle _boxCard;
    private GUIStyle _boxCardSelected;
    private GUIStyle _boxCardSelectedBorder;
    private GUIStyle _styleTitle;
    private GUIStyle _styleSectionHeader;
    private GUIStyle _styleEventBtn;
    private GUIStyle _styleEventBtnActive;
    private GUIStyle _styleItemName;
    private GUIStyle _styleItemMeta;
    private GUIStyle _styleEmpty;
    private GUIStyle _styleBtnUnlock;
    private GUIStyle _styleBadgeUnlocked;
    private GUIStyle _styleBtnNeutral;
    private GUIStyle _styleFooterHint;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (Plugin.EnableEventUnlocker != null && !Plugin.EnableEventUnlocker.Value)
        {
            if (_visible) CloseInternal();
            _f11WasDown = _escWasDown = false;
            return;
        }

        if (FarmData.CurrentFarm == null)
        {
            if (_visible) CloseInternal();
            return;
        }

        if (!Application.isFocused)
        {
            _f11WasDown = _escWasDown = false;
            return;
        }

        bool f11 = (GetAsyncKeyState(VK_F11) & 0x8000) != 0;
        bool esc = (GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0;

        var player = FindLocalPlayer();
        bool busy = player == null || !player.IsInFarm || player.IsBusy || ModMenuBehaviour.IsOpen || BlueprintLibraryUI.IsOpen;
        bool padToggle = (_visible || !busy) && GamepadHelper.ConsumeChordPress(XboxBtn.LS, XboxBtn.Back, 0.30f);

        if ((f11 && !_f11WasDown && (_visible || !busy)) || padToggle)
        {
            if (_visible) CloseInternal();
            else OpenInternal(player);
        }
        else if (_visible)
        {
            if (esc && !_escWasDown)
            {
                CloseInternal();
            }
            else if (Time.unscaledTime >= _openInputCooldownUntil)
            {
                HandleGamepadInput();
            }
        }

        _f11WasDown = f11;
        _escWasDown = esc;
    }

    private void LateUpdate()
    {
        if (_visible)
        {
            ApplyCursorVisible(true);
        }
    }

    internal static void Close()
    {
        Instance?.CloseInternal();
    }

    [HideFromIl2Cpp]
    private void OpenInternal(LocalPlayer player)
    {
        BlueprintBehaviour.CancelFromExternal();
        AreaRecycleBehaviour.CancelFromExternal();
        AreaTerraformBehaviour.CancelFromExternal();

        ReloadEvents();
        _selectedEventIndex = Math.Clamp(_selectedEventIndex, 0, Math.Max(0, _events.Count - 1));
        _itemPage = 0;
        _selectedRowOnPage = 0;
        _openInputCooldownUntil = Time.unscaledTime + 0.18f;
        _visible = true;

        try
        {
            if (player != null && !player.IsBusy)
            {
                player.Busy(LocalPlayer.BusyStates.Dialog_NoBlur);
                _acquiredBusy = true;
                _busyPlayer = player;
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"EventUnlockerUI Busy erro: {ex.Message}");
        }

        ApplyCursorVisible(true);
    }

    [HideFromIl2Cpp]
    private void CloseInternal()
    {
        if (!_visible) return;
        _visible = false;
        _blockPauseUntil = Time.unscaledTime + 0.25f;
        GamepadHelper.SuppressVanillaFor(0.28f);

        ApplyCursorVisible(false);

        if (_acquiredBusy)
        {
            _acquiredBusy = false;
            try
            {
                var p = _busyPlayer ?? FindLocalPlayer();
                if (p != null && p.IsBusy && p.BusyState == LocalPlayer.BusyStates.Dialog_NoBlur)
                {
                    p.Resume();
                }
            }
            catch (Exception ex)
            {
                Plugin.Logger?.LogWarning($"EventUnlockerUI Resume erro: {ex.Message}");
            }
            _busyPlayer = null;
        }
    }

    [HideFromIl2Cpp]
    private void ReloadEvents()
    {
        _events.Clear();

        try
        {
            var eventList = EventManager.EventList;
            if (eventList == null || eventList.Count == 0)
            {
                try { EventManager.RefreshCollection(); } catch { }
                eventList = EventManager.EventList;
            }

            if (eventList == null) return;

            for (int i = 0; i < eventList.Count; i++)
            {
                var ev = eventList[i];
                if (ev == null || ev.Event == SeasonalEvents.None) continue;

                var group = new EventGroupEntry
                {
                    EventType = ev.Event,
                    Title = GetSafeEventTitle(ev)
                };

                var seenHashes = new HashSet<int>();

                // 1. Permanent Event Rewards
                var rewards = ev.Rewards;
                if (rewards != null)
                {
                    for (int r = 0; r < rewards.Count; r++)
                    {
                        var rew = rewards[r];
                        var rewItems = rew?.Rewards;
                        if (rewItems == null) continue;

                        for (int k = 0; k < rewItems.Count; k++)
                        {
                            AddItemEntry(group, seenHashes, rewItems[k], isReward: true);
                        }
                    }
                }

                // 2. Event-exclusive AvailableItems (e.g., seasonal crops/trees/fish)
                var avail = ev.AvailableItems;
                if (avail != null)
                {
                    for (int a = 0; a < avail.Count; a++)
                    {
                        AddItemEntry(group, seenHashes, avail[a], isReward: false);
                    }
                }

                if (group.Items.Count > 0)
                {
                    _events.Add(group);
                }
            }

            _events.Sort((a, b) => string.Compare(a.Title, b.Title, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"EventUnlockerUI ReloadEvents erro: {ex.Message}");
        }
    }

    [HideFromIl2Cpp]
    private static void AddItemEntry(EventGroupEntry group, HashSet<int> seenHashes, ItemDefinition def, bool isReward)
    {
        if (def == null) return;

        int hash = def.Hash;
        if (!seenHashes.Add(hash)) return;

        bool unlocked = IsItemUnlocked(def);
        string kindTag = isReward ? "Recompensa" : "Item do Evento";
        string catTag = GetItemCategoryLabel(def);

        group.Items.Add(new EventItemEntry
        {
            Definition = def,
            Hash = hash,
            DisplayName = GetSafeItemName(def),
            Subtitle = $"{kindTag}  •  {catTag}",
            IsReward = isReward,
            IsUnlocked = unlocked
        });

        if (unlocked) group.UnlockedCount++;
    }

    [HideFromIl2Cpp]
    private static bool IsItemUnlocked(ItemDefinition def)
    {
        if (def == null) return false;
        try
        {
            var sm = SaveManager.Instance;
            if (sm == null) return false;

            var hashSet = sm.unlockedEventRewardsHash;
            if (hashSet != null && hashSet.Contains(def.Hash))
            {
                return true;
            }

            return !sm.IsLockedEvent(def);
        }
        catch
        {
            return false;
        }
    }

    [HideFromIl2Cpp]
    private void UnlockItem(EventGroupEntry group, EventItemEntry entry)
    {
        if (group == null || entry == null || entry.Definition == null || entry.IsUnlocked) return;

        try
        {
            var sm = SaveManager.Instance;
            if (sm == null)
            {
                BlueprintBehaviour.ShowExternalBanner("SaveManager indisponível no momento", 2.5f);
                return;
            }

            var def = entry.Definition;
            int hash = def.Hash;

            var hashSet = sm.unlockedEventRewardsHash;
            if (hashSet != null && !hashSet.Contains(hash))
            {
                hashSet.Add(hash);
            }

            var rewardList = sm.unlockedEventRewards;
            if (rewardList != null)
            {
                bool alreadyInList = false;
                for (int i = 0; i < rewardList.Count; i++)
                {
                    if (rewardList[i] != null && rewardList[i].Hash == hash)
                    {
                        alreadyInList = true;
                        break;
                    }
                }
                if (!alreadyInList)
                {
                    rewardList.Add(def);
                }
            }

            try
            {
                sm.Save(SaveModes.Standard);
            }
            catch (Exception saveEx)
            {
                Plugin.Logger?.LogWarning($"SaveManager.Save erro ao liberar '{entry.DisplayName}': {saveEx.Message}");
            }

            entry.IsUnlocked = true;
            group.UnlockedCount++;

            BlueprintBehaviour.ShowExternalBanner($"✓ Liberado: {entry.DisplayName}!", 2.5f);
            Plugin.Logger?.LogInfo($"EventUnlocker: '{entry.DisplayName}' (hash={hash}, evento={group.Title}, reward={entry.IsReward}) liberado e salvo.");
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogWarning($"EventUnlocker UnlockItem erro: {ex.Message}");
        }
    }

    [HideFromIl2Cpp]
    private void HandleGamepadInput()
    {
        if (GamepadHelper.ConsumeSinglePress(XboxBtn.B, 0.30f))
        {
            CloseInternal();
            return;
        }

        if (_events.Count == 0) return;

        // LB / RB switches the selected event in the left column
        if (GamepadHelper.ConsumeSinglePress(XboxBtn.LB, 0.16f))
        {
            _selectedEventIndex = (_selectedEventIndex - 1 + _events.Count) % _events.Count;
            _itemPage = 0;
            _selectedRowOnPage = 0;
            return;
        }
        if (GamepadHelper.ConsumeSinglePress(XboxBtn.RB, 0.16f))
        {
            _selectedEventIndex = (_selectedEventIndex + 1) % _events.Count;
            _itemPage = 0;
            _selectedRowOnPage = 0;
            return;
        }

        var group = _events[_selectedEventIndex];
        int totalPages = Math.Max(1, (group.Items.Count + ItemsPerPage - 1) / ItemsPerPage);
        _itemPage = Math.Clamp(_itemPage, 0, totalPages - 1);

        // LT / RT switches pages in the right column
        if (totalPages > 1 && GamepadHelper.ConsumeSinglePress(XboxBtn.LT, 0.18f) && _itemPage > 0)
        {
            _itemPage--;
            _selectedRowOnPage = 0;
            return;
        }
        if (totalPages > 1 && GamepadHelper.ConsumeSinglePress(XboxBtn.RT, 0.18f) && _itemPage < totalPages - 1)
        {
            _itemPage++;
            _selectedRowOnPage = 0;
            return;
        }

        int start = _itemPage * ItemsPerPage;
        int pageCount = Math.Max(0, Math.Min(group.Items.Count, start + ItemsPerPage) - start);
        if (pageCount <= 0) return;

        _selectedRowOnPage = Math.Clamp(_selectedRowOnPage, 0, pageCount - 1);

        if (pageCount > 1)
        {
            if (GamepadHelper.NavUpRepeated)
            {
                _selectedRowOnPage = (_selectedRowOnPage - 1 + pageCount) % pageCount;
                return;
            }
            if (GamepadHelper.NavDownRepeated)
            {
                _selectedRowOnPage = (_selectedRowOnPage + 1) % pageCount;
                return;
            }
        }

        if (GamepadHelper.ConsumeSinglePress(XboxBtn.A, 0.22f))
        {
            var entry = group.Items[start + _selectedRowOnPage];
            if (!entry.IsUnlocked)
            {
                UnlockItem(group, entry);
            }
        }
    }

    private void OnGUI()
    {
        if (!_visible || FarmData.CurrentFarm == null) return;

        try
        {
            DrawWindow();
        }
        catch (Exception ex)
        {
            if (!_guiErrorLogged)
            {
                _guiErrorLogged = true;
                Plugin.Logger?.LogError($"EventUnlockerUI OnGUI erro: {ex}");
            }
        }
    }

    [HideFromIl2Cpp]
    private void DrawWindow()
    {
        EnsureStyles();

        bool pad = GamepadHelper.IsGamepad;

        float w = 780f;
        float h = 524f;
        float x = (Screen.width - w) * 0.5f;
        float y = (Screen.height - h) * 0.5f;

        // Warm Farm Together 2 wooden frame
        GUI.Box(new Rect(x - 4f, y - 4f, w + 8f, h + 8f), GUIContent.none, _boxOuter);
        GUI.Box(new Rect(x, y, w, h), GUIContent.none, _boxInner);
        GUI.Box(new Rect(x, y, w, 38f), GUIContent.none, _boxHeader);

        string headerTitle = "ITENS DE EVENTO";
        if (_events.Count > 0)
        {
            var cur = _events[Math.Clamp(_selectedEventIndex, 0, _events.Count - 1)];
            headerTitle = $"ITENS DE EVENTO  —  {cur.Title} ({cur.UnlockedCount}/{cur.Items.Count})";
        }
        GUI.Label(new Rect(x + 14f, y, w - 52f, 38f), GUIContent.Temp(headerTitle), _styleTitle);

        if (GUI.Button(new Rect(x + w - 34f, y + 6f, 26f, 26f), GUIContent.Temp("X"), _styleBtnNeutral))
        {
            CloseInternal();
            return;
        }

        if (_events.Count == 0)
        {
            GUI.Label(new Rect(x + 20f, y + 210f, w - 40f, 60f),
                GUIContent.Temp("Nenhum evento sazonal encontrado no catálogo do jogo."),
                _styleEmpty);
        }
        else
        {
            _selectedEventIndex = Math.Clamp(_selectedEventIndex, 0, _events.Count - 1);

            float bodyTop = y + 46f;
            float bodyH = h - 94f;

            // Left column: Event Selector (232px)
            float leftX = x + 10f;
            float leftW = 232f;
            GUI.Box(new Rect(leftX, bodyTop, leftW, bodyH), GUIContent.none, _boxPanelDark);

            string leftHeader = pad
                ? $"{GamepadHelper.GetImguiBadge(XboxBtn.LB)} EVENTOS {GamepadHelper.GetImguiBadge(XboxBtn.RB)}"
                : "EVENTOS";
            GUI.Label(new Rect(leftX + 6f, bodyTop + 4f, leftW - 12f, 22f), GUIContent.Temp(leftHeader), _styleSectionHeader);

            float evY = bodyTop + 30f;
            float evBtnH = Math.Min(31f, (bodyH - 36f) / Math.Max(1, _events.Count) - 3f);

            for (int i = 0; i < _events.Count; i++)
            {
                var ev = _events[i];
                bool isSel = i == _selectedEventIndex;
                string btnLabel = $"{ev.Title}  ({ev.UnlockedCount}/{ev.Items.Count})";

                if (GUI.Button(new Rect(leftX + 6f, evY, leftW - 12f, evBtnH),
                    GUIContent.Temp(btnLabel),
                    isSel ? _styleEventBtnActive : _styleEventBtn))
                {
                    if (_selectedEventIndex != i)
                    {
                        _selectedEventIndex = i;
                        _itemPage = 0;
                        _selectedRowOnPage = 0;
                    }
                }
                evY += evBtnH + 3f;
            }

            // Right column: Paginated Individual Event Items
            float rightX = leftX + leftW + 10f;
            float rightW = w - (leftW + 30f);
            GUI.Box(new Rect(rightX, bodyTop, rightW, bodyH), GUIContent.none, _boxPanelDark);

            var activeEvent = _events[_selectedEventIndex];
            int totalPages = Math.Max(1, (activeEvent.Items.Count + ItemsPerPage - 1) / ItemsPerPage);
            _itemPage = Math.Clamp(_itemPage, 0, totalPages - 1);

            string rightHeader = totalPages > 1
                ? $"ITENS ({_itemPage + 1}/{totalPages})"
                : $"ITENS ({activeEvent.Items.Count})";
            GUI.Label(new Rect(rightX + 8f, bodyTop + 4f, rightW - 16f, 22f), GUIContent.Temp(rightHeader), _styleSectionHeader);

            int start = _itemPage * ItemsPerPage;
            int end = Math.Min(activeEvent.Items.Count, start + ItemsPerPage);
            int pageCount = Math.Max(0, end - start);
            if (pageCount > 0) _selectedRowOnPage = Math.Clamp(_selectedRowOnPage, 0, pageCount - 1);

            float rowY = bodyTop + 30f;
            for (int i = start; i < end; i++)
            {
                var item = activeEvent.Items[i];
                bool isFocused = pad && (i - start) == _selectedRowOnPage;
                Rect row = new Rect(rightX + 8f, rowY, rightW - 16f, 44f);

                if (isFocused)
                {
                    GUI.Box(new Rect(row.x - 2f, row.y - 2f, row.width + 4f, row.height + 4f), GUIContent.none, _boxCardSelectedBorder);
                    GUI.Box(row, GUIContent.none, _boxCardSelected);
                }
                else
                {
                    GUI.Box(row, GUIContent.none, _boxCard);
                }

                float actionW = pad ? 114f : 98f;
                GUI.Label(new Rect(row.x + 10f, row.y + 4f, row.width - actionW - 22f, 19f),
                    GUIContent.Temp(item.DisplayName), _styleItemName);
                GUI.Label(new Rect(row.x + 10f, row.y + 23f, row.width - actionW - 22f, 16f),
                    GUIContent.Temp(item.Subtitle), _styleItemMeta);

                Rect actionRect = new Rect(row.x + row.width - actionW - 8f, row.y + 8f, actionW, 28f);
                if (item.IsUnlocked)
                {
                    GUI.Box(actionRect, GUIContent.Temp("✓ Liberado"), _styleBadgeUnlocked);
                }
                else
                {
                    string unlockText = (pad && isFocused)
                        ? $"{GamepadHelper.GetImguiBadge(XboxBtn.A)} Liberar"
                        : "Liberar";
                    if (GUI.Button(actionRect, GUIContent.Temp(unlockText), _styleBtnUnlock))
                    {
                        UnlockItem(activeEvent, item);
                    }
                }

                rowY += 49f;
            }

            // Bottom navigation + close bar
            float navY = y + h - 38f;
            if (totalPages > 1)
            {
                string prevText = pad ? $"{GamepadHelper.GetImguiBadge(XboxBtn.LT)} ◀ Ant." : "◀ Anterior";
                string nextText = pad ? $"Próx. ▶ {GamepadHelper.GetImguiBadge(XboxBtn.RT)}" : "Próxima ▶";

                if (GUI.Button(new Rect(rightX, navY, 118f, 26f), GUIContent.Temp(prevText), _styleBtnNeutral) && _itemPage > 0)
                {
                    _itemPage--;
                    _selectedRowOnPage = 0;
                }
                if (GUI.Button(new Rect(rightX + rightW - 118f, navY, 118f, 26f), GUIContent.Temp(nextText), _styleBtnNeutral) && _itemPage < totalPages - 1)
                {
                    _itemPage++;
                    _selectedRowOnPage = 0;
                }
            }

            string closeText = pad ? $"{GamepadHelper.GetImguiBadge(XboxBtn.B)} Fechar" : "Fechar (ESC)";
            if (GUI.Button(new Rect(rightX + (rightW - 140f) * 0.5f, navY, 140f, 26f), GUIContent.Temp(closeText), _styleBtnNeutral))
            {
                CloseInternal();
            }

            string hintText = pad
                ? $"{GamepadHelper.GetImguiBadge(XboxBtn.LB)}/{GamepadHelper.GetImguiBadge(XboxBtn.RB)} Evento • {GamepadHelper.GetImguiBadge(XboxBtn.A)} Liberar"
                : "Clique em Liberar para salvar";
            GUI.Label(new Rect(leftX, navY, leftW, 26f), GUIContent.Temp(hintText), _styleFooterHint);
        }
    }

    [HideFromIl2Cpp]
    private static string GetSafeEventTitle(EventDefinition ev)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(ev.Title)) return ev.Title.Trim();
        }
        catch { }

        return ev.Event switch
        {
            SeasonalEvents.Halloween   => "Halloween",
            SeasonalEvents.Xmas        => "Natal",
            SeasonalEvents.Valentines  => "Dia dos Namorados",
            SeasonalEvents.Easter      => "Páscoa",
            SeasonalEvents.Solstice    => "Solstício",
            SeasonalEvents.Pets        => "Pets",
            SeasonalEvents.Patricks    => "São Patrício",
            SeasonalEvents.Hanami      => "Hanami",
            SeasonalEvents.Musical     => "Musical",
            SeasonalEvents.Sports      => "Esportes",
            SeasonalEvents.Anniversary => "Aniversário",
            SeasonalEvents.Magical     => "Mágico",
            _                          => ev.Event.ToString()
        };
    }

    [HideFromIl2Cpp]
    private static string GetSafeItemName(ItemDefinition def)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(def.Name)) return def.Name.Trim();
        }
        catch { }

        try
        {
            if (!string.IsNullOrWhiteSpace(def.SimpleName)) return def.SimpleName.Trim();
        }
        catch { }

        return def.Id ?? $"Item #{def.Hash}";
    }

    [HideFromIl2Cpp]
    private static string GetItemCategoryLabel(ItemDefinition def)
    {
        try
        {
            if (def.TryCast<FarmItemDefinition>() != null) return "Fazenda";
            if (def.TryCast<HouseItemDefinition>() != null) return "Casa";
            if (def.TryCast<TownItemDefinition>() != null) return "Cidade";
            if (def.TryCast<MineItemDefinition>() != null) return "Mina";
            if (def.TryCast<CustomizationItemDefinition>() != null) return "Personalização";
        }
        catch { }
        return "Especial";
    }

    [HideFromIl2Cpp]
    private static void ApplyCursorVisible(bool visible)
    {
        try
        {
            var gi = GameInit.Instance;
            if (gi != null)
            {
                gi.ShowCursor = visible;
                if (visible)
                {
                    gi.CursorLockMode = CursorLockMode.None;
                }
            }
        }
        catch { }

        if (visible)
        {
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }
    }

    [HideFromIl2Cpp]
    private static LocalPlayer FindLocalPlayer()
    {
        try { return UnityEngine.Object.FindObjectOfType<LocalPlayer>(); }
        catch { return null; }
    }

    [HideFromIl2Cpp]
    private void EnsureStyles()
    {
        if (_stylesReady && _texWoodInner != null) return;

        _texWoodOuter = MakeTex(new Color(0.38f, 0.21f, 0.10f, 0.98f));
        _texWoodInner = MakeTex(new Color(0.54f, 0.33f, 0.17f, 0.97f));
        _texWoodDark = MakeTex(new Color(0.42f, 0.25f, 0.13f, 0.92f));
        _texHeader = MakeTex(new Color(0.40f, 0.22f, 0.11f, 0.98f));
        _texCard = MakeTex(new Color(0.95f, 0.89f, 0.74f, 0.97f));
        _texCardSelected = MakeTex(new Color(1.00f, 0.96f, 0.84f, 1.00f));
        _texCardSelectedBorder = MakeTex(new Color(1.00f, 0.84f, 0.24f, 1.00f));
        _texEventBtn = MakeTex(new Color(0.34f, 0.19f, 0.10f, 0.95f));
        _texEventBtnActive = MakeTex(new Color(0.76f, 0.50f, 0.16f, 1.00f));
        _texBtnUnlock = MakeTex(new Color(0.20f, 0.58f, 0.28f, 0.98f));
        _texBtnUnlockHover = MakeTex(new Color(0.26f, 0.68f, 0.34f, 1.00f));
        _texBadgeUnlocked = MakeTex(new Color(0.22f, 0.44f, 0.24f, 0.88f));
        _texBtnNeutral = MakeTex(new Color(0.44f, 0.26f, 0.13f, 0.98f));

        _boxOuter = MakeBox(_texWoodOuter);
        _boxInner = MakeBox(_texWoodInner);
        _boxPanelDark = MakeBox(_texWoodDark);
        _boxHeader = MakeBox(_texHeader);
        _boxCard = MakeBox(_texCard);
        _boxCardSelected = MakeBox(_texCardSelected);
        _boxCardSelectedBorder = MakeBox(_texCardSelectedBorder);

        _styleTitle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        _styleTitle.normal.textColor = new Color(1.0f, 0.95f, 0.84f);

        _styleSectionHeader = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            richText = true
        };
        _styleSectionHeader.normal.textColor = new Color(1.0f, 0.93f, 0.76f);

        _styleEventBtn = MakeButtonStyle(_texEventBtn, _texWoodOuter, new Color(0.96f, 0.90f, 0.78f));
        _styleEventBtn.alignment = TextAnchor.MiddleLeft;
        _styleEventBtn.padding = new RectOffset(8, 6, 2, 2);

        _styleEventBtnActive = MakeButtonStyle(_texEventBtnActive, _texEventBtnActive, Color.white);
        _styleEventBtnActive.alignment = TextAnchor.MiddleLeft;
        _styleEventBtnActive.padding = new RectOffset(8, 6, 2, 2);

        _styleItemName = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            clipping = TextClipping.Clip
        };
        _styleItemName.normal.textColor = new Color(0.18f, 0.11f, 0.06f);

        _styleItemMeta = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            clipping = TextClipping.Clip
        };
        _styleItemMeta.normal.textColor = new Color(0.40f, 0.26f, 0.14f);

        _styleEmpty = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = true
        };
        _styleEmpty.normal.textColor = new Color(0.98f, 0.92f, 0.80f);

        _styleBtnUnlock = MakeButtonStyle(_texBtnUnlock, _texBtnUnlockHover, Color.white);

        _styleBadgeUnlocked = new GUIStyle(GUI.skin.box)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        _styleBadgeUnlocked.normal.background = _texBadgeUnlocked;
        _styleBadgeUnlocked.normal.textColor = new Color(0.84f, 1.0f, 0.86f);

        _styleBtnNeutral = MakeButtonStyle(_texBtnNeutral, _texWoodOuter, new Color(1.0f, 0.95f, 0.84f));

        _styleFooterHint = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            alignment = TextAnchor.MiddleCenter,
            richText = true
        };
        _styleFooterHint.normal.textColor = new Color(0.95f, 0.88f, 0.72f);

        _stylesReady = true;
    }

    [HideFromIl2Cpp]
    private static GUIStyle MakeButtonStyle(Texture2D normal, Texture2D hover, Color textColor)
    {
        var s = new GUIStyle(GUI.skin.button)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            padding = new RectOffset(4, 4, 2, 2),
            richText = true
        };
        s.normal.background = normal;
        s.hover.background = hover;
        s.active.background = hover;
        s.normal.textColor = textColor;
        s.hover.textColor = textColor;
        return s;
    }

    [HideFromIl2Cpp]
    private static GUIStyle MakeBox(Texture2D tex)
    {
        var s = new GUIStyle
        {
            padding = new RectOffset(0, 0, 0, 0),
            margin = new RectOffset(0, 0, 0, 0),
            border = new RectOffset(0, 0, 0, 0)
        };
        s.normal.background = tex;
        return s;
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
