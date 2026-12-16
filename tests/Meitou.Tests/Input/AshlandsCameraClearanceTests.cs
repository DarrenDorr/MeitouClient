using System.Numerics;
using Meitou.Game.Host.Cameras;
using Meitou.Game.Host.Input;
using Clearance = Meitou.Game.Host.Cameras.AshlandsCameraClearance;

namespace Meitou.Tests.Input;

public sealed class AshlandsCameraClearanceTests
{
    [Fact]
    public void All_clear_rays_keep_requested_boom()
    {
        int rays = 0;
        var allowed = Clearance.Resolve(Vector3.Zero, new Vector3(0, 0, 100), (a, d, length) =>
        {
            rays++;
            Assert.Equal(Vector3.UnitZ, d);
            Assert.Equal(100f, length);
            return Clearance.RayResult.Clear;
        });
        Assert.Equal(9, rays);
        Assert.Equal(100f, allowed!.Value);
    }

    [Fact]
    public void Off_axis_obstruction_shortens_boom()
    {
        var allowed = Clearance.Resolve(Vector3.Zero, new Vector3(0, 0, 100),
            (a, _, _) => a == Vector3.Zero ? Clearance.RayResult.Clear : Clearance.RayResult.Hit(30));
        Assert.Equal(28f, allowed!.Value);
    }

    [Fact]
    public void Missing_geometry_on_one_ray_refuses_pose()
    {
        Assert.Null(Clearance.Resolve(Vector3.Zero, new Vector3(0, 0, 100),
            (a, _, _) => a == Vector3.Zero ? Clearance.RayResult.Clear : Clearance.RayResult.Unavailable));
    }

    [Fact]
    public void Near_pole_ray_basis_stays_finite()
    {
        var allowed = Clearance.Resolve(Vector3.Zero, new Vector3(0, 100, 0), (a, d, _) =>
        {
            Assert.True(float.IsFinite(a.X) && float.IsFinite(a.Y) && float.IsFinite(a.Z));
            Assert.Equal(Vector3.UnitY, d);
            Assert.InRange(a.Length(), 0f, 3.001f);
            return Clearance.RayResult.Clear;
        });
        Assert.Equal(100f, allowed!.Value);
    }

    [Fact]
    public void Hit_within_margin_refuses_pose()
    {
        Assert.Null(Clearance.Resolve(Vector3.Zero, new Vector3(0, 0, 100),
            (_, _, _) => Clearance.RayResult.Hit(1)));
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(101f)]
    [InlineData(float.NaN)]
    public void Invalid_hit_distance_refuses_pose(float hit)
    {
        Assert.Null(Clearance.Resolve(Vector3.Zero, new Vector3(0, 0, 100),
            (_, _, _) => Clearance.RayResult.Hit(hit)));
    }

    [Fact]
    public void Held_left_button_prevents_arming_until_released()
    {
        var router = new AshlandsRpgInput();
        var input = new InputState();
        var actor = new AshlandsRpgInput.ActorScope(1, 1);
        input.SetMouseButton(MouseButton.Left, true);
        Assert.False(router.Update(input.Consume(), true, true, actor).Capture);
        Assert.False(router.Update(input.Consume(), true, true, actor).Capture);
        input.SetMouseButton(MouseButton.Left, false);
        Assert.False(router.Update(input.Consume(), true, true, actor).Capture);
        Assert.True(router.Update(input.Consume(), true, true, actor).Capture);
    }
}
