using Meitou.Simulation;
using Meitou.Simulation.Player;
using Control = Meitou.Simulation.Player.AshlandsManualControl;

namespace Meitou.Tests.Simulation;

public sealed class AshlandsManualControlTests
{
    static readonly Control.Scope A = new(1, new CharacterId(10, 1));
    static readonly Control.Scope B = new(1, new CharacterId(11, 1));
    static Control.Request Request(long seq, Control.Scope scope,
        Control.Intent action = Control.Intent.None, bool enabled = true, bool eligible = true)
        => new(seq, scope, enabled, eligible, action);

    [Fact]
    public void Entering_rpg_preempts_once_and_idle_retains_priority()
    {
        var control = new AshlandsManualControl();
        var enter = control.Apply(1, Request(0, A));
        Assert.True(enter.Accepted && enter.PreemptCompeting);
        Assert.Equal(A, enter.Acquired!.Value);
        Assert.True(control.SuppressVoluntary(1, A.Actor, true));
        Assert.False(control.Apply(1, Request(1, A)).PreemptCompeting);
        Assert.False(control.SuppressVoluntary(1, B.Actor, true));
    }

    [Fact]
    public void Held_movement_does_not_repeatedly_clear_orders()
    {
        var control = new AshlandsManualControl();
        control.Apply(1, Request(1, A, Control.Intent.Move));
        var held = control.Apply(1, Request(2, A, Control.Intent.Move));
        Assert.False(held.PreemptCompeting);
        Assert.Equal(Control.Intent.Move, held.Action);
        var release = control.Apply(1, Request(3, A));
        Assert.True(release.StopOwnedMove);
        Assert.True(control.SuppressVoluntary(1, A.Actor, true));
        Assert.False(control.Apply(1, Request(4, A)).StopOwnedMove);
    }

    [Fact]
    public void Fresh_incompatible_intent_preempts_previous_owned_action()
    {
        var control = new AshlandsManualControl();
        control.Apply(1, Request(1, A, Control.Intent.Interact));
        Assert.True(control.Apply(1, Request(2, A, Control.Intent.Move)).PreemptCompeting);
        Assert.True(control.Apply(1, Request(3, A, Control.Intent.Attack)).PreemptCompeting);
        Assert.False(control.Apply(1, Request(4, A, Control.Intent.Attack)).PreemptCompeting);
    }

    [Fact]
    public void Actor_switch_releases_exact_old_generation()
    {
        var control = new AshlandsManualControl();
        control.Apply(1, Request(1, A, Control.Intent.Move));
        var replacement = new Control.Scope(1, new CharacterId(A.Actor.Slot, A.Actor.Generation + 1));
        var change = control.Apply(1, Request(2, replacement));
        Assert.Equal(A, change.Released!.Value);
        Assert.Equal(replacement, change.Acquired!.Value);
        Assert.False(control.SuppressVoluntary(1, A.Actor, true));
        Assert.True(control.SuppressVoluntary(1, replacement.Actor, true));
    }

    [Fact]
    public void Other_epoch_and_stale_sequence_cannot_steal_lease()
    {
        var control = new AshlandsManualControl();
        control.Apply(1, Request(5, A));
        Assert.False(control.Apply(1, Request(4, B)).Accepted);
        Assert.False(control.Apply(1, Request(6, new Control.Scope(2, B.Actor))).Accepted);
        Assert.Equal(A, control.Owner!.Value);
        Assert.True(control.Apply(1, Request(6, B)).Accepted);
    }

    [Fact]
    public void Mandatory_body_state_is_not_suppressed_and_ineligibility_releases()
    {
        var control = new AshlandsManualControl();
        control.Apply(1, Request(1, A, Control.Intent.Move));
        Assert.False(control.SuppressVoluntary(1, A.Actor, false));
        var blocked = control.Apply(1, Request(2, A, eligible: false));
        Assert.Equal(A, blocked.Released!.Value);
        Assert.False(blocked.PreemptCompeting);
        Assert.Null(control.Owner);
        Assert.Equal(Control.Intent.None, control.CurrentAction);
    }

    [Fact]
    public void Rts_exit_releases_and_does_not_request_old_order_replay()
    {
        var control = new AshlandsManualControl();
        control.Apply(1, Request(1, A));
        var exit = control.Apply(1, Request(2, A, enabled: false));
        Assert.Equal(A, exit.Released!.Value);
        Assert.Null(exit.Acquired);
        Assert.False(exit.PreemptCompeting);
        Assert.False(control.SuppressVoluntary(1, A.Actor, true));
    }
}
