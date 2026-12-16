using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Movement;

namespace Meitou.Tests.Simulation;

public sealed class AshlandsNativeInterruptTests
{
    [Fact]
    public void Native_interrupt_clears_only_selected_actors_orders()
    {
        using var rig = new TaskStartTests.Rig(carrying: false);
        rig.World.RunTicks(3);
        var f = rig.Fighter;
        var mate = rig.Mate;
        rig.Say(new MoveOrder([f], new Vector3(900,0,1900)) { Tick = rig.World.Tick });
        rig.Say(new MoveOrder([mate], new Vector3(1100,0,1900)) { Tick = rig.World.Tick });
        rig.World.RunTick();
        Assert.NotEmpty(rig.Cold(f).OrderQueue);
        var otherCount = rig.Cold(mate).OrderQueue.Count;
        Assert.True(otherCount > 0);
        var jobCount = rig.Cold(f).Jobs.Count;
        Assert.True(rig.World.TryAshlandsInterrupt(f));
        Assert.Empty(rig.Cold(f).OrderQueue);
        Assert.Equal(jobCount, rig.Cold(f).Jobs.Count);
        Assert.Equal(otherCount, rig.Cold(mate).OrderQueue.Count);
        Assert.Equal(CharacterTask.Idle, rig.Task(f));
    }

    [Fact]
    public void Stale_generation_and_nonplayer_are_rejected()
    {
        using var rig = new TaskStartTests.Rig(carrying: false);
        var f = rig.Fighter;
        Assert.False(rig.World.TryAshlandsInterrupt(new CharacterId(f.Slot, f.Generation + 1)));
        Assert.False(rig.World.TryAshlandsInterrupt(rig.Enemy));
    }

    [Fact]
    public void Carrying_and_imprisoned_characters_are_not_forcibly_interrupted()
    {
        using var rig = new TaskStartTests.Rig(carrying: true);
        Assert.False(rig.World.TryAshlandsInterrupt(rig.Fighter));
        Assert.False(rig.World.TryAshlandsInterrupt(rig.Carried));
        Assert.False(rig.World.TryAshlandsInterrupt(rig.Prisoner));
    }
}
