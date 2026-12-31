using System;
using Logic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace UnlockHelper;

/// <summary>
/// Integrates Copy-Paste Area directly into Farm Together 2's native HUD widgets:
/// - WidgetPlayerMode (top mode banner + quick save/paste confirmation)
/// - WidgetCurrentItem (native item summary card with dimensions, ready/blocked counts, and FarmMoney cost)
/// - WidgetActions (native bottom action prompt bar with cloned prompt items)
/// </summary>
public static class BlueprintHudBridge
{
    private const string ActCopyName = "UnlockHelper_ActCopy";
    private const string ActPasteName = "UnlockHelper_ActPaste";
    private const string ActRotateName = "UnlockHelper_ActRotate";
    private const string ActSaveName = "UnlockHelper_ActSave";
    private const string ActRecycleName = "UnlockHelper_ActRecycle";
    private const string ActCancelName = "UnlockHelper_ActCancel";

    private static WidgetPlayerMode _playerMode;
    private static WidgetCurrentItem _currentItem;
    private static WidgetActions _actions;

    private static bool _inPlayerModeRefresh;
    private static bool _wasShowingModeBanner;
    private static string _lastShownBannerText;

    private static bool _wasOverridingCurrentItem;

    private static WidgetActions _actionsOwner;
    private static GameObject _actCopy;
    private static GameObject _actPaste;
    private static GameObject _actRotate;
    private static GameObject _actSave;
    private static GameObject _actRecycle;
    private static GameObject _actCancel;
    private static int _lastActionsStateHash = -1;

    public static void RequestHudRefresh()
    {
        try
        {
            if (_playerMode != null && _playerMode.gameObject != null && _playerMode.gameObject.activeInHierarchy)
            {
                OnPlayerModeRefresh(_playerMode);
            }
        }
        catch { _playerMode = null; }

        try
        {
            if (_currentItem != null && _currentItem.gameObject != null && _currentItem.gameObject.activeInHierarchy)
            {
                _currentItem.RefreshWidget();
            }
        }
        catch { _currentItem = null; }

        try
        {
            if (_actions != null && _actions.gameObject != null && _actions.gameObject.activeInHierarchy)
            {
                _actions.RefreshWidget();
            }
        }
        catch { _actions = null; }
    }

    // -------------------------------------------------------------------------
    // 1. WidgetPlayerMode (Top Mode Banner + Confirmation)
    // -------------------------------------------------------------------------
    public static void OnPlayerModeRefresh(WidgetPlayerMode widget)
    {
        if (widget == null) return;
        _playerMode = widget;

        if (_inPlayerModeRefresh) return;

        string bannerText = BlueprintBehaviour.GetExternalBannerText();

        if (string.IsNullOrEmpty(bannerText) &&
            (Plugin.EnableAreaTerraform == null || Plugin.EnableAreaTerraform.Value))
        {
            bannerText = AreaTerraformBehaviour.GetNativeModeBannerText();
        }

        if (string.IsNullOrEmpty(bannerText) &&
            (Plugin.EnableAreaRecycle == null || Plugin.EnableAreaRecycle.Value))
        {
            bannerText = AreaRecycleBehaviour.GetNativeModeBannerText();
        }

        if (string.IsNullOrEmpty(bannerText) &&
            (Plugin.EnableAreaCopyPaste == null || Plugin.EnableAreaCopyPaste.Value))
        {
            bannerText = BlueprintBehaviour.GetNativeModeBannerText();
        }

        if (!string.IsNullOrEmpty(bannerText))
        {
            _wasShowingModeBanner = true;
            if (_lastShownBannerText != bannerText)
            {
                _lastShownBannerText = bannerText;
                try
                {
                    widget.Show(bannerText);
                }
                catch { }
            }
        }
        else if (_wasShowingModeBanner)
        {
            _wasShowingModeBanner = false;
            _lastShownBannerText = null;
            _inPlayerModeRefresh = true;
            try
            {
                widget.Hide();
                widget.refresh();
            }
            catch { }
            finally
            {
                _inPlayerModeRefresh = false;
            }
        }
    }

    // -------------------------------------------------------------------------
    // 2. WidgetCurrentItem (Native Summary & Cost Card)
    // -------------------------------------------------------------------------
    public static bool OnCurrentItemRefresh(WidgetCurrentItem widget)
    {
        if (widget == null) return true;
        _currentItem = widget;

        bool copyEnabled = Plugin.EnableAreaCopyPaste == null || Plugin.EnableAreaCopyPaste.Value;
        bool recycleEnabled = Plugin.EnableAreaRecycle == null || Plugin.EnableAreaRecycle.Value;
        bool terraformEnabled = Plugin.EnableAreaTerraform == null || Plugin.EnableAreaTerraform.Value;

        bool showTerraform = terraformEnabled && AreaTerraformBehaviour.IsSelecting;
        bool showRecycle = !showTerraform && recycleEnabled && AreaRecycleBehaviour.IsActive;
        bool showCopyPaste = !showTerraform && !showRecycle && copyEnabled && BlueprintBehaviour.IsActiveMode;

        if (!showTerraform && !showRecycle && !showCopyPaste)
        {
            if (_wasOverridingCurrentItem)
            {
                _wasOverridingCurrentItem = false;
                try
                {
                    widget.ResetCurrentItem();
                }
                catch { }
            }
            return true;
        }

        _wasOverridingCurrentItem = true;

        try
        {
            widget.CanvasEnabled = true;
            widget.ResetProgress();

            if (showTerraform)
            {
                bool pad = GamepadHelper.IsGamepad;
                string actPrimary = pad ? GamepadHelper.GetTmpSprite(XboxBtn.A) : "Clique Esq.";
                string actToggle = pad ? GamepadHelper.GetTmpSprite(XboxBtn.RS) : "Z";

                var (sw, sh) = AreaTerraformBehaviour.GetSelectionDimensions();
                var eval = AreaTerraformBehaviour.LastEval;
                if (eval != null)
                {
                    string header = eval.Mode == Logic.TerraformModes.Side
                        ? $"<color=#6A1B9A>Borda em Área</color> ({sw}x{sh})"
                        : (eval.IsRaise
                            ? $"<color=#1B5E20>Elevar Terreno</color> ({sw}x{sh})"
                            : $"<color=#BF360C>Rebaixar Terreno</color> ({sw}x{sh})");
                    SetTmp(widget.NameLabel, header);

                    widget.InfoEnabled = true;
                    string statusLine = eval.BlockedCount > 0
                        ? $"<color=#2E7D32><b>Válidos: {eval.ValidCount}</b></color>  •  <color=#C62828><b>Bloq.: {eval.BlockedCount}</b></color>"
                        : $"<color=#2E7D32><b>Válidos: {eval.ValidCount}</b></color> ({sw * sh} tiles)";
                    SetTmp(widget.InfoLabel, statusLine);

                    widget.ActionEnabled = true;
                    string hint = eval.Mode == Logic.TerraformModes.Side
                        ? $"{actPrimary} no Canto B para aplicar"
                        : $"{actPrimary} aplicar  •  {actToggle} alterna";
                    SetTmp(widget.ActionLabel, hint);
                }
                else
                {
                    SetTmp(widget.NameLabel, $"Terreno em Área ({sw}x{sh})");
                    widget.InfoEnabled = true;
                    SetTmp(widget.InfoLabel, $"{sw * sh} tiles selecionados");
                    widget.ActionEnabled = true;
                    SetTmp(widget.ActionLabel, $"{actPrimary} no Canto B para aplicar");
                }
            }
            else if (showRecycle)
            {
                bool pad = GamepadHelper.IsGamepad;
                var (sw, sh) = AreaRecycleBehaviour.GetSelectionDimensions();
                var eval = AreaRecycleBehaviour.LastEval;
                SetTmp(widget.NameLabel, $"<color=#B71C1C>Reciclar Área</color> ({sw} × {sh})");

                widget.InfoEnabled = true;
                if (eval != null)
                {
                    string info = eval.SkippedProtectedCount > 0
                        ? $"<color=#C62828><b>Itens: {eval.RecyclableItemCount}</b></color>  •  Proteg.: {eval.SkippedProtectedCount}"
                        : $"<color=#C62828><b>Itens: {eval.RecyclableItemCount}</b></color> ({sw * sh} tiles)";
                    SetTmp(widget.InfoLabel, info);

                    widget.ActionEnabled = true;
                    SetTmp(widget.ActionLabel, $"Reembolso: {FormatMoneyNative(eval.TotalCoins, eval.TotalBills, eval.TotalMedals)}");
                }
                else
                {
                    SetTmp(widget.InfoLabel, $"{sw * sh} tiles selecionados");
                    widget.ActionEnabled = true;
                    SetTmp(widget.ActionLabel, pad
                        ? $"Canto B: {GamepadHelper.GetTmpSprite(XboxBtn.A)} Confirmar  •  {GamepadHelper.GetTmpSprite(XboxBtn.B)} Cancelar"
                        : "Ande até o outro canto e aperte F4");
                }
            }
            else if (BlueprintBehaviour.IsSelectingMode)
            {
                bool pad = GamepadHelper.IsGamepad;
                var (sw, sh) = BlueprintBehaviour.GetSelectionDimensions();
                SetTmp(widget.NameLabel, $"Copiar Área ({sw} × {sh})");

                widget.InfoEnabled = true;
                SetTmp(widget.InfoLabel, $"{sw * sh} tiles selecionados");

                widget.ActionEnabled = true;
                SetTmp(widget.ActionLabel, pad
                    ? $"Canto B: {GamepadHelper.GetTmpSprite(XboxBtn.A)} Salvar  •  {GamepadHelper.GetTmpSprite(XboxBtn.B)} Cancelar"
                    : "Ande até o outro canto e aperte F6");
            }
            else if (BlueprintBehaviour.IsInPastePreview)
            {
                var bp = BlueprintBehaviour.ActiveBlueprint;
                var eval = BlueprintBehaviour.LastEvaluation;
                if (bp != null)
                {
                    var (rw, rh) = bp.GetRotatedSize(BlueprintBehaviour.CurrentRotation);
                    SetTmp(widget.NameLabel, $"Colar Área ({rw} × {rh} • {bp.TotalItemCount} itens)");

                    widget.InfoEnabled = true;
                    if (eval != null)
                    {
                        string statusLine = eval.BlockedCount > 0
                            ? $"<color=#2E7D32><b>Prontos: {eval.ReadyCount}</b></color>  •  <color=#C62828><b>Bloq.: {eval.BlockedCount}</b></color>"
                            : $"<color=#2E7D32><b>Prontos: {eval.ReadyCount}</b></color>";
                        SetTmp(widget.InfoLabel, statusLine);

                        widget.ActionEnabled = true;
                        SetTmp(widget.ActionLabel, $"Custo: {FormatCostNative(eval)}");
                    }
                    else
                    {
                        SetTmp(widget.InfoLabel, "Calculando...");
                        widget.ActionEnabled = false;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogDebug($"WidgetCurrentItem override erro: {ex.Message}");
            return true;
        }

        return false;
    }

    // -------------------------------------------------------------------------
    // 3. WidgetActions (Native Bottom Action Bar Prompts)
    // -------------------------------------------------------------------------
    public static void OnActionsRefresh(WidgetActions wa)
    {
        if (wa == null) return;
        _actions = wa;

        try
        {
            EnsureActionPrompts(wa);
            if (_actCopy == null) return;

            bool allowBulk = !MultiplayerSyncQueue.IsGuestOnline;
            bool copyEnabled = allowBulk && (Plugin.EnableAreaCopyPaste == null || Plugin.EnableAreaCopyPaste.Value);
            bool presetsEnabled = allowBulk && (Plugin.EnableBlueprintPresets == null || Plugin.EnableBlueprintPresets.Value);
            bool recycleEnabled = allowBulk && (Plugin.EnableAreaRecycle == null || Plugin.EnableAreaRecycle.Value);
            bool terraformEnabled = allowBulk && (Plugin.EnableAreaTerraform == null || Plugin.EnableAreaTerraform.Value);

            var player = wa.Player;
            bool onFarm = player != null && player.IsInFarm && !player.IsBusy;

            if (!onFarm || (!copyEnabled && !presetsEnabled && !recycleEnabled && !terraformEnabled))
            {
                SetActiveSafe(_actCopy, false);
                SetActiveSafe(_actPaste, false);
                SetActiveSafe(_actRotate, false);
                SetActiveSafe(_actSave, false);
                SetActiveSafe(_actRecycle, false);
                SetActiveSafe(_actCancel, false);
                RebuildIfStateChanged(wa, 0);
                return;
            }

            bool pad = GamepadHelper.IsGamepad;
            int padBit = pad ? 1000 : 0;

            if (terraformEnabled && AreaTerraformBehaviour.IsSelecting)
            {
                HideConflictingGameActions(wa);

                // Keep FT2's native [Z] / [RS] Raise/Lower prompt visible in Height mode!
                var eval = AreaTerraformBehaviour.LastEval;
                if (eval == null || eval.Mode == Logic.TerraformModes.Height)
                {
                    SetActiveSafe(wa.TerraformUpDown, true);
                }

                string applyLabel = (eval != null && eval.Mode == Logic.TerraformModes.Side)
                    ? "Aplicar Borda"
                    : ((eval == null || eval.IsRaise) ? "Elevar Área" : "Rebaixar Área");

                SetPromptText(_actPaste, "Clique Esq.", GamepadHelper.GetTmpSprite(XboxBtn.A), applyLabel, pad);
                SetPromptIcon(_actPaste, CustomIcons.ActionTerraformSprite);
                SetPromptText(_actCancel, "ESC", GamepadHelper.GetTmpSprite(XboxBtn.B), "Cancelar Seleção", pad);

                SetActiveSafe(_actCopy, false);
                SetActiveSafe(_actPaste, true);
                SetActiveSafe(_actRotate, false);
                SetActiveSafe(_actSave, false);
                SetActiveSafe(_actRecycle, false);
                SetActiveSafe(_actCancel, true);

                int tfHash = padBit + 40 + (eval == null ? 0 : (eval.Mode == Logic.TerraformModes.Side ? 3 : (eval.IsRaise ? 1 : 2)));
                RebuildIfStateChanged(wa, tfHash);
            }
            else if (recycleEnabled && AreaRecycleBehaviour.IsActive)
            {
                HideConflictingGameActions(wa);

                SetPromptText(_actRecycle, "F4", GamepadHelper.GetTmpSprite(XboxBtn.A), "Confirmar Reciclagem", pad);
                SetPromptText(_actCancel, "ESC", GamepadHelper.GetTmpSprite(XboxBtn.B), "Cancelar", pad);

                SetActiveSafe(_actCopy, false);
                SetActiveSafe(_actPaste, false);
                SetActiveSafe(_actRotate, false);
                SetActiveSafe(_actSave, false);
                SetActiveSafe(_actRecycle, AreaRecycleBehaviour.IsSelecting);
                SetActiveSafe(_actCancel, true);

                RebuildIfStateChanged(wa, padBit + (AreaRecycleBehaviour.IsSelecting ? 30 : 31));
            }
            else if (copyEnabled && BlueprintBehaviour.IsSelectingMode)
            {
                HideConflictingGameActions(wa);

                SetPromptText(_actCopy, "F6", GamepadHelper.GetTmpSprite(XboxBtn.A), "Salvar Área", pad);
                SetPromptText(_actCancel, "ESC", GamepadHelper.GetTmpSprite(XboxBtn.B), "Cancelar", pad);

                SetActiveSafe(_actCopy, true);
                SetActiveSafe(_actPaste, false);
                SetActiveSafe(_actRotate, false);
                SetActiveSafe(_actSave, false);
                SetActiveSafe(_actRecycle, false);
                SetActiveSafe(_actCancel, true);

                RebuildIfStateChanged(wa, padBit + 10);
            }
            else if (copyEnabled && BlueprintBehaviour.IsInPastePreview)
            {
                HideConflictingGameActions(wa);

                SetPromptText(_actPaste, "Clique Esq.", GamepadHelper.GetTmpSprite(XboxBtn.A), "Colar", pad);
                SetPromptIcon(_actPaste, CustomIcons.ActionPasteSprite);
                SetPromptText(_actRotate, "R", GamepadHelper.GetTmpSprite(XboxBtn.X), "Girar 90°", pad);
                SetPromptText(_actSave, "G", GamepadHelper.GetTmpSprite(XboxBtn.Y), "Salvar Preset", pad);
                SetPromptText(_actCopy, "F6", GamepadHelper.GetTmpChord(XboxBtn.LS, XboxBtn.X), "Nova Cópia", pad);
                SetPromptText(_actCancel, "ESC", GamepadHelper.GetTmpSprite(XboxBtn.B), "Cancelar", pad);

                SetActiveSafe(_actPaste, true);
                SetActiveSafe(_actRotate, true);
                SetActiveSafe(_actSave, presetsEnabled);
                SetActiveSafe(_actCopy, true);
                SetActiveSafe(_actRecycle, false);
                SetActiveSafe(_actCancel, true);

                RebuildIfStateChanged(wa, padBit + (presetsEnabled ? 21 : 20));
            }
            else
            {
                // Idle on farm: keep all normal game actions intact and append enabled construction tools
                bool hasSaved = copyEnabled && BlueprintBehaviour.HasSavedBlueprint;

                SetPromptText(_actCopy, "F6", GamepadHelper.GetTmpChord(XboxBtn.LS, XboxBtn.X), "Copiar Área", pad);
                SetActiveSafe(_actCopy, copyEnabled);

                if (hasSaved)
                {
                    SetPromptText(_actPaste, "F7", GamepadHelper.GetTmpChord(XboxBtn.LS, XboxBtn.Y), "Colar Área", pad);
                    SetPromptIcon(_actPaste, CustomIcons.ActionPasteSprite);
                    SetActiveSafe(_actPaste, true);
                }
                else
                {
                    SetActiveSafe(_actPaste, false);
                }

                if (presetsEnabled)
                {
                    SetPromptText(_actSave, "F10", GamepadHelper.GetTmpChord(XboxBtn.LS, XboxBtn.RB), "Presets", pad);
                    SetActiveSafe(_actSave, true);
                }
                else
                {
                    SetActiveSafe(_actSave, false);
                }

                if (recycleEnabled)
                {
                    SetPromptText(_actRecycle, "F4", GamepadHelper.GetTmpChord(XboxBtn.LS, XboxBtn.B), "Reciclar Área", pad);
                    SetActiveSafe(_actRecycle, true);
                }
                else
                {
                    SetActiveSafe(_actRecycle, false);
                }

                SetActiveSafe(_actRotate, false);
                SetActiveSafe(_actCancel, false);

                int idleHash = padBit + 100 + (copyEnabled ? 1 : 0) + (hasSaved ? 2 : 0) + (presetsEnabled ? 4 : 0) + (recycleEnabled ? 8 : 0);
                RebuildIfStateChanged(wa, idleHash);
            }
        }
        catch (Exception ex)
        {
            Plugin.Logger?.LogDebug($"WidgetActions refresh erro: {ex.Message}");
        }
    }

    private static void EnsureActionPrompts(WidgetActions wa)
    {
        if (_actionsOwner == wa && _actCopy != null) return;

        var fallbackTemplate = wa.ExtraAction ?? wa.RotateAction ?? wa.CancelAction ?? wa.MoveAction;
        if (fallbackTemplate == null || fallbackTemplate.transform == null || fallbackTemplate.transform.parent == null) return;

        Transform parent = fallbackTemplate.transform.parent;

        _actCopy = GetOrClonePrompt(fallbackTemplate, parent, ActCopyName);
        _actPaste = GetOrClonePrompt(fallbackTemplate, parent, ActPasteName);
        _actRotate = GetOrClonePrompt(wa.RotateAction ?? fallbackTemplate, parent, ActRotateName);
        _actSave = GetOrClonePrompt(fallbackTemplate, parent, ActSaveName);
        _actRecycle = GetOrClonePrompt(fallbackTemplate, parent, ActRecycleName);
        _actCancel = GetOrClonePrompt(wa.CancelAction ?? fallbackTemplate, parent, ActCancelName);

        // Apply contextual custom icons to our custom mod actions (Rotate and Cancel inherit FT2's native icons)
        SetPromptIcon(_actCopy, CustomIcons.ActionCopySprite);
        SetPromptIcon(_actPaste, CustomIcons.ActionPasteSprite);
        SetPromptIcon(_actSave, CustomIcons.ActionPresetsSprite);
        SetPromptIcon(_actRecycle, CustomIcons.ActionRecycleSprite);

        _actionsOwner = wa;
        _lastActionsStateHash = -1;
    }

    private static void SetPromptIcon(GameObject promptObj, Sprite iconSprite)
    {
        if (promptObj == null || iconSprite == null) return;
        try
        {
            var imgs = promptObj.GetComponentsInChildren<Image>(true);
            if (imgs == null || imgs.Length == 0) return;

            var rootImg = promptObj.GetComponent<Image>();
            Image target = null;

            // 1. Prefer a child Image explicitly named with "Icon"
            for (int i = 0; i < imgs.Length; i++)
            {
                var img = imgs[i];
                if (img == null || img == rootImg) continue;
                string n = img.gameObject.name ?? string.Empty;
                if (n.IndexOf("icon", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    target = img;
                    break;
                }
            }

            // 2. Fallback: pick the foreground child Image (skipping background/frame/border/shadow images)
            if (target == null)
            {
                for (int i = imgs.Length - 1; i >= 0; i--)
                {
                    var img = imgs[i];
                    if (img == null || img == rootImg) continue;
                    string n = img.gameObject.name ?? string.Empty;
                    if (n.IndexOf("bg", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("back", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("frame", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("border", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("shadow", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        continue;
                    }
                    target = img;
                    break;
                }
            }

            // 3. Final fallback: last child Image if any
            if (target == null && imgs.Length > 1)
            {
                target = imgs[imgs.Length - 1];
            }

            if (target != null && target.sprite != iconSprite)
            {
                target.sprite = iconSprite;
                target.preserveAspect = true;
                target.color = Color.white;
            }
        }
        catch { }
    }

    private static GameObject GetOrClonePrompt(GameObject template, Transform parent, string name)
    {
        var existing = parent.Find(name);
        if (existing != null) return existing.gameObject;

        var clone = UnityEngine.Object.Instantiate(template, parent);
        clone.name = name;
        clone.SetActive(false);

        StripLocalizers(clone);
        return clone;
    }

    private static void HideConflictingGameActions(WidgetActions wa)
    {
        SetActiveSafe(wa.MainAction, false);
        SetActiveSafe(wa.CancelAction, false);
        SetActiveSafe(wa.RecycleAction, false);
        SetActiveSafe(wa.RecycleAddAction, false);
        SetActiveSafe(wa.MoveAction, false);
        SetActiveSafe(wa.MoveAddAction, false);
        SetActiveSafe(wa.RotateAction, false);
        SetActiveSafe(wa.CustomizeAction, false);
        SetActiveSafe(wa.AutoTractorAction, false);
        SetActiveSafe(wa.TerraformUpDown, false);
        SetActiveSafe(wa.ExtraAction, false);
    }

    private static void RebuildIfStateChanged(WidgetActions wa, int stateHash)
    {
        if (_lastActionsStateHash == stateHash) return;
        _lastActionsStateHash = stateHash;

        try
        {
            var parent = _actCopy != null ? _actCopy.transform.parent : null;
            var rt = parent != null ? parent.TryCast<RectTransform>() : null;
            if (rt != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
            }
        }
        catch { }
    }

    private static void SetPromptText(GameObject promptObj, string kbKeyLabel, string xboxSpriteTag, string actionLabel, bool isGamepad)
    {
        if (promptObj == null) return;
        var tmps = promptObj.GetComponentsInChildren<TextMeshProUGUI>(true);
        if (tmps == null || tmps.Length == 0) return;

        if (tmps.Length == 1)
        {
            tmps[0].text = isGamepad
                ? $"{xboxSpriteTag}\n{actionLabel}"
                : $"<b>[{kbKeyLabel}]</b>\n{actionLabel}";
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

    private static void SetActiveSafe(GameObject go, bool active)
    {
        if (go != null && go.activeSelf != active)
        {
            go.SetActive(active);
        }
    }

    private static void SetTmp(TextMeshProUGUI tmp, string text)
    {
        if (tmp != null) tmp.text = text;
    }

    internal static string FormatMoneyNative(long coins, long bills, long medals)
    {
        if (coins <= 0 && bills <= 0 && medals <= 0)
        {
            return "Grátis";
        }

        try
        {
            var fm = new FarmMoney(coins, bills, medals);
            var sb = new Il2CppSystem.Text.StringBuilder();
            fm.ToString(sb, false, default);
            string nativeStr = sb.ToString();
            if (!string.IsNullOrWhiteSpace(nativeStr))
            {
                return nativeStr;
            }
        }
        catch { }

        string s = string.Empty;
        if (coins > 0) s += $"{coins:N0} Ouro";
        if (bills > 0) s += (s.Length > 0 ? " + " : "") + $"{bills:N0} Diam.";
        if (medals > 0) s += (s.Length > 0 ? " + " : "") + $"{medals:N0} Med.";
        return s.Length > 0 ? s : "Grátis";
    }

    private static string FormatCostNative(PasteEvaluation eval)
    {
        if (eval == null) return "Grátis";
        return FormatMoneyNative(eval.TotalCoins, eval.TotalBills, eval.TotalMedals);
    }

    private static void StripLocalizers(GameObject root)
    {
        DestroyAll<UILocalizeLabel>(root);
        DestroyAll<UILocalizeLabel_Dialog>(root);
        DestroyAll<UILocalizeLabel_PS4>(root);
        DestroyAll<UILocalizeLabel_Sprite>(root);
        DestroyAll<UILocalizeSprite>(root);
    }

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
