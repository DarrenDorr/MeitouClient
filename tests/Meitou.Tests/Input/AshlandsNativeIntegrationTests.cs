using System.Numerics;
using Meitou.Game.Host;
using Meitou.Game.Host.Cameras;
using Meitou.Game.Host.Input;

namespace Meitou.Tests.Input;

public sealed class AshlandsNativeIntegrationTests
{
    [Fact]
    public void CapsLock_maps_from_window_and_keeps_existing_enum_numbers()
    {
        Assert.Equal(Key.CapsLock, KeyMap.Map(Silk.NET.Input.Key.CapsLock)!.Value);
        Assert.Equal((int)Key.KeypadSubtract + 1, (int)Key.CapsLock);
    }

    [Fact]
    public void Physical_capslock_edge_is_consumed_once()
    {
        var input = new InputState();
        var router = new AshlandsRpgInput();
        var actor = new AshlandsRpgInput.ActorScope(1, 2);
        router.Update(input.Consume(), true, true, actor);
        input.SetKey(Key.CapsLock, true);
        var first = router.Update(input.Consume(), true, true, actor);
        Assert.True(first.ToggleWalk);
        Assert.False(first.NativeInput.IsDown(Key.CapsLock));
        Assert.False(router.Update(input.Consume(), true, true, actor).ToggleWalk);
        input.SetKey(Key.CapsLock, false);
        router.Update(input.Consume(), true, true, actor);
        input.SetKey(Key.CapsLock, true);
        Assert.True(router.Update(input.Consume(), true, true, actor).ToggleWalk);
    }

    static CameraState Pose(Vector3 anchor)
    {
        var orbit = new AshlandsOrbitCamera();
        Assert.True(orbit.TryPose(anchor, (a,b) => Vector3.Distance(a,b), out var pose));
        return pose;
    }

    [Fact]
    public void Rpg_pose_bypasses_strategy_height_and_returns_to_original_native_state()
    {
        var rig = new CameraRig((x,z) => 0);
        rig.Place(new Vector2(12,34), 0, .5f, 200);
        var native = rig.Current;
        var pose = Pose(new Vector3(500,80,600));
        rig.UpdateAshlands(pose);
        Assert.True(rig.IsAshlands);
        Assert.Equal(pose, rig.Current);
        Assert.Equal(pose, rig.At(.5f));
        rig.EndAshlands();
        Assert.False(rig.IsAshlands);
        Assert.Equal(native, rig.Current);
    }

    [Fact]
    public void Unvalidated_transition_is_cut_not_blended_through_obstacles()
    {
        var rig = new CameraRig((x,z) => 0);
        rig.UpdateAshlands(Pose(new Vector3(1,2,3)));
        var second = Pose(new Vector3(100,200,300));
        rig.UpdateAshlands(second);
        Assert.Equal(second, rig.At(.5f));
    }

    [Fact]
    public void Explicit_native_placement_ends_rpg_ownership()
    {
        var rig = new CameraRig((x,z) => 0);
        rig.UpdateAshlands(Pose(new Vector3(1,2,3)));
        rig.Place(new Vector2(20,30), 0, .5f, 200);
        var placed = rig.Current;
        rig.EndAshlands();
        Assert.False(rig.IsAshlands);
        Assert.Equal(placed, rig.Current);
    }
}
