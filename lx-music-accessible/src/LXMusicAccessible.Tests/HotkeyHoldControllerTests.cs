using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using LXMusicAccessible.App;
using LXMusicAccessible.Models;
using LXMusicAccessible.Services;
using Xunit;

namespace LXMusicAccessible.Tests;

/// <summary>
/// Holding a shortcut did nothing. Two separate defects caused it: global bindings were registered
/// with MOD_NOREPEAT, so Windows sent exactly one WM_HOTKEY per physical press and Ctrl+Alt+Up moved
/// the volume a single step; and local bindings relied on the OS typematic stream, which repeats
/// toggle actions such as play/pause while the key is down and stops working entirely for users who
/// disabled or slowed key repeat in the accessibility settings this application targets.
///
/// These tests pin the controller that now owns repetition: a press fires once, a held key repeats
/// only the continuous actions, a released key or modifier stops at once, and the OS repeat stream
/// can no longer double the controller's own cadence.
/// </summary>
public sealed class HotkeyHoldControllerTests
{
    private const long Start = 1_000_000;

    [Fact]
    public void Press_fires_once_immediately_and_waits_for_the_initial_delay()
    {
        var keys = new FakeKeys();
        var controller = Create(keys);

        Assert.True(controller.Press(HotkeyActions.VolumeUp, PlatformKey.Up, PlatformModifiers.Control, true, false, Start, out _));
        Assert.True(controller.IsHolding);

        // Nothing is due before the initial delay elapses.
        Assert.Null(controller.Poll(Start + HotkeyHoldController.InitialDelayMilliseconds - 1, out _));
    }

    [Fact]
    public void Held_key_repeats_on_a_fixed_cadence_while_it_stays_down()
    {
        var keys = new FakeKeys { Down = { PlatformKey.Up } };
        keys.Modifiers.Add(PlatformModifiers.Control);
        var controller = Create(keys);
        controller.Press(HotkeyActions.VolumeUp, PlatformKey.Up, PlatformModifiers.Control, true, false, Start, out _);

        var first = Start + HotkeyHoldController.InitialDelayMilliseconds;
        Assert.Equal(HotkeyActions.VolumeUp, controller.Poll(first, out _));

        // A tick that arrives early must not produce an extra step, or the cadence is not fixed.
        Assert.Null(controller.Poll(first + HotkeyHoldController.RepeatIntervalMilliseconds - 1, out _));
        Assert.Equal(
            HotkeyActions.VolumeUp,
            controller.Poll(first + HotkeyHoldController.RepeatIntervalMilliseconds, out _));
    }

    [Fact]
    public void Releasing_the_key_stops_the_hold_at_the_next_poll()
    {
        var keys = new FakeKeys { Down = { PlatformKey.Up } };
        keys.Modifiers.Add(PlatformModifiers.Control);
        var controller = Create(keys);
        controller.Press(HotkeyActions.VolumeUp, PlatformKey.Up, PlatformModifiers.Control, true, false, Start, out _);

        keys.Down.Clear();

        Assert.Null(controller.Poll(Start + HotkeyHoldController.InitialDelayMilliseconds, out var ended));
        Assert.Equal(HotkeyActions.VolumeUp, ended.ActionId);
        Assert.False(controller.IsHolding);
        // A released key reports no repeats once the hold is over, so the caller owes no final sentence.
        Assert.Null(controller.Poll(Start + HotkeyHoldController.InitialDelayMilliseconds * 2, out var later));
        Assert.Null(later.ActionId);
    }

    [Fact]
    public void Releasing_a_modifier_also_ends_the_hold()
    {
        var keys = new FakeKeys { Down = { PlatformKey.Up } };
        keys.Modifiers.Add(PlatformModifiers.Control);
        var controller = Create(keys);
        controller.Press(HotkeyActions.VolumeUp, PlatformKey.Up, PlatformModifiers.Control, true, false, Start, out _);

        // The key is still down but the combination is no longer the one that was pressed.
        keys.Modifiers.Clear();

        Assert.Null(controller.Poll(Start + HotkeyHoldController.InitialDelayMilliseconds, out var ended));
        Assert.Equal(HotkeyActions.VolumeUp, ended.ActionId);
        Assert.False(controller.IsHolding);
    }

    [Fact]
    public void A_hold_that_repeated_reports_it_so_the_final_value_is_announced_once()
    {
        var keys = new FakeKeys { Down = { PlatformKey.Up } };
        keys.Modifiers.Add(PlatformModifiers.Control);
        var controller = Create(keys);
        controller.Press(HotkeyActions.VolumeUp, PlatformKey.Up, PlatformModifiers.Control, true, false, Start, out _);
        controller.Poll(Start + HotkeyHoldController.InitialDelayMilliseconds, out _);

        keys.Down.Clear();
        controller.Poll(Start + HotkeyHoldController.InitialDelayMilliseconds + 1, out var ended);

        Assert.Equal(HotkeyActions.VolumeUp, ended.ActionId);
        Assert.True(ended.Repeated);
    }

    [Theory]
    [InlineData(HotkeyActions.VolumeUp)]
    [InlineData(HotkeyActions.VolumeDown)]
    [InlineData(HotkeyActions.Rewind)]
    [InlineData(HotkeyActions.Forward)]
    [InlineData(HotkeyActions.LyricDelay)]
    [InlineData(HotkeyActions.LyricAdvance)]
    public void Continuous_actions_are_the_only_ones_that_repeat(string actionId) =>
        Assert.True(HotkeyHoldController.IsRepeatable(actionId));

    [Theory]
    [InlineData(HotkeyActions.PlayPause)]
    [InlineData(HotkeyActions.Stop)]
    [InlineData(HotkeyActions.Previous)]
    [InlineData(HotkeyActions.Next)]
    [InlineData(HotkeyActions.TogglePlayMode)]
    [InlineData(HotkeyActions.Download)]
    [InlineData(HotkeyActions.ToggleWindow)]
    [InlineData(HotkeyActions.SwitchNextOutputDevice)]
    [InlineData(HotkeyActions.SwitchPreviousOutputDevice)]
    [InlineData(HotkeyActions.ToggleVoiceAnnouncement)]
    [InlineData(HotkeyActions.ToggleLyricAnnouncement)]
    public void Toggle_actions_never_repeat_while_the_key_is_held(string actionId)
    {
        Assert.False(HotkeyHoldController.IsRepeatable(actionId));

        var keys = new FakeKeys { Down = { PlatformKey.F5 } };
        var controller = Create(keys);
        controller.Press(actionId, PlatformKey.F5, PlatformModifiers.None, false, false, Start, out _);

        // A held toggle keeps a hold only so the OS typematic stream stays suppressed; the controller
        // itself never runs the action again, however long the key stays down.
        for (var tick = 0; tick < 20; tick++)
        {
            Assert.Null(controller.Poll(
                Start + HotkeyHoldController.InitialDelayMilliseconds + tick * HotkeyHoldController.RepeatIntervalMilliseconds,
                out _));
        }
    }

    [Fact]
    public void Typematic_repeat_messages_do_not_restart_the_hold_or_double_a_step()
    {
        var keys = new FakeKeys { Down = { PlatformKey.F9 } };
        var controller = Create(keys);
        Assert.True(controller.Press(HotkeyActions.VolumeDown, PlatformKey.F9, PlatformModifiers.None, false, false, Start, out _));

        // Windows re-sends WM_KEYDOWN with the previous-key-state bit set while the key is down.
        for (var tick = 0; tick < 10; tick++)
        {
            Assert.False(controller.Press(
                HotkeyActions.VolumeDown,
                PlatformKey.F9,
                PlatformModifiers.None,
                false,
                isRepeatMessage: true,
                Start + tick * 30, out _));
        }

        // The delay was never restarted, so the first repeat still lands on the original schedule.
        Assert.Equal(
            HotkeyActions.VolumeDown,
            controller.Poll(Start + HotkeyHoldController.InitialDelayMilliseconds, out _));
    }

    [Fact]
    public void A_source_that_cannot_report_repeats_falls_back_to_the_physical_keyboard()
    {
        var keys = new FakeKeys { Down = { PlatformKey.F9 } };
        var controller = Create(keys);
        Assert.True(controller.Press(HotkeyActions.VolumeDown, PlatformKey.F9, PlatformModifiers.None, false, null, Start, out _));

        // A child window hands over a KeyEventArgs, which has no previous-key-state bit. While the key
        // is physically down the message is a repeat; once it is seen released the next one is a press.
        Assert.False(controller.Press(HotkeyActions.VolumeDown, PlatformKey.F9, PlatformModifiers.None, false, null, Start + 10, out _));

        keys.Down.Clear();
        Assert.True(controller.Press(HotkeyActions.VolumeDown, PlatformKey.F9, PlatformModifiers.None, false, null, Start + 20, out _));
    }

    [Fact]
    public void Pressing_a_second_binding_ends_the_first_hold_without_repeating_it()
    {
        var keys = new FakeKeys { Down = { PlatformKey.Up, PlatformKey.Down } };
        keys.Modifiers.Add(PlatformModifiers.Control);
        var controller = Create(keys);
        controller.Press(HotkeyActions.VolumeUp, PlatformKey.Up, PlatformModifiers.Control, true, false, Start, out _);

        Assert.True(controller.Press(
            HotkeyActions.VolumeDown,
            PlatformKey.Down,
            PlatformModifiers.Control,
            true,
            false,
            Start + 10, out var abandoned));
        Assert.Equal(HotkeyActions.VolumeDown, controller.HeldActionId);

        // The first binding was abandoned, so the next poll may only ever repeat the second one.
        Assert.Equal(
            HotkeyActions.VolumeDown,
            controller.Poll(Start + 10 + HotkeyHoldController.InitialDelayMilliseconds, out _));
    }

    [Fact]
    public void An_interrupted_hold_is_reported_so_its_final_value_is_not_lost()
    {
        // Pressing a second binding abandons the first one. The caller still owes that hold a final
        // announcement and a deferred settings write, so dropping it silently would leave the volume
        // on screen out of step with the value that was persisted.
        var keys = new FakeKeys { Down = { PlatformKey.Up, PlatformKey.Down } };
        keys.Modifiers.Add(PlatformModifiers.Control);
        var controller = Create(keys);
        controller.Press(HotkeyActions.VolumeUp, PlatformKey.Up, PlatformModifiers.Control, true, false, Start, out _);

        // Let it repeat once, so the abandoned hold has a final value worth reporting.
        controller.Poll(Start + HotkeyHoldController.InitialDelayMilliseconds, out _);

        Assert.True(controller.Press(
            HotkeyActions.VolumeDown,
            PlatformKey.Down,
            PlatformModifiers.Control,
            true,
            false,
            Start + HotkeyHoldController.InitialDelayMilliseconds + 10, out var abandoned));

        Assert.Equal(HotkeyActions.VolumeUp, abandoned.ActionId);
        Assert.True(abandoned.Repeated);
    }

    [Fact]
    public void A_repeat_message_reports_no_interrupted_hold()
    {
        // A suppressed OS repeat must stay inert: it neither runs the action nor settle a hold.
        var keys = new FakeKeys { Down = { PlatformKey.F9 } };
        var controller = Create(keys);
        controller.Press(HotkeyActions.VolumeDown, PlatformKey.F9, PlatformModifiers.None, false, false, Start, out _);

        Assert.False(controller.Press(
            HotkeyActions.VolumeDown,
            PlatformKey.F9,
            PlatformModifiers.None,
            false,
            isRepeatMessage: true,
            Start + 10, out var abandoned));

        Assert.Null(abandoned.ActionId);
        Assert.Equal(HotkeyActions.VolumeDown, controller.HeldActionId);
    }

    [Fact]
    public void A_repeat_message_never_starts_a_hold_after_one_already_ended()
    {
        // A hold can end while the key is still physically down: focus left the binding and came
        // back, or the poll stopped it. The OS typematic stream then resumes, and treating those
        // repeats as presses would fire a toggle action such as play/pause again and again.
        var keys = new FakeKeys { Down = { PlatformKey.F5 } };
        var controller = Create(keys);
        controller.Press(HotkeyActions.PlayPause, PlatformKey.F5, PlatformModifiers.None, false, false, Start, out _);
        controller.Stop(out _);

        Assert.False(controller.Press(
            HotkeyActions.PlayPause,
            PlatformKey.F5,
            PlatformModifiers.None,
            false,
            isRepeatMessage: true,
            Start + 10, out _));
        Assert.False(controller.IsHolding);
    }

    [Fact]
    public void A_repeat_from_a_second_key_does_not_abandon_the_hold_that_owns_the_controller()
    {
        // Two keys held at once: the OS repeats both, and the repeat of the second must not throw
        // away the hold that is currently repeating.
        var keys = new FakeKeys { Down = { PlatformKey.Up, PlatformKey.Down } };
        keys.Modifiers.Add(PlatformModifiers.Control);
        var controller = Create(keys);
        controller.Press(HotkeyActions.VolumeUp, PlatformKey.Up, PlatformModifiers.Control, true, false, Start, out _);

        Assert.False(controller.Press(
            HotkeyActions.VolumeDown,
            PlatformKey.Down,
            PlatformModifiers.Control,
            true,
            isRepeatMessage: true,
            Start + 10, out var abandoned));

        Assert.Null(abandoned.ActionId);
        Assert.Equal(HotkeyActions.VolumeUp, controller.HeldActionId);
        Assert.Equal(
            HotkeyActions.VolumeUp,
            controller.Poll(Start + HotkeyHoldController.InitialDelayMilliseconds, out _));
    }

    [Fact]
    public void Losing_the_focus_that_owns_the_binding_ends_the_hold()
    {
        var keys = new FakeKeys { Down = { PlatformKey.F9 } };
        var allowed = true;
        var controller = new HotkeyHoldController(keys, _ => allowed);
        controller.Press(HotkeyActions.VolumeDown, PlatformKey.F9, PlatformModifiers.None, false, false, Start, out _);

        // A writable text box took the keyboard, or a local binding lost the foreground.
        allowed = false;

        Assert.Null(controller.Poll(Start + HotkeyHoldController.InitialDelayMilliseconds, out var ended));
        Assert.Equal(HotkeyActions.VolumeDown, ended.ActionId);
        Assert.False(controller.IsHolding);
    }

    [Fact]
    public void Stop_ends_a_hold_without_repeating_it()
    {
        var keys = new FakeKeys { Down = { PlatformKey.Up } };
        keys.Modifiers.Add(PlatformModifiers.Control);
        var controller = Create(keys);
        controller.Press(HotkeyActions.VolumeUp, PlatformKey.Up, PlatformModifiers.Control, true, false, Start, out _);

        controller.Stop(out var ended);

        Assert.Equal(HotkeyActions.VolumeUp, ended.ActionId);
        Assert.False(ended.Repeated);
        Assert.False(controller.IsHolding);
    }

    [Fact]
    public void Polling_without_a_hold_is_inert()
    {
        var controller = Create(new FakeKeys());

        Assert.Null(controller.Poll(Start, out var ended));
        Assert.Null(ended.ActionId);
        Assert.False(controller.IsHolding);
    }

    [Fact]
    public void Global_bindings_keep_mod_norepeat_so_the_os_stream_cannot_double_a_step()
    {
        // The registration flag is what makes a WM_HOTKEY an authoritative press. Dropping it would let
        // the OS typematic stream run alongside the controller's own cadence.
        var field = typeof(Win32GlobalHotkeyAdapter)
            .GetField("ModNoRepeat", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(field);
        Assert.Equal(0x4000u, field!.GetRawConstantValue());
    }

    [Fact]
    public void Typematic_repeat_is_read_from_the_previous_key_state_bit()
    {
        var method = typeof(WinFormsShell).GetMethod(
            "IsTypematicRepeat",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        // A fresh WM_KEYDOWN has the previous-key-state bit clear; Windows sets it on every repeat.
        Assert.False(Invoke(message: 0x0100, lParam: 0));
        Assert.True(Invoke(message: 0x0100, lParam: 1L << 30));
        Assert.True(Invoke(message: 0x0104, lParam: 1L << 30));
        // A message that is not a key-down carries no such meaning and must never be read as a repeat.
        Assert.False(Invoke(message: 0x0101, lParam: 1L << 30));

        bool Invoke(int message, long lParam)
        {
            var msg = Message.Create(IntPtr.Zero, message, IntPtr.Zero, (IntPtr)lParam);
            return (bool)method!.Invoke(null, new object[] { msg })!;
        }
    }

    [Fact]
    public void Adjusting_the_lyric_offset_can_stay_silent_for_a_repeat_step()
    {
        // A held shortcut steps the offset every 60 ms; announcing each step would queue a sentence per
        // step, so the caller asks for a silent step and speaks the final value once.
        var method = typeof(LyricsWorkflow).GetMethod(nameof(LyricsWorkflow.AdjustOffset));
        Assert.NotNull(method);
        var announce = method!.GetParameters().Single(parameter => parameter.Name == "announce");
        Assert.True(announce.HasDefaultValue);
        Assert.Equal(true, announce.DefaultValue);
    }

    private static HotkeyHoldController Create(FakeKeys keys) => new(keys, _ => true);

    private sealed class FakeKeys : IHotkeyPhysicalKeys
    {
        public HashSet<PlatformKey> Down { get; } = new();
        public HashSet<PlatformModifiers> Modifiers { get; } = new();

        public bool IsKeyDown(PlatformKey key) => Down.Contains(key);

        public bool AreModifiersDown(PlatformModifiers modifiers) =>
            (modifiers & ~Modifiers.Aggregate(PlatformModifiers.None, (all, one) => all | one)) == PlatformModifiers.None;
    }
}
