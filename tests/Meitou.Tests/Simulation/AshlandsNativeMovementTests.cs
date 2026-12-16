using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;
using SimWorld = Meitou.Simulation.World;

namespace Meitou.Tests.Simulation;

public sealed class AshlandsNativeMovementTests
{
    [Fact]
    public void Repeated_manual_intent_uses_native_path_and_displaces_actor()
    {
        using var rig = new TaskStartTests.Rig(carrying: false);
        rig.World.RunTicks(3);
        var f = rig.Fighter;
        Assert.True(rig.World.TryAcquireAshlands(1, f));
        var origin = rig.World.Characters.Previous[f.Slot].Position;
        for (int i = 0; i < 90; i++)
        {
            var result = rig.World.ApplyAshlandsMovement(1, f, i, -Vector2.UnitY, false, false, false);
            Assert.True(result is SimWorld.AshlandsMoveResult.Started or SimWorld.AshlandsMoveResult.Held);
            rig.World.RunTick();
        }
        Assert.True(rig.World.Characters.Previous[f.Slot].Position.Z < origin.Z - 10);
        Assert.Empty(rig.Cold(f).OrderQueue);
        Assert.True(rig.World.AshlandsOwns(f.Slot));
    }

    [Fact]
    public void Neutral_input_stops_owned_move_without_releasing_priority()
    {
        using var rig = new TaskStartTests.Rig(carrying: false);
        rig.World.RunTicks(3);
        var f = rig.Fighter;
        Assert.True(rig.World.TryAcquireAshlands(2, f));
        Assert.Equal(SimWorld.AshlandsMoveResult.Started,
            rig.World.ApplyAshlandsMovement(2, f, 0, -Vector2.UnitY, false, false, false));
        Assert.Equal(TaskSource.AshlandsManual, rig.Cold(f).Running!.Source);
        Assert.Equal(SimWorld.AshlandsMoveResult.Idle,
            rig.World.ApplyAshlandsMovement(2, f, 1, Vector2.Zero, false, false, false));
        Assert.Equal(CharacterTask.Idle, rig.Task(f));
        Assert.Null(rig.Cold(f).Running);
        Assert.True(rig.World.AshlandsOwns(f.Slot));
    }

    [Fact]
    public void Gait_switch_and_sprint_use_native_speed_modes()
    {
        using var rig = new TaskStartTests.Rig(carrying: false);
        rig.World.RunTicks(3);
        var f = rig.Fighter;
        Assert.True(rig.World.TryAcquireAshlands(3, f));
        rig.World.ApplyAshlandsMovement(3, f, 0, -Vector2.UnitY, false, false, false);
        Assert.Equal(SpeedMode.Run, rig.World.Characters.Previous[f.Slot].Mode);
        rig.World.ApplyAshlandsMovement(3, f, 1, -Vector2.UnitY, false, true, false);
        Assert.Equal(SpeedMode.Walk, rig.World.Characters.Previous[f.Slot].Mode);
        rig.World.ApplyAshlandsMovement(3, f, 2, -Vector2.UnitY, true, false, false);
        Assert.Equal(SpeedMode.Free, rig.World.Characters.Previous[f.Slot].Mode);
        rig.World.ApplyAshlandsMovement(3, f, 3, -Vector2.UnitY, false, false, false);
        Assert.Equal(SpeedMode.Walk, rig.World.Characters.Previous[f.Slot].Mode);
    }

    [Fact]
    public void Duplicate_or_wrong_scope_input_does_not_retoggle_sneak()
    {
        using var rig = new TaskStartTests.Rig(carrying: false);
        rig.World.RunTicks(3);
        var f = rig.Fighter;
        Assert.True(rig.World.TryAcquireAshlands(4, f));
        bool before = Orders.Has(rig.Cold(f), CharacterOrders.Sneak);
        Assert.Equal(SimWorld.AshlandsMoveResult.Idle,
            rig.World.ApplyAshlandsMovement(4, f, 1, Vector2.Zero, false, false, true));
        Assert.Equal(!before, Orders.Has(rig.Cold(f), CharacterOrders.Sneak));
        Assert.Equal(SimWorld.AshlandsMoveResult.Rejected,
            rig.World.ApplyAshlandsMovement(4, f, 1, Vector2.Zero, false, false, true));
        Assert.Equal(SimWorld.AshlandsMoveResult.Rejected,
            rig.World.ApplyAshlandsMovement(5, f, 2, Vector2.Zero, false, false, true));
        Assert.Equal(!before, Orders.Has(rig.Cold(f), CharacterOrders.Sneak));
    }

    [Fact]
    public void Release_stops_manual_path_and_stale_input_cannot_restart()
    {
        using var rig = new TaskStartTests.Rig(carrying: false);
        rig.World.RunTicks(3);
        var f = rig.Fighter;
        Assert.True(rig.World.TryAcquireAshlands(5, f));
        Assert.Equal(SimWorld.AshlandsMoveResult.Started,
            rig.World.ApplyAshlandsMovement(5, f, 1, -Vector2.UnitY, false, false, false));
        Assert.True(rig.World.ReleaseAshlands(5, f));
        Assert.Equal(CharacterTask.Idle, rig.Task(f));
        Assert.False(rig.World.AshlandsOwns(f.Slot));
        Assert.Equal(SimWorld.AshlandsMoveResult.Rejected,
            rig.World.ApplyAshlandsMovement(5, f, 2, -Vector2.UnitY, false, false, false));
    }

    [Fact]
    public void Manual_task_source_without_world_authorization_is_rejected()
    {
        using var rig = new TaskStartTests.Rig(carrying: false);
        rig.World.RunTicks(3);
        var f = rig.Fighter;
        Assert.True(rig.World.TryAcquireAshlands(6, f));
        Assert.Equal(StartResult.Ordered, TaskStart.Start(rig.World, f.Slot,
            new TaskRequest(CharacterTask.GoTo, TaskType.MoveCusOrdered, TaskSource.AshlandsManual)
            { Point = new Vector3(1000, 300, 1900), Mode = SpeedMode.Free }));
    }

    [Fact]
    public void Local_target_follows_slope_instead_of_selecting_a_different_floor()
    {
        using var world = new SimWorld(new WorldSettings(), new OpenGroundWalkability((x,z) => 300 + x * .25f));
        Assert.True(world.TryAshlandsLocalTarget(new Vector3(0,300,0), Vector2.UnitX, 1, out var target));
        Assert.Equal(new Vector3(36,309,0), target);
    }

    [Fact]
    public void Local_target_refuses_large_height_discontinuity()
    {
        using var world = new SimWorld(new WorldSettings(), new OpenGroundWalkability((x,z) => x > 4 ? 366 : 300));
        Assert.True(world.TryAshlandsLocalTarget(new Vector3(0,300,0), Vector2.UnitX, 1, out var target));
        Assert.Equal(new Vector3(4,300,0), target);
    }

    [Fact]
    public void Local_target_does_not_cross_blocked_wall_or_use_unloaded_fallback()
    {
        using var blocked = new SimWorld(new WorldSettings(), new TestSurface(false));
        Assert.False(blocked.TryAshlandsLocalTarget(new Vector3(0,300,0), Vector2.UnitX, 1, out _));
        using var unloaded = new SimWorld(new WorldSettings(), new TestSurface(true));
        Assert.False(unloaded.TryAshlandsLocalTarget(new Vector3(0,300,0), Vector2.UnitX, 1, out _));
    }

    [Fact]
    public void Tight_corner_keeps_short_visible_prefix_and_allows_reverse()
    {
        using var world = new SimWorld(new WorldSettings(), new ShortCorridor());
        var from = new Vector3(0, 300, 0);
        Assert.True(world.TryAshlandsLocalTarget(from, Vector2.UnitX, 1, out var ahead));
        Assert.Equal(new Vector3(4,300,0), ahead);
        Assert.True(world.TryAshlandsLocalTarget(from, -Vector2.UnitX, 1, out var back, 12));
        Assert.Equal(new Vector3(-12,300,0), back);
    }

    [Fact]
    public void Edge_recovery_only_accepts_player_directed_same_height_exit()
    {
        using var world = new SimWorld(new WorldSettings(), new FurnitureEdge());
        var from = new Vector3(0, 300, 0);
        Assert.True(world.TryAshlandsLocalTarget(from, Vector2.UnitX, 1, out var target));
        Assert.Equal(new Vector3(3, 300, 0), target);
        Assert.False(world.TryAshlandsLocalTarget(from, -Vector2.UnitX, 1, out _));
        Assert.False(world.TryAshlandsLocalTarget(from, Vector2.UnitY, 1, out _));
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public void Edge_recovery_refuses_blocked_unloaded_or_other_floor(bool blocked, bool unloaded, bool raised)
    {
        using var world = new SimWorld(new WorldSettings(), new FurnitureEdge(blocked, unloaded, raised));
        Assert.False(world.TryAshlandsLocalTarget(new Vector3(0,300,0), Vector2.UnitX, 1, out _));
    }

    [Fact]
    public void Manual_actor_can_reverse_after_contact_with_standing_npc_without_releasing_lease()
    {
        using var rig = new TaskStartTests.Rig(carrying: false);
        // Away from the rig's original fight, use the actual native movement
        // and contact systems, not a substitute crowd steering implementation.
        var actor = rig.Add(2000, 2000, player: true);
        var npc = rig.Add(2000, 1988, player: false);
        rig.World.RunTicks(3);
        Assert.True(rig.World.TryAcquireAshlands(8, actor));
        for (int tick = 0; tick < 45; tick++)
        {
            var result = rig.World.ApplyAshlandsMovement(8, actor, tick, -Vector2.UnitY, false, false, false);
            Assert.NotEqual(SimWorld.AshlandsMoveResult.Rejected, result);
            rig.World.RunTick();
        }
        var turn = rig.World.Characters.Previous[actor.Slot].Position;
        for (int tick = 45; tick < 105; tick++)
        {
            var result = rig.World.ApplyAshlandsMovement(8, actor, tick, Vector2.UnitY, false, false, false);
            Assert.NotEqual(SimWorld.AshlandsMoveResult.Rejected, result);
            rig.World.RunTick();
        }
        Assert.True(rig.World.Characters.Previous[actor.Slot].Position.Z > turn.Z + 2f);
        Assert.True(rig.World.AshlandsOwns(actor.Slot));
        Assert.False(rig.World.AshlandsOwns(npc.Slot));
    }

    sealed class FurnitureEdge(bool blocked = false, bool unloaded = false, bool raised = false) : IWalkability
    {
        public float GroundHeight(float x, float z) => raised && x >= 2 ? 350 : 300;
        public bool IsWalkable(float x, float z) => true;
        public bool IsOnSurface(float x, float z, float nearY) => x >= 2;
        public Vector3 SurfacePoint(Vector3 at, float inset) => new(3, at.Y, 0);
        public bool AwaitsMesh(float x, float z) => unloaded && x >= 2;
        public Vector2 Slide(Vector3 from, Vector2 step, float radius) => blocked ? Vector2.Zero : step;
        public PathResult FindPath(Vector3 from, Vector3 to) => new([from, to]);
    }

    sealed class ShortCorridor : IWalkability
    {
        public float GroundHeight(float x, float z) => 300;
        public bool IsWalkable(float x, float z) => true;
        public PathResult FindPath(Vector3 from, Vector3 to) => new([from, to]);
        public bool LineOfSight(Vector3 from, Vector3 to) => to.X <= 4;
    }

    sealed class TestSurface(bool unloaded) : IWalkability
    {
        public float GroundHeight(float x, float z) => 300;
        public bool IsWalkable(float x, float z) => true;
        public PathResult FindPath(Vector3 from, Vector3 to) => new([from, to]);
        public bool AwaitsMesh(float x, float z) => unloaded;
        public Vector2 Slide(Vector3 from, Vector2 step, float radius) => Vector2.Zero;
    }
}
