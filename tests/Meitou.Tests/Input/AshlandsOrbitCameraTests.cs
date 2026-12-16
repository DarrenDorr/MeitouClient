using System.Numerics;
using Meitou.Game.Host.Cameras;

namespace Meitou.Tests.Input;

public sealed class AshlandsOrbitCameraTests
{
    static float? Clear(Vector3 a, Vector3 b) => Vector3.Distance(a, b);

    [Fact]
    public void Orbit_anchor_is_selected_actor_at_every_yaw_and_floor()
    {
        var camera = new AshlandsOrbitCamera();
        foreach (var anchor in new[] { new Vector3(100, 40, -50), new Vector3(100, 100, -50) })
        {
            for (int i = 0; i < 8; i++)
            {
                camera.Input(new Vector2(250, 0), 0);
                Assert.True(camera.TryPose(anchor, Clear, out var p));
                Assert.Equal(anchor, p.Target);
                Assert.InRange(Vector3.Dot(Vector3.Normalize(anchor - p.Eye), p.Forward), .9999f, 1.0001f);
            }
        }
    }

    [Fact]
    public void Mouse_right_turns_view_right_and_mouse_up_turns_view_up()
    {
        var camera = new AshlandsOrbitCamera();
        camera.Reset(0, 0, 100);
        camera.Input(new Vector2(100, -100), 0);
        Assert.True(camera.TryPose(Vector3.Zero, Clear, out var p));
        Assert.True(p.Forward.X > 0);
        Assert.True(p.Forward.Y > 0);
    }

    [Fact]
    public void Mouse_left_and_down_are_not_inverted()
    {
        var camera = new AshlandsOrbitCamera();
        camera.Reset(0, 0, 100);
        camera.Input(new Vector2(-100, 100), 0);
        Assert.True(camera.TryPose(Vector3.Zero, Clear, out var p));
        Assert.True(p.Forward.X < 0);
        Assert.True(p.Forward.Y < 0);
    }

    [Fact]
    public void Vertical_range_nearly_reaches_both_poles_without_singular_up()
    {
        var camera = new AshlandsOrbitCamera();
        for (int i = 0; i < 10; i++) camera.Input(new Vector2(0, -500), 0);
        Assert.True(camera.TryPose(Vector3.Zero, Clear, out var up));
        Assert.InRange(up.Forward.Y, .999f, .999999f);
        Assert.True(Vector3.Cross(up.Forward, up.Up).Length() > .001f);
        for (int i = 0; i < 10; i++) camera.Input(new Vector2(0, 500), 0);
        Assert.True(camera.TryPose(Vector3.Zero, Clear, out var down));
        Assert.InRange(down.Forward.Y, -.999999f, -.999f);
    }

    [Fact]
    public void Wheel_changes_requested_boom_and_wall_does_not_change_user_zoom()
    {
        var camera = new AshlandsOrbitCamera();
        camera.Reset(0, 0, 100);
        camera.Input(Vector2.Zero, 1);
        Assert.InRange(camera.RequestedBoom, 84.99f, 85.01f);
        Assert.True(camera.TryPose(Vector3.Zero, (_, _) => 10, out var close));
        Assert.Equal(10f, close.Distance);
        Assert.True(camera.TryPose(Vector3.Zero, Clear, out var open));
        Assert.InRange(open.Distance, 84.99f, 85.01f);
        camera.Input(Vector2.Zero, -1);
        Assert.InRange(camera.RequestedBoom, 99.99f, 100.01f);
    }

    [Fact]
    public void Missing_invalid_or_zero_clearance_never_becomes_a_valid_pose()
    {
        var camera = new AshlandsOrbitCamera();
        Assert.False(camera.TryPose(Vector3.Zero, (_, _) => null, out _));
        Assert.False(camera.TryPose(Vector3.Zero, (_, _) => 0, out _));
        Assert.False(camera.TryPose(Vector3.Zero, (_, _) => float.NaN, out _));
        Assert.False(camera.TryPose(new Vector3(float.NaN, 0, 0), Clear, out _));
    }

    [Fact]
    public void Movement_follows_horizontal_view_even_when_looking_up()
    {
        var camera = new AshlandsOrbitCamera();
        camera.Reset(-MathF.PI / 2, -AshlandsOrbitCamera.PitchLimit, 100);
        var forward = camera.WorldMove(Vector2.UnitY);
        Assert.InRange(forward.X, .9999f, 1.0001f);
        Assert.Equal(0f, forward.Y);
        Assert.InRange(MathF.Abs(forward.Z), 0f, .0001f);
        Assert.InRange(camera.WorldMove(Vector2.One).Length(), .9999f, 1.0001f);
    }

    [Fact]
    public void Nonfinite_input_cannot_poison_pose_or_movement()
    {
        var camera = new AshlandsOrbitCamera();
        camera.Reset(float.NaN, float.PositiveInfinity, float.NaN);
        camera.Input(new Vector2(float.NaN, float.PositiveInfinity), float.NaN);
        Assert.True(camera.TryPose(Vector3.Zero, Clear, out var pose));
        Assert.True(float.IsFinite(pose.Distance));
        Assert.Equal(Vector3.Zero, camera.WorldMove(new Vector2(float.NaN, 1)));
    }
}
