using System.Numerics;
using Meitou.Game.Host;
using Meitou.Game.Host.Input;
using Meitou.Simulation;

namespace Meitou.Tests.Engine;

public sealed class AshlandsSessionControllerTests
{
    static WorldSession Session() => new(Vector3.Zero, (-1000, -1000, 1000, 1000), (_, _) => 300);
    static float? Clear(Vector3 a, Vector3 b) => Vector3.Distance(a, b);

    static CharacterId Spawn(WorldSession session) => session.World.Characters.Spawn(
        new CharacterHot { Position = new Vector3(0, 300, 0), MaxSpeed = 40, WalkSpeed = 15 },
        new CharacterCold { Name = "RPG test", IsPlayer = true }, 0);

    [Fact]
    public void Controller_is_opt_in_and_does_not_change_default_session()
    {
        using var session = Session();
        Assert.Null(session.AshlandsRoute);
        Assert.Null(session.AshlandsApply);
        Assert.Null(session.AshlandsCameraPose);
        session.Tick();
        Assert.Null(session.World.AshlandsOwner);
        Assert.False(session.Camera.IsAshlands);
    }

    [Fact]
    public void Attached_controller_settles_ahead_and_restores_native_ahead_on_detach()
    {
        using var session = Session();
        session.BeginTickAhead();
        session.EndTickAhead();
        session.AttachAshlandsController(() => new(false, false, null), Clear);
        long tick = session.World.Tick;
        Assert.Equal(tick, session.ShownTick);
        session.BeginTickAhead();
        session.EndTickAhead();
        Assert.Equal(tick, session.World.Tick);
        session.DetachAshlandsController();
        session.BeginTickAhead();
        session.EndTickAhead();
        Assert.True(session.World.Tick > tick);
    }

    [Fact]
    public void Neutral_arm_and_focus_loss_release_actor_even_without_control_tick()
    {
        using var session = Session();
        var actor = Spawn(session);
        bool eligible = true;
        session.AttachAshlandsController(() => new(true, eligible, actor), Clear);
        session.Tick();
        Assert.Null(session.World.AshlandsOwner);
        session.RefreshAshlandsController();
        session.Tick();
        Assert.Equal(actor, session.World.AshlandsOwner!.Value.Actor);
        Assert.True(session.Camera.IsAshlands);
        eligible = false;
        session.RefreshAshlandsController();
        Assert.Null(session.World.AshlandsOwner);
        Assert.False(session.Camera.IsAshlands);
    }

    [Fact]
    public void Missing_camera_clearance_keeps_manual_owner_without_unvalidated_camera()
    {
        using var session = Session();
        var actor = Spawn(session);
        session.AttachAshlandsController(() => new(true, true, actor), (_, _) => null);
        session.Tick();
        session.Tick();
        Assert.Equal(actor, session.World.AshlandsOwner!.Value.Actor);
        Assert.False(session.Camera.IsAshlands);
    }

    [Fact]
    public void Losing_and_recovering_clearance_does_not_release_actor()
    {
        using var session = Session();
        var actor = Spawn(session);
        bool clear = true;
        session.AttachAshlandsController(() => new(true, true, actor),
            (a,b) => clear ? Vector3.Distance(a,b) : null);
        session.Tick();
        session.Tick();
        Assert.True(session.Camera.IsAshlands);
        clear = false;
        session.Tick();
        Assert.False(session.Camera.IsAshlands);
        Assert.Equal(actor, session.World.AshlandsOwner!.Value.Actor);
        clear = true;
        session.Tick();
        Assert.True(session.Camera.IsAshlands);
        Assert.Equal(actor, session.World.AshlandsOwner!.Value.Actor);
    }

    [Fact]
    public void Save_suspension_releases_manual_owner_and_requires_neutral_rearm()
    {
        using var session = Session();
        var actor = Spawn(session);
        session.AttachAshlandsController(() => new(true, true, actor), Clear);
        session.Tick();
        session.Tick();
        Assert.Equal(actor, session.World.AshlandsOwner!.Value.Actor);
        session.Input.SetKey(Key.W, true);
        session.SuspendAshlandsForSave();
        Assert.Null(session.World.AshlandsOwner);
        Assert.False(session.Camera.IsAshlands);
        session.Tick();
        Assert.Null(session.World.AshlandsOwner);
        session.Input.SetKey(Key.W, false);
        session.Tick();
        Assert.Null(session.World.AshlandsOwner);
        session.Tick();
        Assert.Equal(actor, session.World.AshlandsOwner!.Value.Actor);
    }

    [Fact]
    public void World_replacement_detaches_old_session_callbacks()
    {
        using var session = Session();
        session.AttachAshlandsController(() => new(true, false, null), Clear);
        long epoch = session.Epoch;
        session.ReplaceWorld([]);
        Assert.NotEqual(epoch, session.Epoch);
        Assert.Null(session.AshlandsRoute);
        Assert.Null(session.AshlandsCameraPose);
        Assert.Null(session.AshlandsApply);
        Assert.Null(session.World.AshlandsOwner);
    }

    [Fact]
    public void Frame_suspension_cannot_fake_physical_key_release_on_rts_return()
    {
        var router = new AshlandsRpgInput();
        var input = new InputState();
        var actor = new AshlandsRpgInput.ActorScope(1, 1);
        router.Update(input.Consume(), true, true, actor);
        input.SetKey(Key.W, true);
        Assert.True(router.Update(input.Consume(), true, true, actor).Capture);
        router.Suspend();
        Assert.False(router.Update(input.Consume(), false, true, actor).NativeInput.IsDown(Key.W));
        input.SetKey(Key.W, false);
        router.Update(input.Consume(), false, true, actor);
        input.SetKey(Key.W, true);
        Assert.True(router.Update(input.Consume(), false, true, actor).NativeInput.IsDown(Key.W));
    }
}
