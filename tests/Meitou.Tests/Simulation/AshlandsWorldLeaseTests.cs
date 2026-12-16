using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;

namespace Meitou.Tests.Simulation;

public sealed class AshlandsWorldLeaseTests
{
    [Fact]
    public void Idle_lease_blocks_new_rts_order_and_releases_without_replaying_it()
    {
        using var rig = new TaskStartTests.Rig(carrying: false);
        rig.World.RunTicks(3);
        var f = rig.Fighter;
        Assert.True(rig.World.TryAcquireAshlands(1, f));
        Assert.True(rig.World.AshlandsOwns(f.Slot));
        Assert.True(rig.World.AshlandsSuppressChooser(f.Slot));
        Assert.Equal(OrderVerdict.Blocked, rig.World.GiveOrder(f, TaskType.MoveCusOrdered,
            point: new Vector3(900, 0, 1900)).Verdict);
        rig.World.RunTicks(10);
        Assert.Empty(rig.Cold(f).OrderQueue);
        Assert.Equal(CharacterTask.Idle, rig.Task(f));
        Assert.True(rig.World.ReleaseAshlands(1, f));
        Assert.False(rig.World.AshlandsOwns(f.Slot));
        Assert.Empty(rig.Cold(f).OrderQueue);
        Assert.Equal(OrderVerdict.Run, rig.World.GiveOrder(f, TaskType.MoveCusOrdered,
            point: new Vector3(900, 0, 1900)).Verdict);
    }

    [Fact]
    public void Native_move_command_for_other_actor_is_not_rejected()
    {
        using var rig = new TaskStartTests.Rig(carrying: false);
        rig.World.RunTicks(3);
        var f = rig.Fighter;
        var mate = rig.Mate;
        Assert.True(rig.World.TryAcquireAshlands(2, f));
        rig.Say(new MoveOrder([f, mate], new Vector3(1200, 0, 2100)) { Tick = rig.World.Tick });
        rig.World.RunTick();
        Assert.Empty(rig.Cold(f).OrderQueue);
        Assert.NotEmpty(rig.Cold(mate).OrderQueue);
        Assert.False(rig.World.AshlandsOwns(mate.Slot));
    }

    [Fact]
    public void Autonomous_task_start_cannot_replace_owned_idle()
    {
        using var rig = new TaskStartTests.Rig(carrying: false);
        rig.World.RunTicks(3);
        var f = rig.Fighter;
        Assert.True(rig.World.TryAcquireAshlands(3, f));
        var result = TaskStart.Walk(rig.World, f.Slot, new Vector2(1200, 2100),
            SpeedMode.Free, TaskType.MoveCusOrdered, TaskSource.Goal);
        Assert.Equal(StartResult.Ordered, result);
        Assert.Equal(CharacterTask.Idle, rig.Task(f));
    }

    [Fact]
    public void Wrong_epoch_or_actor_cannot_release_or_replace_lease()
    {
        using var rig = new TaskStartTests.Rig(carrying: false);
        rig.World.RunTicks(3);
        var f = rig.Fighter;
        Assert.True(rig.World.TryAcquireAshlands(4, f));
        Assert.False(rig.World.ReleaseAshlands(5, f));
        Assert.False(rig.World.ReleaseAshlands(4, new CharacterId(f.Slot, f.Generation + 1)));
        Assert.False(rig.World.TryAcquireAshlands(4, rig.Mate));
        Assert.True(rig.World.TryAcquireAshlands(4, f));
        Assert.True(rig.World.ReleaseAshlands(4, f));
        Assert.False(rig.World.TryAcquireAshlands(5, rig.Mate));
        Assert.True(rig.World.TryAcquireAshlands(4, rig.Mate));
    }

    [Fact]
    public void Permanent_jobs_remain_configured_but_do_not_take_idle_actor()
    {
        using var rig = new TaskStartTests.Rig(carrying: false, ai: true);
        rig.World.RunTicks(3);
        var f = rig.Fighter;
        rig.Say(new AddJob([f], TaskType.OperateMachinery, rig.WellSite) { Tick = rig.World.Tick });
        rig.World.RunTick();
        int jobs = rig.Cold(f).Jobs.Count;
        Assert.True(jobs > 0);
        Assert.True(rig.World.TryAcquireAshlands(5, f));
        rig.World.RunTicks(60);
        Assert.Equal(jobs, rig.Cold(f).Jobs.Count);
        Assert.Empty(rig.Cold(f).OrderQueue);
        Assert.Equal(CharacterTask.Idle, rig.Task(f));
    }
}
