using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.Attributes;
using Milkstone.Input;
using UnityEngine;

namespace UnlockHelper;

public enum XboxBtn : uint
{
    None        = 0,
    A           = 1u << 0,
    B           = 1u << 1,
    X           = 1u << 2,
    Y           = 1u << 3,
    LB          = 1u << 4,
    RB          = 1u << 5,
    LT          = 1u << 6,
    RT          = 1u << 7,
    Back        = 1u << 8,
    Start       = 1u << 9,
    LS          = 1u << 10,
    RS          = 1u << 11,
    DPadUp      = 1u << 12,
    DPadDown    = 1u << 13,
    DPadLeft    = 1u << 14,
    DPadRight   = 1u << 15,
    LStickUp    = 1u << 16,
    LStickDown  = 1u << 17,
    LStickLeft  = 1u << 18,
    LStickRight = 1u << 19,
    RStickUp    = 1u << 20,
    RStickDown  = 1u << 21,
    RStickLeft  = 1u << 22,
    RStickRight = 1u << 23
}

/// <summary>
/// Centralized Xbox controller input reader, chord manager, vanilla-input conflict suppressor,
/// and native Farm Together 2 Xbox button sprite formatter.
/// Combines FT2's Milkstone.Input.Gamepad (Steam Input / SDL2 / Xbox) with Windows XInput fallback.
/// </summary>
public class GamepadHelper : MonoBehaviour
{
    private const ushort XINPUT_DPAD_UP        = 0x0001;
    private const ushort XINPUT_DPAD_DOWN      = 0x0002;
    private const ushort XINPUT_DPAD_LEFT      = 0x0004;
    private const ushort XINPUT_DPAD_RIGHT     = 0x0008;
    private const ushort XINPUT_START          = 0x0010;
    private const ushort XINPUT_BACK           = 0x0020;
    private const ushort XINPUT_LEFT_THUMB     = 0x0040;
    private const ushort XINPUT_RIGHT_THUMB    = 0x0080;
    private const ushort XINPUT_LEFT_SHOULDER  = 0x0100;
    private const ushort XINPUT_RIGHT_SHOULDER = 0x0200;
    private const ushort XINPUT_A              = 0x1000;
    private const ushort XINPUT_B              = 0x2000;
    private const ushort XINPUT_X              = 0x4000;
    private const ushort XINPUT_Y              = 0x8000;

    private const byte TriggerThresholdByte = 120;
    private const short StickThresholdShort = 15500;

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_GAMEPAD
    {
        public ushort wButtons;
        public byte bLeftTrigger;
        public byte bRightTrigger;
        public short sThumbLX;
        public short sThumbLY;
        public short sThumbRX;
        public short sThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_STATE
    {
        public uint dwPacketNumber;
        public XINPUT_GAMEPAD Gamepad;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState14(uint dwUserIndex, out XINPUT_STATE pState);

    [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState910(uint dwUserIndex, out XINPUT_STATE pState);

    private const float RepeatInitialDelay = 0.30f;
    private const float RepeatStepInterval = 0.11f;

    public GamepadHelper(IntPtr ptr) : base(ptr) { }

    internal static GamepadHelper Instance { get; private set; }

    private static uint _currMask;
    private static uint _prevMask;
    private static bool _isGamepad;
    private static float _suppressVanillaUntil;
    private static int _xinputMode; // 0 = auto, 1 = xinput1_4, 2 = xinput9_1_0, -1 = unavailable

    private static float _navUpNextTime;
    private static float _navDownNextTime;
    private static float _navLeftNextTime;
    private static float _navRightNextTime;
    private static float _rsLeftNextTime;
    private static float _rsRightNextTime;

    private static bool _navUpRepeatPulse;
    private static bool _navDownRepeatPulse;
    private static bool _navLeftRepeatPulse;
    private static bool _navRightRepeatPulse;
    private static bool _rsLeftRepeatPulse;
    private static bool _rsRightRepeatPulse;

    private static readonly Dictionary<XboxBtn, string> _cachedTmpSprites = new();

    /// <summary>
    /// True whenever the player is actively using a controller (synced live with GameInit.Instance.GamepadInput).
    /// </summary>
    internal static bool IsGamepad => _isGamepad;

    /// <summary>
    /// True while the universal Farm Mod Modifier (LS / L3) is held or during post-chord release grace window.
    /// </summary>
    internal static bool IsModifierHeld => (_currMask & (uint)XboxBtn.LS) != 0;

    internal static bool IsSuppressingVanillaInput =>
        IsModifierHeld || Time.unscaledTime < _suppressVanillaUntil;

    internal static bool NavUpRepeated => _navUpRepeatPulse;
    internal static bool NavDownRepeated => _navDownRepeatPulse;
    internal static bool NavLeftRepeated => _navLeftRepeatPulse;
    internal static bool NavRightRepeated => _navRightRepeatPulse;
    internal static bool RStickLeftRepeated => _rsLeftRepeatPulse;
    internal static bool RStickRightRepeated => _rsRightRepeatPulse;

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
        if (!Application.isFocused)
        {
            _prevMask = 0;
            _currMask = 0;
            ResetRepeats();
            return;
        }

        _prevMask = _currMask;
        _currMask = PollCombinedMask();

        bool gameReportsPad = false;
        bool hasGameInit = false;
        try
        {
            var gi = GameInit.Instance;
            if (gi != null)
            {
                hasGameInit = true;
                gameReportsPad = gi.GamepadInput;
            }
        }
        catch { }

        bool newIsGamepad = _currMask != 0 || (hasGameInit ? gameReportsPad : _isGamepad);
        if (_currMask != 0 && hasGameInit && !gameReportsPad)
        {
            try { GameInit.Instance.SetGamepadInput(true); } catch { }
        }

        if (newIsGamepad != _isGamepad)
        {
            _isGamepad = newIsGamepad;
            _cachedTmpSprites.Clear();
            BlueprintHudBridge.RequestHudRefresh();
        }

        float now = Time.unscaledTime;
        _navUpRepeatPulse = ComputeRepeat(IsHeld(XboxBtn.DPadUp) || IsHeld(XboxBtn.LStickUp), WasPressed(XboxBtn.DPadUp) || WasPressed(XboxBtn.LStickUp), now, ref _navUpNextTime);
        _navDownRepeatPulse = ComputeRepeat(IsHeld(XboxBtn.DPadDown) || IsHeld(XboxBtn.LStickDown), WasPressed(XboxBtn.DPadDown) || WasPressed(XboxBtn.LStickDown), now, ref _navDownNextTime);
        _navLeftRepeatPulse = ComputeRepeat(IsHeld(XboxBtn.DPadLeft) || IsHeld(XboxBtn.LStickLeft), WasPressed(XboxBtn.DPadLeft) || WasPressed(XboxBtn.LStickLeft), now, ref _navLeftNextTime);
        _navRightRepeatPulse = ComputeRepeat(IsHeld(XboxBtn.DPadRight) || IsHeld(XboxBtn.LStickRight), WasPressed(XboxBtn.DPadRight) || WasPressed(XboxBtn.LStickRight), now, ref _navRightNextTime);
        _rsLeftRepeatPulse = ComputeRepeat(IsHeld(XboxBtn.RStickLeft), WasPressed(XboxBtn.RStickLeft), now, ref _rsLeftNextTime);
        _rsRightRepeatPulse = ComputeRepeat(IsHeld(XboxBtn.RStickRight), WasPressed(XboxBtn.RStickRight), now, ref _rsRightNextTime);
    }

    [HideFromIl2Cpp]
    internal static bool IsHeld(XboxBtn btn)
    {
        return (_currMask & (uint)btn) != 0;
    }

    [HideFromIl2Cpp]
    internal static bool WasPressed(XboxBtn btn)
    {
        uint b = (uint)btn;
        return (_currMask & b) != 0 && (_prevMask & b) == 0;
    }

    /// <summary>
    /// Checks a single button press ONLY when the LS (L3) chord modifier is NOT held,
    /// and sets a brief vanilla input suppression grace window when consumed.
    /// </summary>
    [HideFromIl2Cpp]
    internal static bool ConsumeSinglePress(XboxBtn btn, float suppressSeconds = 0.22f)
    {
        if (IsModifierHeld) return false;
        if (!WasPressed(btn)) return false;

        SuppressVanillaFor(suppressSeconds);
        return true;
    }

    /// <summary>
    /// Checks if [Modifier + Key] was pressed this frame (e.g. Hold LS + Tap X),
    /// suppressing conflicting vanilla gamepad actions cleanly.
    /// </summary>
    [HideFromIl2Cpp]
    internal static bool ConsumeChordPress(XboxBtn modifier, XboxBtn key, float suppressSeconds = 0.26f)
    {
        if (!IsHeld(modifier)) return false;
        if (!WasPressed(key)) return false;

        SuppressVanillaFor(suppressSeconds);
        return true;
    }

    [HideFromIl2Cpp]
    internal static void SuppressVanillaFor(float seconds = 0.24f)
    {
        float target = Time.unscaledTime + seconds;
        if (target > _suppressVanillaUntil)
        {
            _suppressVanillaUntil = target;
        }
    }

    // -------------------------------------------------------------------------
    // Native Farm Together 2 Xbox TMP Button Sprites & IMGUI Rich-Text Badges
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns Farm Together 2's native TextMeshPro sprite tag for an Xbox controller button
    /// (e.g. &lt;sprite name="Gamepad_A"/&gt;).
    /// </summary>
    [HideFromIl2Cpp]
    internal static string GetTmpSprite(XboxBtn btn)
    {
        if (_cachedTmpSprites.TryGetValue(btn, out string cached))
        {
            return cached;
        }

        string tag = ResolveNativeXboxTmpSprite(btn);
        _cachedTmpSprites[btn] = tag;
        return tag;
    }

    [HideFromIl2Cpp]
    internal static string GetTmpChord(XboxBtn modifier, XboxBtn key)
    {
        return $"{GetTmpSprite(modifier)}+{GetTmpSprite(key)}";
    }

    /// <summary>
    /// Rich-text colored Xbox badge for Unity IMGUI surfaces (BlueprintLibraryUI & OverlayBehaviour)
    /// where TMP sprite assets are not used.
    /// </summary>
    [HideFromIl2Cpp]
    internal static string GetImguiBadge(XboxBtn btn)
    {
        return btn switch
        {
            XboxBtn.A         => "<color=#5CE65C><b>(A)</b></color>",
            XboxBtn.B         => "<color=#FF665C><b>(B)</b></color>",
            XboxBtn.X         => "<color=#5CC8FF><b>(X)</b></color>",
            XboxBtn.Y         => "<color=#FFE052><b>(Y)</b></color>",
            XboxBtn.LB        => "<color=#F5EFE0><b>[LB]</b></color>",
            XboxBtn.RB        => "<color=#F5EFE0><b>[RB]</b></color>",
            XboxBtn.LT        => "<color=#F5EFE0><b>[LT]</b></color>",
            XboxBtn.RT        => "<color=#F5EFE0><b>[RT]</b></color>",
            XboxBtn.LS        => "<color=#FFD580><b>[LS]</b></color>",
            XboxBtn.RS        => "<color=#FFD580><b>[RS]</b></color>",
            XboxBtn.Back      => "<color=#F5EFE0><b>[View]</b></color>",
            XboxBtn.Start     => "<color=#F5EFE0><b>[Menu]</b></color>",
            XboxBtn.DPadUp    => "<color=#F5EFE0><b>[↑]</b></color>",
            XboxBtn.DPadDown  => "<color=#F5EFE0><b>[↓]</b></color>",
            XboxBtn.DPadLeft  => "<color=#F5EFE0><b>[←]</b></color>",
            XboxBtn.DPadRight => "<color=#F5EFE0><b>[→]</b></color>",
            _                 => btn.ToString()
        };
    }

    [HideFromIl2Cpp]
    private static string ResolveNativeXboxTmpSprite(XboxBtn btn)
    {
        Buttons? milkBtn = btn switch
        {
            XboxBtn.A         => Buttons.A,
            XboxBtn.B         => Buttons.B,
            XboxBtn.X         => Buttons.X,
            XboxBtn.Y         => Buttons.Y,
            XboxBtn.LB        => Buttons.LeftShoulder,
            XboxBtn.RB        => Buttons.RightShoulder,
            XboxBtn.LT        => Buttons.LeftTrigger,
            XboxBtn.RT        => Buttons.RightTrigger,
            XboxBtn.Back      => Buttons.Back,
            XboxBtn.Start     => Buttons.Start,
            XboxBtn.LS        => Buttons.LeftStick,
            XboxBtn.RS        => Buttons.RightStick,
            XboxBtn.DPadUp    => Buttons.DPadUp,
            XboxBtn.DPadDown  => Buttons.DPadDown,
            XboxBtn.DPadLeft  => Buttons.DPadLeft,
            XboxBtn.DPadRight => Buttons.DPadRight,
            _                 => null
        };

        if (milkBtn.HasValue)
        {
            try
            {
                try { ControllerBindsText.RefreshIfNeeded(); } catch { }
                string nativeTag = ControllerBindsText.GetControllerButtonText((long)milkBtn.Value);
                if (!string.IsNullOrWhiteSpace(nativeTag) && nativeTag.Contains("<sprite"))
                {
                    // Normalize to Xbox ("Gamepad_") prefix even if a generic/PS profile was active
                    nativeTag = nativeTag
                        .Replace("PS5_Gamepad_", "Gamepad_")
                        .Replace("PS4_Gamepad_", "Gamepad_")
                        .Replace("PS4_", "Gamepad_")
                        .Replace("Switch_", "Gamepad_");
                    return nativeTag;
                }
            }
            catch { }
        }

        string fallbackSprite = btn switch
        {
            XboxBtn.A         => "Gamepad_A",
            XboxBtn.B         => "Gamepad_B",
            XboxBtn.X         => "Gamepad_X",
            XboxBtn.Y         => "Gamepad_Y",
            XboxBtn.LB        => "Gamepad_LeftShoulder",
            XboxBtn.RB        => "Gamepad_RightShoulder",
            XboxBtn.LT        => "Gamepad_LT",
            XboxBtn.RT        => "Gamepad_RT",
            XboxBtn.Back      => "Gamepad_Back",
            XboxBtn.Start     => "Gamepad_Start",
            XboxBtn.LS        => "Gamepad_LeftStick",
            XboxBtn.RS        => "Gamepad_RightStick",
            XboxBtn.DPadUp    => "Gamepad_DPadUp",
            XboxBtn.DPadDown  => "Gamepad_DPadDown",
            XboxBtn.DPadLeft  => "Gamepad_DPadLeft",
            XboxBtn.DPadRight => "Gamepad_DPadRight",
            _                 => "Gamepad_A"
        };

        return $"<sprite name=\"{fallbackSprite}\"/>";
    }

    // -------------------------------------------------------------------------
    // Combined Milkstone Gamepad + Windows XInput Polling
    // -------------------------------------------------------------------------

    [HideFromIl2Cpp]
    private static uint PollCombinedMask()
    {
        uint mask = 0;

        // 1. Poll Farm Together 2's built-in Milkstone.Input.Gamepad (supports Xbox, Steam Input, SDL2, Bluetooth)
        try
        {
            if (Gamepad.AnyButtonStatus(Buttons.A)) mask |= (uint)XboxBtn.A;
            if (Gamepad.AnyButtonStatus(Buttons.B)) mask |= (uint)XboxBtn.B;
            if (Gamepad.AnyButtonStatus(Buttons.X)) mask |= (uint)XboxBtn.X;
            if (Gamepad.AnyButtonStatus(Buttons.Y)) mask |= (uint)XboxBtn.Y;
            if (Gamepad.AnyButtonStatus(Buttons.LeftShoulder)) mask |= (uint)XboxBtn.LB;
            if (Gamepad.AnyButtonStatus(Buttons.RightShoulder)) mask |= (uint)XboxBtn.RB;
            if (Gamepad.AnyButtonStatus(Buttons.LeftTrigger)) mask |= (uint)XboxBtn.LT;
            if (Gamepad.AnyButtonStatus(Buttons.RightTrigger)) mask |= (uint)XboxBtn.RT;
            if (Gamepad.AnyButtonStatus(Buttons.Back)) mask |= (uint)XboxBtn.Back;
            if (Gamepad.AnyButtonStatus(Buttons.Start)) mask |= (uint)XboxBtn.Start;
            if (Gamepad.AnyButtonStatus(Buttons.LeftStick)) mask |= (uint)XboxBtn.LS;
            if (Gamepad.AnyButtonStatus(Buttons.RightStick)) mask |= (uint)XboxBtn.RS;
            if (Gamepad.AnyButtonStatus(Buttons.DPadUp)) mask |= (uint)XboxBtn.DPadUp;
            if (Gamepad.AnyButtonStatus(Buttons.DPadDown)) mask |= (uint)XboxBtn.DPadDown;
            if (Gamepad.AnyButtonStatus(Buttons.DPadLeft)) mask |= (uint)XboxBtn.DPadLeft;
            if (Gamepad.AnyButtonStatus(Buttons.DPadRight)) mask |= (uint)XboxBtn.DPadRight;

            if (Gamepad.AnyButtonStatus(Buttons.LeftThumbstickUp)) mask |= (uint)XboxBtn.LStickUp;
            if (Gamepad.AnyButtonStatus(Buttons.LeftThumbstickDown)) mask |= (uint)XboxBtn.LStickDown;
            if (Gamepad.AnyButtonStatus(Buttons.LeftThumbstickLeft)) mask |= (uint)XboxBtn.LStickLeft;
            if (Gamepad.AnyButtonStatus(Buttons.LeftThumbstickRight)) mask |= (uint)XboxBtn.LStickRight;

            if (Gamepad.AnyButtonStatus(Buttons.RightThumbstickUp)) mask |= (uint)XboxBtn.RStickUp;
            if (Gamepad.AnyButtonStatus(Buttons.RightThumbstickDown)) mask |= (uint)XboxBtn.RStickDown;
            if (Gamepad.AnyButtonStatus(Buttons.RightThumbstickLeft)) mask |= (uint)XboxBtn.RStickLeft;
            if (Gamepad.AnyButtonStatus(Buttons.RightThumbstickRight)) mask |= (uint)XboxBtn.RStickRight;
        }
        catch { }

        // 2. Poll direct Windows XInput as reliable hardware backup
        if (_xinputMode >= 0)
        {
            for (uint i = 0; i < 4; i++)
            {
                if (!TryXInputGetState(i, out var state)) continue;

                ushort b = state.Gamepad.wButtons;
                if ((b & XINPUT_A) != 0) mask |= (uint)XboxBtn.A;
                if ((b & XINPUT_B) != 0) mask |= (uint)XboxBtn.B;
                if ((b & XINPUT_X) != 0) mask |= (uint)XboxBtn.X;
                if ((b & XINPUT_Y) != 0) mask |= (uint)XboxBtn.Y;
                if ((b & XINPUT_LEFT_SHOULDER) != 0) mask |= (uint)XboxBtn.LB;
                if ((b & XINPUT_RIGHT_SHOULDER) != 0) mask |= (uint)XboxBtn.RB;
                if ((b & XINPUT_BACK) != 0) mask |= (uint)XboxBtn.Back;
                if ((b & XINPUT_START) != 0) mask |= (uint)XboxBtn.Start;
                if ((b & XINPUT_LEFT_THUMB) != 0) mask |= (uint)XboxBtn.LS;
                if ((b & XINPUT_RIGHT_THUMB) != 0) mask |= (uint)XboxBtn.RS;
                if ((b & XINPUT_DPAD_UP) != 0) mask |= (uint)XboxBtn.DPadUp;
                if ((b & XINPUT_DPAD_DOWN) != 0) mask |= (uint)XboxBtn.DPadDown;
                if ((b & XINPUT_DPAD_LEFT) != 0) mask |= (uint)XboxBtn.DPadLeft;
                if ((b & XINPUT_DPAD_RIGHT) != 0) mask |= (uint)XboxBtn.DPadRight;

                if (state.Gamepad.bLeftTrigger >= TriggerThresholdByte) mask |= (uint)XboxBtn.LT;
                if (state.Gamepad.bRightTrigger >= TriggerThresholdByte) mask |= (uint)XboxBtn.RT;

                if (state.Gamepad.sThumbLY > StickThresholdShort) mask |= (uint)XboxBtn.LStickUp;
                if (state.Gamepad.sThumbLY < -StickThresholdShort) mask |= (uint)XboxBtn.LStickDown;
                if (state.Gamepad.sThumbLX < -StickThresholdShort) mask |= (uint)XboxBtn.LStickLeft;
                if (state.Gamepad.sThumbLX > StickThresholdShort) mask |= (uint)XboxBtn.LStickRight;

                if (state.Gamepad.sThumbRY > StickThresholdShort) mask |= (uint)XboxBtn.RStickUp;
                if (state.Gamepad.sThumbRY < -StickThresholdShort) mask |= (uint)XboxBtn.RStickDown;
                if (state.Gamepad.sThumbRX < -StickThresholdShort) mask |= (uint)XboxBtn.RStickLeft;
                if (state.Gamepad.sThumbRX > StickThresholdShort) mask |= (uint)XboxBtn.RStickRight;
            }
        }

        return mask;
    }

    [HideFromIl2Cpp]
    private static bool TryXInputGetState(uint index, out XINPUT_STATE state)
    {
        state = default;
        if (_xinputMode == -1) return false;

        if (_xinputMode == 0 || _xinputMode == 1)
        {
            try
            {
                uint res = XInputGetState14(index, out state);
                _xinputMode = 1;
                return res == 0;
            }
            catch (DllNotFoundException)
            {
                _xinputMode = 2;
            }
            catch
            {
                _xinputMode = -1;
                return false;
            }
        }

        if (_xinputMode == 2)
        {
            try
            {
                uint res = XInputGetState910(index, out state);
                return res == 0;
            }
            catch
            {
                _xinputMode = -1;
                return false;
            }
        }

        return false;
    }

    [HideFromIl2Cpp]
    private static bool ComputeRepeat(bool held, bool justPressed, float now, ref float nextTime)
    {
        if (!held)
        {
            nextTime = 0f;
            return false;
        }

        if (justPressed)
        {
            nextTime = now + RepeatInitialDelay;
            return true;
        }

        if (nextTime > 0f && now >= nextTime)
        {
            nextTime = now + RepeatStepInterval;
            return true;
        }

        return false;
    }

    [HideFromIl2Cpp]
    private static void ResetRepeats()
    {
        _navUpNextTime = _navDownNextTime = _navLeftNextTime = _navRightNextTime = 0f;
        _rsLeftNextTime = _rsRightNextTime = 0f;
        _navUpRepeatPulse = _navDownRepeatPulse = _navLeftRepeatPulse = _navRightRepeatPulse = false;
        _rsLeftRepeatPulse = _rsRightRepeatPulse = false;
    }
}
