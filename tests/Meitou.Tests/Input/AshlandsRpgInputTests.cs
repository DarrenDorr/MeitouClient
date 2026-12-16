using System.Numerics;
using Meitou.Game.Host.Input;

namespace Meitou.Tests.Input;

public sealed class AshlandsRpgInputTests
{
    static readonly AshlandsRpgInput.ActorScope A = new(1, 10);
    static readonly AshlandsRpgInput.ActorScope B = new(1, 11);

    static void Arm(AshlandsRpgInput router, InputState input)
    {
        Assert.False(router.Update(input.Consume(), true, true, A).Capture);
    }

    [Fact]
    public void Focus_reset_discards_old_edges_pointer_and_accumulated_look()
    {
        var input = new InputState();
        input.SetKey(Key.LeftControl, true);
        input.SetKey(Key.CapsLock, true);
        input.SetPointer(MouseButton.Left, true);
        input.SetMouseButton(MouseButton.Left, true);
        input.AddMouseDelta(100, 50);
        input.AddWheel(3);
        input.ResetAshlandsFocusInput();
        var tick = input.Consume();
        Assert.False(tick.WasPressed(Key.LeftControl));
        Assert.False(tick.IsDown(Key.CapsLock));
        Assert.False(tick.WasPressed(MouseButton.Left));
        Assert.False(input.IsPointerHeld(MouseButton.Left));
        Assert.Equal(Vector2.Zero, tick.MouseDelta);
        Assert.Equal(0f, tick.Wheel);
    }

    [Fact]
    public void Rts_passes_original_tick_without_changing_it()
    {
        var input = new InputState();
        input.SetKey(Key.W, true);
        input.AddMouseDelta(12, -4);
        var raw = input.Consume();
        var result = new AshlandsRpgInput().Update(raw, false, true, A);
        Assert.Same(raw, result.NativeInput);
        Assert.True(result.NativeInput.IsDown(Key.W));
        Assert.Equal(new Vector2(12, -4), result.NativeInput.MouseDelta);
        Assert.False(result.Capture);
    }

    [Fact]
    public void Rpg_owns_wasd_and_camera_without_mutating_raw_tick()
    {
        var input = new InputState();
        var router = new AshlandsRpgInput();
        Arm(router, input);
        input.SetKey(Key.W, true);
        input.SetKey(Key.D, true);
        input.SetKey(Key.LeftShift, true);
        input.SetMouseButton(MouseButton.Middle, true);
        input.AddMouseDelta(10, -20);
        input.AddWheel(2);
        var raw = input.Consume();
        var r = router.Update(raw, true, true, A);
        Assert.True(r.Capture);
        Assert.Equal(A, r.Owner!.Value);
        Assert.InRange(r.Move.Length(), .999f, 1.001f);
        Assert.True(r.Move.X > 0 && r.Move.Y > 0);
        Assert.True(r.Sprint);
        Assert.Equal(new Vector2(10, -20), r.Look);
        Assert.Equal(2f, r.Wheel);
        Assert.True(raw.IsDown(Key.W));
        Assert.False(r.NativeInput.IsDown(Key.W));
        Assert.False(r.NativeInput.WasPressed(Key.W));
        Assert.False(r.NativeInput.IsDown(Key.LeftShift));
        Assert.False(r.NativeInput.IsDown(MouseButton.Middle));
        Assert.Equal(Vector2.Zero, r.NativeInput.MouseDelta);
        Assert.Equal(0f, r.NativeInput.Wheel);
    }

    [Fact]
    public void Opposite_directions_cancel()
    {
        var input = new InputState();
        var router = new AshlandsRpgInput();
        Arm(router, input);
        foreach (var key in new[] { Key.W, Key.A, Key.S, Key.D }) input.SetKey(key, true);
        Assert.Equal(Vector2.Zero, router.Update(input.Consume(), true, true, A).Move);
    }

    [Fact]
    public void Actor_switch_releases_old_scope_and_requires_neutral()
    {
        var input = new InputState();
        var router = new AshlandsRpgInput();
        Arm(router, input);
        input.SetKey(Key.W, true);
        Assert.True(router.Update(input.Consume(), true, true, A).Capture);
        var change = router.Update(input.Consume(), true, true, B);
        Assert.Equal(A, change.ReleaseOwnedMove!.Value);
        Assert.False(change.Capture);
        Assert.Equal(Vector2.Zero, change.Move);
        input.SetKey(Key.W, false);
        Assert.False(router.Update(input.Consume(), true, true, B).Capture);
        input.SetKey(Key.W, true);
        var resumed = router.Update(input.Consume(), true, true, B);
        Assert.Equal(B, resumed.Owner!.Value);
        Assert.Equal(Vector2.UnitY, resumed.Move);
        Assert.Null(resumed.ReleaseOwnedMove);
    }

    [Fact]
    public void Suspension_releases_owner_and_discards_stale_mouse()
    {
        var input = new InputState();
        var router = new AshlandsRpgInput();
        Arm(router, input);
        input.SetKey(Key.W, true);
        router.Update(input.Consume(), true, true, A);
        input.AddMouseDelta(30, 40);
        var paused = router.Update(input.Consume(), true, false, A);
        Assert.Equal(A, paused.ReleaseOwnedMove!.Value);
        Assert.False(paused.Capture);
        Assert.Equal(Vector2.Zero, paused.Look);
        Assert.False(paused.NativeInput.IsDown(Key.W));
        Assert.False(router.Update(input.Consume(), true, true, A).Capture);
    }

    [Fact]
    public void Switching_to_rts_drains_held_keys_and_first_neutral_tick()
    {
        var input = new InputState();
        var router = new AshlandsRpgInput();
        Arm(router, input);
        input.SetKey(Key.W, true);
        router.Update(input.Consume(), true, true, A);
        var exit = router.Update(input.Consume(), false, true, A);
        Assert.Equal(A, exit.ReleaseOwnedMove!.Value);
        Assert.False(exit.NativeInput.IsDown(Key.W));
        input.SetKey(Key.W, false);
        input.AddWheel(1);
        Assert.Equal(0f, router.Update(input.Consume(), false, true, A).NativeInput.Wheel);
        input.SetKey(Key.W, true);
        Assert.True(router.Update(input.Consume(), false, true, A).NativeInput.IsDown(Key.W));
    }

    [Fact]
    public void Sneak_edges_and_walk_edges_do_not_repeat_held_controls()
    {
        var input = new InputState();
        var router = new AshlandsRpgInput();
        Arm(router, input);
        input.SetKey(Key.LeftControl, true);
        var first = router.Update(input.Consume(), true, true, A, capsDown: true, capsPressed: true);
        Assert.True(first.ToggleSneak);
        Assert.True(first.ToggleWalk);
        input.SetKey(Key.LeftControl, true);
        var held = router.Update(input.Consume(), true, true, A, capsDown: true);
        Assert.False(held.ToggleSneak);
        Assert.False(held.ToggleWalk);
        input.SetKey(Key.RightControl, true);
        Assert.False(router.Update(input.Consume(), true, true, A).ToggleSneak);
    }

    [Fact]
    public void Reserved_ctrl_chord_does_not_toggle_sneak()
    {
        var input = new InputState();
        var router = new AshlandsRpgInput();
        Arm(router, input);
        input.SetKey(Key.LeftControl, true);
        Assert.False(router.Update(input.Consume(), true, true, A, otherCtrlChord: true).ToggleSneak);
    }

    [Fact]
    public void Unowned_interaction_and_combat_buttons_are_not_claimed_by_m10_a()
    {
        var input = new InputState();
        var router = new AshlandsRpgInput();
        Arm(router, input);
        input.SetKey(Key.E, true);
        input.SetMouseButton(MouseButton.Left, true);
        input.SetMouseButton(MouseButton.Right, true);
        var r = router.Update(input.Consume(), true, true, A);
        Assert.True(r.NativeInput.WasPressed(Key.E));
        Assert.True(r.NativeInput.WasPressed(MouseButton.Left));
        Assert.True(r.NativeInput.WasPressed(MouseButton.Right));
    }

    [Fact]
    public void Nonfinite_camera_input_is_rejected_and_extremes_clamped()
    {
        var input = new InputState();
        var router = new AshlandsRpgInput();
        Arm(router, input);
        input.AddMouseDelta(float.NaN, 10000);
        input.AddWheel(float.PositiveInfinity);
        var r = router.Update(input.Consume(), true, true, A);
        Assert.Equal(new Vector2(0, 500), r.Look);
        Assert.Equal(0f, r.Wheel);
    }
}
