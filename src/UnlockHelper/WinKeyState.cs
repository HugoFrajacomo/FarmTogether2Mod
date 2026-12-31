#if STEAMDECK
using System;
using System.Runtime.InteropServices;

namespace UnlockHelper;

/// <summary>
/// Proton/Wine-safe wrapper for user32.dll GetAsyncKeyState used exclusively in the
/// dedicated Steam Deck build (-p:SteamDeckBuild=true).
/// Prevents unhandled DllNotFoundException/EntryPointNotFoundException if Wine/Proton
/// behaves unexpectedly, while keeping GamepadHelper (Milkstone.Input.Gamepad + XInput) active.
/// </summary>
internal static class WinKeyState
{
    private static bool _unavailable;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    internal static bool IsDown(int vKey)
    {
        if (_unavailable) return false;

        try
        {
            return (GetAsyncKeyState(vKey) & 0x8000) != 0;
        }
        catch (DllNotFoundException)
        {
            _unavailable = true;
            Plugin.Logger?.LogWarning("WinKeyState: user32.dll indisponível neste ambiente; atalhos de teclado Win32 desativados (controle permanece ativo).");
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            _unavailable = true;
            return false;
        }
        catch
        {
            return false;
        }
    }
}
#endif
