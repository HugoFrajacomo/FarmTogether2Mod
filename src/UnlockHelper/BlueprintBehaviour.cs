using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.Attributes;
using Logic;
using Logic.Farm;
using UnityEngine;

namespace UnlockHelper;

public class BlueprintBehaviour : MonoBehaviour
{
    private const int VK_F6 = 0x75;
    private const int VK_F7 = 0x76;
    private const int VK_R = 0x52;
    private const int VK_ESCAPE = 0x1B;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    public BlueprintBehaviour(IntPtr ptr) : base(ptr) { }

    private enum BuilderMode
    {
        Idle,
        SelectingCornerB,
        PastePreview
    }

    public static bool IsInPastePreview { get; private set; }

    private BuilderMode _mode = BuilderMode.Idle;
    private FarmTileId _cornerA;
    private FarmTileId _lastTileId;
    private bool _hasLastTile = false;

    private AreaBlueprint _blueprint;
    private PasteEvaluation _lastEval;
    private int _rotation = 0;
    private readonly PasteOptions _options = new();

    private readonly BlueprintPreviewRenderer _renderer = new();
    private LocalPlayer _cachedPlayer;

    private int _lastPreviewBpVersion = -1;
    private int _lastPreviewRotation = -1;
    private int _lastPreviewOptionsHash = -1;
    private float _nextEvalTime = 0f;
    private float _pasteReadyTime = 0f;
    private Rect _builderPanelRect;
    private bool _previewErrorLogged = false;

    private string _toastMessage = null;
    private float _toastExpireTime = 0f;

    private bool _f6WasDown;
    private bool _f7WasDown;
    private bool _rWasDown;
    private bool _escWasDown;

    private bool _stylesReady = false;
    private Texture2D _texBg;
    private Texture2D _texHeader;
    private Texture2D _texBorder;
    private Texture2D _texBtn;
    private Texture2D _texBtnActive;
    private Texture2D _texBtnConfirm;

    private GUIStyle _boxBg;
    private GUIStyle _boxHeader;
    private GUIStyle _boxBorder;
    private GUIStyle _styleTitle;
    private GUIStyle _styleText;
    private GUIStyle _styleGood;
    private GUIStyle _styleBad;
    private GUIStyle _styleHint;
    private GUIStyle _styleBtn;
    private GUIStyle _styleBtnActive;
    private GUIStyle _styleBtnConfirm;

    private bool _guiErrorLogged = false;

    private void Update()
    {
        var farm = FarmData.CurrentFarm;
        if (farm == null)
        {
            if (_mode != BuilderMode.Idle)
            {
                CancelMode();
            }
            IsInPastePreview = false;
            _cachedPlayer = null;
            return;
        }

        var player = GetLocalPlayer();
        if (player == null || !player.IsInFarm)
        {
            if (_mode != BuilderMode.Idle)
            {
                _renderer.Clear();
            }
            IsInPastePreview = false;
            return;
        }

        IsInPastePreview = (_mode == BuilderMode.PastePreview && !player.IsBusy);

        _renderer.TickFlash();

        HandleHotkeys(farm, player);

        var currentTileId = player.CurrentTileId;
        bool tileMoved = !_hasLastTile ||
                         currentTileId._TileX != _lastTileId._TileX ||
                         currentTileId._TileY != _lastTileId._TileY;

        if (_mode == BuilderMode.SelectingCornerB)
        {
            if (tileMoved)
            {
                _lastTileId = currentTileId;
                _hasLastTile = true;
                _renderer.RenderSelection(farm, _cornerA, currentTileId);
            }
        }
        else if (_mode == BuilderMode.PastePreview && _blueprint != null)
        {
            int optHash = _options.GetHash();
            bool needsRefresh = tileMoved ||
                                _lastPreviewBpVersion != _blueprint.Version ||
                                _lastPreviewRotation != _rotation ||
                                _lastPreviewOptionsHash != optHash ||
                                Time.unscaledTime >= _nextEvalTime;

            if (needsRefresh)
            {
                _lastTileId = currentTileId;
                _hasLastTile = true;
                _lastPreviewBpVersion = _blueprint.Version;
                _lastPreviewRotation = _rotation;
                _lastPreviewOptionsHash = optHash;
                _nextEvalTime = Time.unscaledTime + 0.6f;

                try
                {
                    _lastEval = _blueprint.Evaluate(farm, player, currentTileId, _rotation, _options);
                    _renderer.RenderPastePreview(farm, _blueprint, _lastEval, currentTileId, _rotation, _options);
                }
                catch (Exception ex)
                {
                    if (!_previewErrorLogged)
                    {
                        _previewErrorLogged = true;
                        Plugin.Logger?.LogWarning($"Erro ao atualizar preview: {ex}");
                    }
                }
            }
        }
    }

    [HideFromIl2Cpp]
    private void HandleHotkeys(FarmData farm, LocalPlayer player)
    {
        if (!Application.isFocused)
        {
            _f6WasDown = _f7WasDown = _rWasDown = _escWasDown = false;
            return;
        }

        bool f6 = (GetAsyncKeyState(VK_F6) & 0x8000) != 0;
        bool f7 = (GetAsyncKeyState(VK_F7) & 0x8000) != 0;
        bool r = (GetAsyncKeyState(VK_R) & 0x8000) != 0;
        bool esc = (GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0;

        bool canAct = !player.IsBusy;

        if (canAct && f6 && !_f6WasDown)
        {
            OnPressF6(farm, player);
        }
        if (canAct && f7 && !_f7WasDown)
        {
            OnPressF7(farm, player);
        }
        if (canAct && r && !_rWasDown && _mode == BuilderMode.PastePreview)
        {
            _rotation = (_rotation + 1) % 4;
            ForcePreviewRefresh();
        }
        if (canAct && esc && !_escWasDown && _mode != BuilderMode.Idle)
        {
            CancelMode();
            ShowToast("Modo cópia/colar cancelado. Aperte F7 para voltar ao preview ou F6 para nova cópia.");
        }

        _f6WasDown = f6;
        _f7WasDown = f7;
        _rWasDown = r;
        _escWasDown = esc;
    }

    [HideFromIl2Cpp]
    private void OnPressF6(FarmData farm, LocalPlayer player)
    {
        if (_mode == BuilderMode.SelectingCornerB)
        {
            // Finish selection & copy
            var cornerB = player.CurrentTileId;
            var captured = AreaBlueprint.Capture(farm, _cornerA, cornerB);
            if (captured == null || (captured.TotalItemCount == 0 && !HasAnyFloorOrPlow(captured)))
            {
                CancelMode();
                ShowToast("Área selecionada não tem itens copiáveis.");
                return;
            }

            _renderer.TriggerSavedFlash(farm, _cornerA, cornerB);
            _blueprint = captured;
            _rotation = 0;
            _mode = BuilderMode.PastePreview;
            _pasteReadyTime = Time.unscaledTime + 0.30f;
            ForcePreviewRefresh();
            ShowToast($"✓ ÁREA SALVA ({captured.Width}×{captured.Height}): {captured.TotalItemCount} itens! Clique esquerdo para colar.");
        }
        else
        {
            // Start new area selection at current tile
            _cornerA = player.CurrentTileId;
            _mode = BuilderMode.SelectingCornerB;
            _lastTileId = _cornerA;
            _hasLastTile = true;
            _renderer.RenderSelection(farm, _cornerA, _cornerA);
            ShowToast("Canto A marcado! Ande até o canto oposto e aperte F6 novamente para copiar.");
        }
    }

    [HideFromIl2Cpp]
    private void OnPressF7(FarmData farm, LocalPlayer player)
    {
        if (_mode == BuilderMode.PastePreview && _blueprint != null)
        {
            ExecutePasteNow(farm, player);
        }
        else if (_mode == BuilderMode.Idle && _blueprint != null)
        {
            _mode = BuilderMode.PastePreview;
            _pasteReadyTime = Time.unscaledTime + 0.30f;
            ForcePreviewRefresh();
            ShowToast($"Preview reativado ({_blueprint.Width}×{_blueprint.Height}). Clique esquerdo para colar.");
        }
        else
        {
            ShowToast("Nenhuma área copiada ainda. Aperte F6 para marcar o primeiro canto.");
        }
    }

    [HideFromIl2Cpp]
    private void ExecutePasteNow(FarmData farm, LocalPlayer player)
    {
        if (_blueprint == null || farm == null || player == null) return;

        _pasteReadyTime = Time.unscaledTime + 0.25f;
        var (placed, skipped) = _blueprint.ExecutePaste(farm, player, player.CurrentTileId, _rotation, _options);
        ForcePreviewRefresh();

        if (placed > 0)
        {
            ShowToast(skipped > 0
                ? $"Colado: {placed} itens! ({skipped} bloqueados/ignorados)"
                : $"Colado com sucesso: {placed} itens!");
        }
        else
        {
            ShowToast($"Nenhum item pôde ser colocado aqui ({skipped} bloqueados — verifique espaço/estação/dinheiro).");
        }
    }

    [HideFromIl2Cpp]
    private void CancelMode()
    {
        _mode = BuilderMode.Idle;
        IsInPastePreview = false;
        _hasLastTile = false;
        _renderer.Clear();
    }

    [HideFromIl2Cpp]
    private void ForcePreviewRefresh()
    {
        _hasLastTile = false;
        _lastPreviewBpVersion = -1;
        _nextEvalTime = 0f;
    }

    [HideFromIl2Cpp]
    private void ShowToast(string msg)
    {
        _toastMessage = msg;
        _toastExpireTime = Time.unscaledTime + 4.5f;
    }

    [HideFromIl2Cpp]
    private static bool HasAnyFloorOrPlow(AreaBlueprint bp)
    {
        for (int i = 0; i < bp.Tiles.Count; i++)
        {
            if (bp.Tiles[i].IsEmptyPlowed || bp.Tiles[i].FloorType != FarmFloorType.Grass) return true;
        }
        return false;
    }

    [HideFromIl2Cpp]
    private LocalPlayer GetLocalPlayer()
    {
        if (_cachedPlayer != null) return _cachedPlayer;
        try
        {
            _cachedPlayer = UnityEngine.Object.FindObjectOfType<LocalPlayer>();
        }
        catch { }
        return _cachedPlayer;
    }

    private void OnDestroy()
    {
        _renderer.DestroyAll();
    }

    private void OnGUI()
    {
        if (FarmData.CurrentFarm == null) return;

        bool hasToast = !string.IsNullOrEmpty(_toastMessage) && Time.unscaledTime < _toastExpireTime;
        if (_mode == BuilderMode.Idle && !hasToast) return;

        try
        {
            EnsureStyles();

            if (_mode != BuilderMode.Idle)
            {
                DrawBuilderPanel();
            }

            // Left-click anywhere outside our HUD panels confirms pasting in PastePreview mode
            if (_mode == BuilderMode.PastePreview && _blueprint != null && Time.unscaledTime >= _pasteReadyTime)
            {
                var ev = Event.current;
                var player = GetLocalPlayer();
                if (ev != null &&
                    ev.type == EventType.MouseDown &&
                    ev.button == 0 &&
                    player != null &&
                    player.IsInFarm &&
                    !player.IsBusy &&
                    !_builderPanelRect.Contains(ev.mousePosition) &&
                    !OverlayBehaviour.IsPointInsideOverlay(ev.mousePosition))
                {
                    ev.Use();
                    ExecutePasteNow(FarmData.CurrentFarm, player);
                }
            }

            if (hasToast)
            {
                DrawToast();
            }
        }
        catch (Exception ex)
        {
            if (!_guiErrorLogged)
            {
                _guiErrorLogged = true;
                Plugin.Logger?.LogError($"BlueprintBehaviour OnGUI erro: {ex}");
            }
        }
    }

    [HideFromIl2Cpp]
    private void DrawBuilderPanel()
    {
        var farm = FarmData.CurrentFarm;
        var player = GetLocalPlayer();
        if (farm == null || player == null) return;

        float w = 440f;
        float h = _mode == BuilderMode.PastePreview ? 156f : 86f;
        float x = (Screen.width - w) * 0.5f;
        float y = 14f;
        _builderPanelRect = new Rect(x, y, w, h);

        GUI.Box(new Rect(x - 1f, y - 1f, w + 2f, h + 2f), GUIContent.none, _boxBorder);
        GUI.Box(new Rect(x, y, w, h), GUIContent.none, _boxBg);
        GUI.Box(new Rect(x, y, w, 28f), GUIContent.none, _boxHeader);

        if (_mode == BuilderMode.SelectingCornerB)
        {
            var cur = player.CurrentTileId;
            int sw = Math.Min(AreaBlueprint.MaxSelectionSpan, Math.Abs(cur._TileX - _cornerA._TileX) + 1);
            int sh = Math.Min(AreaBlueprint.MaxSelectionSpan, Math.Abs(cur._TileY - _cornerA._TileY) + 1);

            GUI.Label(new Rect(x + 10f, y, w - 20f, 28f),
                GUIContent.Temp($"SELECIONANDO ÁREA PARA COPIAR — {sw} × {sh} ({sw * sh} tiles)"),
                _styleTitle);

            GUI.Label(new Rect(x + 10f, y + 32f, w - 20f, 20f),
                GUIContent.Temp("Ande até o canto oposto e aperte F6 para copiar (ESC para cancelar)."),
                _styleText);

            if (GUI.Button(new Rect(x + 10f, y + 56f, 180f, 22f), GUIContent.Temp("Copiar Área Agora (F6)"), _styleBtnConfirm))
            {
                OnPressF6(farm, player);
            }
            if (GUI.Button(new Rect(x + w - 130f, y + 56f, 120f, 22f), GUIContent.Temp("Cancelar (ESC)"), _styleBtn))
            {
                CancelMode();
            }
            return;
        }

        // Paste Preview Panel
        if (_blueprint == null) return;

        var (rw, rh) = _blueprint.GetRotatedSize(_rotation);
        string title = $"PREVIEW COLAR — {rw} × {rh} ({_blueprint.TotalItemCount} itens • Rot. {_rotation * 90}°)";
        GUI.Label(new Rect(x + 10f, y, w - 36f, 28f), GUIContent.Temp(title), _styleTitle);

        if (GUI.Button(new Rect(x + w - 26f, y + 3f, 22f, 22f), GUIContent.Temp("X"), _styleBtn))
        {
            CancelMode();
            return;
        }

        // Row 1: Ready / Blocked + Cost
        if (_lastEval != null)
        {
            GUI.Label(new Rect(x + 10f, y + 32f, 110f, 20f),
                GUIContent.Temp($"Prontos: {_lastEval.ReadyCount}"), _styleGood);
            GUI.Label(new Rect(x + 120f, y + 32f, 125f, 20f),
                GUIContent.Temp($"Bloqueados: {_lastEval.BlockedCount}"),
                _lastEval.BlockedCount > 0 ? _styleBad : _styleText);

            string cost = FormatCost(_lastEval);
            GUI.Label(new Rect(x + 245f, y + 32f, w - 255f, 20f),
                GUIContent.Temp($"Custo: {cost}"), _styleText);
        }

        // Row 2: Option toggles
        float ty = y + 58f;
        float optW = (w - 29f) / 4f;
        bool optChanged = false;

        if (GUI.Button(new Rect(x + 10f, ty, optW, 22f),
            GUIContent.Temp(_options.IncludeTileMods ? "✓ Aspersores" : "Aspersores"),
            _options.IncludeTileMods ? _styleBtnActive : _styleBtn))
        {
            _options.IncludeTileMods = !_options.IncludeTileMods;
            optChanged = true;
        }
        if (GUI.Button(new Rect(x + 10f + (optW + 3f) * 1, ty, optW, 22f),
            GUIContent.Temp(_options.IncludeFences ? "✓ Cercas" : "Cercas"),
            _options.IncludeFences ? _styleBtnActive : _styleBtn))
        {
            _options.IncludeFences = !_options.IncludeFences;
            optChanged = true;
        }
        if (GUI.Button(new Rect(x + 10f + (optW + 3f) * 2, ty, optW, 22f),
            GUIContent.Temp(_options.IncludeFloors ? "✓ Pisos" : "Pisos"),
            _options.IncludeFloors ? _styleBtnActive : _styleBtn))
        {
            _options.IncludeFloors = !_options.IncludeFloors;
            optChanged = true;
        }
        if (GUI.Button(new Rect(x + 10f + (optW + 3f) * 3, ty, optW, 22f),
            GUIContent.Temp(_options.IncludeEmptyPlow ? "✓ Arar solo" : "Arar solo"),
            _options.IncludeEmptyPlow ? _styleBtnActive : _styleBtn))
        {
            _options.IncludeEmptyPlow = !_options.IncludeEmptyPlow;
            optChanged = true;
        }

        if (optChanged)
        {
            ForcePreviewRefresh();
        }

        // Row 3: Action buttons
        float ay = y + 88f;
        float actW = (w - 29f) / 4f;

        if (GUI.Button(new Rect(x + 10f, ay, actW + 18f, 26f), GUIContent.Temp("Colar (Clique Esq.)"), _styleBtnConfirm))
        {
            ExecutePasteNow(farm, player);
        }
        if (GUI.Button(new Rect(x + 10f + actW + 21f, ay, actW - 6f, 26f), GUIContent.Temp("Girar 90° (R)"), _styleBtn))
        {
            _rotation = (_rotation + 1) % 4;
            ForcePreviewRefresh();
        }
        if (GUI.Button(new Rect(x + 10f + (actW * 2) + 18f, ay, actW - 6f, 26f), GUIContent.Temp("Nova Cópia (F6)"), _styleBtn))
        {
            OnPressF6(farm, player);
        }
        if (GUI.Button(new Rect(x + 10f + (actW * 3) + 15f, ay, actW - 6f, 26f), GUIContent.Temp("Sair (ESC)"), _styleBtn))
        {
            CancelMode();
        }

        // Footer hint
        GUI.Label(new Rect(x + 10f, y + 124f, w - 20f, 22f),
            GUIContent.Temp("Clique esquerdo = Colar  •  R = Girar  •  Verde = livre  •  Vermelho = bloqueado"),
            _styleHint);
    }

    [HideFromIl2Cpp]
    private void DrawToast()
    {
        float w = 540f;
        float h = 30f;
        float x = (Screen.width - w) * 0.5f;
        float y = _mode == BuilderMode.Idle ? 18f : (_mode == BuilderMode.PastePreview ? 178f : 108f);

        GUI.Box(new Rect(x - 1f, y - 1f, w + 2f, h + 2f), GUIContent.none, _boxBorder);
        GUI.Box(new Rect(x, y, w, h), GUIContent.none, _boxHeader);
        GUI.Label(new Rect(x + 8f, y, w - 16f, h), GUIContent.Temp(_toastMessage), _styleTitle);
    }

    [HideFromIl2Cpp]
    private static string FormatCost(PasteEvaluation eval)
    {
        string s = string.Empty;
        if (eval.TotalCoins > 0) s += $"{eval.TotalCoins:N0} Ouro";
        if (eval.TotalBills > 0) s += (s.Length > 0 ? " + " : "") + $"{eval.TotalBills:N0} Diam.";
        if (eval.TotalMedals > 0) s += (s.Length > 0 ? " + " : "") + $"{eval.TotalMedals:N0} Med.";
        return s.Length > 0 ? s : "Grátis";
    }

    [HideFromIl2Cpp]
    private void EnsureStyles()
    {
        if (_stylesReady && _texBg != null) return;

        _texBg = MakeTex(new Color(0.08f, 0.10f, 0.14f, 0.92f));
        _texHeader = MakeTex(new Color(0.12f, 0.17f, 0.24f, 0.96f));
        _texBorder = MakeTex(new Color(0.28f, 0.42f, 0.56f, 0.90f));
        _texBtn = MakeTex(new Color(0.18f, 0.23f, 0.30f, 0.96f));
        _texBtnActive = MakeTex(new Color(0.20f, 0.50f, 0.36f, 0.98f));
        _texBtnConfirm = MakeTex(new Color(0.18f, 0.58f, 0.28f, 0.98f));

        _boxBg = MakeBoxStyle(_texBg);
        _boxHeader = MakeBoxStyle(_texHeader);
        _boxBorder = MakeBoxStyle(_texBorder);

        _styleTitle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        _styleTitle.normal.textColor = new Color(0.95f, 0.97f, 1.0f);

        _styleText = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            alignment = TextAnchor.MiddleLeft
        };
        _styleText.normal.textColor = new Color(0.86f, 0.91f, 0.96f);

        _styleGood = new GUIStyle(_styleText)
        {
            fontStyle = FontStyle.Bold
        };
        _styleGood.normal.textColor = new Color(0.45f, 0.94f, 0.56f);

        _styleBad = new GUIStyle(_styleText)
        {
            fontStyle = FontStyle.Bold
        };
        _styleBad.normal.textColor = new Color(1.0f, 0.48f, 0.44f);

        _styleHint = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            alignment = TextAnchor.MiddleCenter
        };
        _styleHint.normal.textColor = new Color(0.64f, 0.74f, 0.84f);

        _styleBtn = new GUIStyle(GUI.skin.button)
        {
            fontSize = 11,
            alignment = TextAnchor.MiddleCenter,
            padding = new RectOffset(4, 4, 2, 2)
        };
        _styleBtn.normal.background = _texBtn;
        _styleBtn.hover.background = _texHeader;
        _styleBtn.active.background = _texBtnActive;
        _styleBtn.normal.textColor = new Color(0.90f, 0.94f, 0.98f);
        _styleBtn.hover.textColor = Color.white;

        _styleBtnActive = new GUIStyle(_styleBtn)
        {
            fontStyle = FontStyle.Bold
        };
        _styleBtnActive.normal.background = _texBtnActive;
        _styleBtnActive.hover.background = _texBtnActive;
        _styleBtnActive.normal.textColor = Color.white;

        _styleBtnConfirm = new GUIStyle(_styleBtn)
        {
            fontStyle = FontStyle.Bold
        };
        _styleBtnConfirm.normal.background = _texBtnConfirm;
        _styleBtnConfirm.hover.background = _texBtnConfirm;
        _styleBtnConfirm.normal.textColor = Color.white;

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
