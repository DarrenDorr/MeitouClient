using Meitou.Game.Host.Cameras;
using Fade = Meitou.Game.Host.Cameras.AshlandsOccluderFade;

namespace Meitou.Tests.Input;

public sealed class AshlandsOccluderFadeTests
{
    static readonly Fade.Scope Actor = new(1, 2);
    [Fact]
    public void Only_confirmed_eligible_instance_fades_and_restores()
    {
        var fade = new AshlandsOccluderFade();
        var hits = new[] { new Fade.Occluder("box-1", true), new Fade.Occluder("wall-2", false) };
        var first = fade.Update(Actor, true, hits, .1f);
        Assert.InRange(first["box-1"], .49f, .51f);
        Assert.False(first.ContainsKey("wall-2"));
        var second = fade.Update(Actor, true, hits, .1f);
        Assert.Equal(.25f, second["box-1"]);
        Assert.InRange(first["box-1"], .49f, .51f);
        for (int i = 0; i < 2; i++) fade.Update(Actor, true, [], .1f);
        Assert.Empty(fade.Update(Actor, true, [], .1f));
    }

    [Fact]
    public void Unknown_geometry_does_not_create_new_transparency()
    {
        var fade = new AshlandsOccluderFade();
        Assert.Empty(fade.Update(Actor, false, [new("crate", true)], .1f));
    }

    [Fact]
    public void Actor_world_or_mode_change_clears_previous_visual_overrides()
    {
        var fade = new AshlandsOccluderFade();
        Assert.NotEmpty(fade.Update(Actor, true, [new("crate", true)], .1f));
        Assert.Empty(fade.Update(new Fade.Scope(2, 2), true, [], 0));
        Assert.NotEmpty(fade.Update(Actor, true, [new("crate", true)], .1f));
        Assert.Empty(fade.Update(null, true, [], 0));
    }

    [Fact]
    public void Multiple_hits_are_deduplicated_and_bounded()
    {
        var fade = new AshlandsOccluderFade();
        var hits = Enumerable.Range(0, 100).Select(i => new Fade.Occluder($"object-{i:D3}", true));
        Assert.Equal(32, fade.Update(Actor, true, hits.Concat(hits), .1f).Count);
    }
}
