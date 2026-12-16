using Meitou.Game.Host.Input;

namespace Meitou.Tests.Input;

public sealed class AshlandsRpgArbitrationTests
{
    [Fact]
    public void Reserved_actions_are_blocked_even_on_alternate_bindings()
    {
        var bindings = new InputBindings();
        bindings.Set(InputAction.MoveForward, Key.Up);
        bindings.Set(InputAction.RotateRight, Key.E);
        bindings.Set(InputAction.Command, Key.G);
        var input = new InputState();
        input.SetKey(Key.Up, true);
        input.SetKey(Key.E, true);
        input.SetKey(Key.G, true);
        var raw = input.Consume();
        var routed = bindings.ResolveAshlands(raw, raw);
        Assert.False(routed.Held(InputAction.MoveForward));
        Assert.False(routed.Pressed(InputAction.RotateRight));
        Assert.False(routed.Pressed(InputAction.Command));
        var rts = bindings.Resolve(raw);
        Assert.True(rts.Held(InputAction.MoveForward));
        Assert.True(rts.Pressed(InputAction.RotateRight));
        Assert.True(rts.Pressed(InputAction.Command));
    }

    [Fact]
    public void Pause_and_inventory_remain_available_on_unclaimed_keys()
    {
        var bindings = new InputBindings();
        bindings.Set(InputAction.Pause, Key.Space);
        bindings.Set(InputAction.ToggleInventory, Key.I);
        var input = new InputState();
        input.SetKey(Key.Space, true);
        input.SetKey(Key.I, true);
        var raw = input.Consume();
        var routed = bindings.ResolveAshlands(raw, raw);
        Assert.True(routed.Pressed(InputAction.Pause));
        Assert.True(routed.Pressed(InputAction.ToggleInventory));
    }

    [Fact]
    public void Filtering_a_held_key_does_not_release_its_physical_chord()
    {
        var bindings = new InputBindings();
        bindings.Set(InputAction.MoveForward, Key.W);
        bindings.Set(InputAction.Speed1, Binding.Of(Key.W).With(KeyModifiers.Shift));
        var input = new InputState();
        input.SetKey(Key.LeftShift, true);
        Assert.True(bindings.TakeChord(Key.W, KeyModifiers.Shift));
        input.SetKey(Key.W, true);
        var raw = input.Consume();
        bindings.ResolveAshlands(raw, TickInput.None);
        var stillHeld = bindings.Resolve(input.Consume());
        Assert.True(stillHeld.Held(InputAction.Speed1));
        Assert.False(stillHeld.Held(InputAction.MoveForward));
        input.SetKey(Key.W, false);
        input.SetKey(Key.LeftShift, false);
        bindings.Resolve(input.Consume());
        input.SetKey(Key.W, true);
        Assert.True(bindings.Resolve(input.Consume()).Held(InputAction.MoveForward));
    }

    [Fact]
    public void Native_rts_path_retains_camera_and_order_actions()
    {
        var bindings = new InputBindings();
        bindings.Set(InputAction.MoveForward, Key.W);
        bindings.Set(InputAction.Command, MouseButton.Right);
        var input = new InputState();
        input.SetKey(Key.W, true);
        input.SetMouseButton(MouseButton.Right, true);
        var state = bindings.Resolve(input.Consume());
        Assert.True(state.Held(InputAction.MoveForward));
        Assert.True(state.Pressed(InputAction.Command));
    }
}
