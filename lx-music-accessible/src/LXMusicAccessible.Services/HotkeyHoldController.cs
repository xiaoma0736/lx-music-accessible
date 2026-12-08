using System.Runtime.InteropServices;
using LXMusicAccessible.Models;

namespace LXMusicAccessible.Services;

/// <summary>
/// Reads the physical state of a key combination. A global hotkey arrives as a single WM_HOTKEY and a
/// local one as WM_KEYDOWN, and neither message has a matching key-up notification, so "is the user
/// still holding this" can only be answered by asking the keyboard itself.
/// </summary>
public interface IHotkeyPhysicalKeys
{
    bool IsKeyDown(PlatformKey key);

    bool AreModifiersDown(PlatformModifiers modifiers);
}

public sealed class Win32HotkeyPhysicalKeys : IHotkeyPhysicalKeys
{
    private const short DownMask = unchecked((short)0x8000);
    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;
    private const int VkLeftWin = 0x5B;
    private const int VkRightWin = 0x5C;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    public bool IsKeyDown(PlatformKey key)
    {
        var virtualKey = KeyboardKeys.ToVirtualKey(key);
        return virtualKey != 0 && IsDown((int)virtualKey);
    }

    public bool AreModifiersDown(PlatformModifiers modifiers)
    {
        if ((modifiers & PlatformModifiers.Control) != 0 && !IsDown(VkControl)) return false;
        if ((modifiers & PlatformModifiers.Alt) != 0 && !IsDown(VkMenu)) return false;
        if ((modifiers & PlatformModifiers.Shift) != 0 && !IsDown(VkShift)) return false;
        if ((modifiers & PlatformModifiers.Windows) != 0 && !IsDown(VkLeftWin) && !IsDown(VkRightWin)) return false;
        return true;
    }

    private static bool IsDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & DownMask) != 0;
}

/// <summary>Why a hold ended, so the caller knows whether a final announcement is owed.</summary>
public readonly record struct HotkeyHoldEnd(string ActionId, bool Repeated);

/// <summary>
/// Turns a single key press into a hold: it fires once immediately, then repeats a continuous action on
/// a fixed cadence while the key is physically down, and stops the moment the key or one of its
/// modifiers is released.
///
/// Two defects made holding a hotkey do nothing before this existed. Global bindings were registered
/// with MOD_NOREPEAT, which tells Windows to send exactly one WM_HOTKEY per physical press, so holding
/// Ctrl+Alt+Up moved the volume one step and stopped. Local bindings did receive the OS typematic
/// stream, but that stream is a second, uncontrolled repeat source: it fires toggle actions such as
/// play/pause and next-track repeatedly while the key is down, and it stops working entirely for users
/// who turned key repeat off or slowed it down in the accessibility settings this application targets.
///
/// The controller therefore owns repetition for both routes. The OS stream is treated as evidence of a
/// held key, never as a trigger, and the physical keyboard is the only release oracle because neither
/// WM_HOTKEY nor the Forms key messages report a key-up.
/// </summary>
public sealed class HotkeyHoldController
{
    /// <summary>Delay before the first repeat, matching the feel of the Windows typematic delay.</summary>
    public const long InitialDelayMilliseconds = 400;

    /// <summary>Cadence of the repeats. 5% volume per tick crosses the full range in about 1.2 seconds.</summary>
    public const long RepeatIntervalMilliseconds = 60;

    /// <summary>
    /// How long a press may stay held before the controller polls for release. Short enough that a
    /// released key is noticed promptly, long enough that polling never becomes a busy loop.
    /// </summary>
    public const long PollIntervalMilliseconds = 30;

    private readonly IHotkeyPhysicalKeys _keys;
    private readonly Func<bool, bool> _canContinue;

    private bool _holding;
    private bool _repeated;
    private bool _isGlobal;
    private string _actionId = string.Empty;
    private PlatformKey _key;
    private PlatformModifiers _modifiers;
    private long _nextRepeatAt;

    /// <param name="keys">Physical keyboard state, used as the only release oracle.</param>
    /// <param name="canContinue">
    /// Called with the route of the active hold. Returning false ends the hold: focus moving into a
    /// writable text box, the application losing the foreground on a local binding, or a settings
    /// change all have to stop a repeat that the user can no longer see or cancel.
    /// </param>
    public HotkeyHoldController(IHotkeyPhysicalKeys keys, Func<bool, bool> canContinue)
    {
        _keys = keys;
        _canContinue = canContinue;
    }

    public bool IsHolding => _holding;

    public string HeldActionId => _holding ? _actionId : string.Empty;

    /// <summary>
    /// True for the continuous-adjust actions. Every other action has to run exactly once per physical
    /// press: repeating play/pause would flicker the transport and repeating next-track would skip the
    /// queue.
    /// </summary>
    public static bool IsRepeatable(string actionId) => actionId switch
    {
        HotkeyActions.VolumeUp => true,
        HotkeyActions.VolumeDown => true,
        HotkeyActions.Rewind => true,
        HotkeyActions.Forward => true,
        HotkeyActions.LyricDelay => true,
        HotkeyActions.LyricAdvance => true,
        _ => false
    };

    /// <summary>
    /// Records a press and reports whether the caller must run the action now.
    /// </summary>
    /// <param name="isRepeatMessage">
    /// Whether the source already knows this message is an OS typematic repeat. WM_HOTKEY from a
    /// MOD_NOREPEAT registration never is, and WM_KEYDOWN carries the previous-key-state bit in
    /// lParam, so both can answer exactly. Pass null when the source cannot tell and the controller
    /// falls back to the physical keyboard.
    /// </param>
    /// <param name="ended">
    /// A hold that this press interrupted. Pressing a second binding abandons the first, and the
    /// caller still owes that hold its final announcement and its deferred settings write, so the
    /// abandoned hold is reported here rather than dropped.
    /// </param>
    public bool Press(
        string actionId,
        PlatformKey key,
        PlatformModifiers modifiers,
        bool isGlobal,
        bool? isRepeatMessage,
        long nowMilliseconds,
        out HotkeyHoldEnd ended)
    {
        ended = default;

        // A message Windows itself marked as an auto-repeat is never a new press, so it can never be
        // a trigger. Suppressing it unconditionally closes three holes at once: it cannot restart the
        // hold it belongs to, it cannot abandon a hold that a different binding currently owns, and
        // it cannot start a fresh hold after the previous one ended while the key was still down --
        // focus moving out and back, for instance, would otherwise resume the OS stream and fire a
        // toggle action such as play/pause again and again.
        if (isRepeatMessage == true) return false;

        if (_holding)
        {
            var sameBinding = string.Equals(_actionId, actionId, StringComparison.Ordinal)
                && _key == key
                && _modifiers == modifiers;
            if (sameBinding)
            {
                // The source could not tell, so the physical keyboard decides: still held means this
                // is another OS repeat, and a released key means the user pressed it again.
                if (StillHeld()) return false;
            }
            EndHold(out ended);
        }

        _holding = true;
        _repeated = false;
        _isGlobal = isGlobal;
        _actionId = actionId;
        _key = key;
        _modifiers = modifiers;
        _nextRepeatAt = nowMilliseconds + InitialDelayMilliseconds;
        return true;
    }

    /// <summary>
    /// Advances the hold. Returns the action to repeat, or null when nothing is due; a released key,
    /// a released modifier or a caller that no longer allows the hold ends it and reports that through
    /// <paramref name="ended"/>.
    /// </summary>
    public string? Poll(long nowMilliseconds, out HotkeyHoldEnd ended)
    {
        ended = default;
        if (!_holding) return null;

        if (!StillHeld() || !_canContinue(_isGlobal))
        {
            EndHold(out ended);
            return null;
        }

        // A non-repeatable action keeps a hold only so the OS typematic stream stays suppressed; the
        // controller never fires it again.
        if (!IsRepeatable(_actionId) || nowMilliseconds < _nextRepeatAt) return null;

        _nextRepeatAt = nowMilliseconds + RepeatIntervalMilliseconds;
        _repeated = true;
        return _actionId;
    }

    /// <summary>Ends the hold without repeating, for shutdown, rebinding and focus changes.</summary>
    public void Stop(out HotkeyHoldEnd ended)
    {
        ended = default;
        if (_holding) EndHold(out ended);
    }

    private bool StillHeld() => _keys.IsKeyDown(_key) && _keys.AreModifiersDown(_modifiers);

    private void EndHold(out HotkeyHoldEnd ended)
    {
        ended = new HotkeyHoldEnd(_actionId, _repeated);
        _holding = false;
        _repeated = false;
    }
}

/// <summary>
/// Monotonic milliseconds. <see cref="Environment.TickCount"/> is a 32-bit counter that wraps after
/// 49 days, and a hold compares timestamps, so a wrap would freeze or burst a repeat. The stopwatch
/// frequency is fixed and never wraps in practice.
/// </summary>
public static class HotkeyClock
{
    public static long NowMilliseconds =>
        System.Diagnostics.Stopwatch.GetTimestamp() * 1000L / System.Diagnostics.Stopwatch.Frequency;
}
