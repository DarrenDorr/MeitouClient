using Meitou.Game.Host.Cameras;
using Fade = Meitou.Game.Host.Cameras.AshlandsOccluderFade;

namespace Meitou.Tests.Input;

public sealed class AshlandsOccluderFadeTests
{
    static readonly Fade.Scope Actor = new(1, 2);

    [Fact]
    public void Visibility_samples_merge_exact_ids_and_deduplicate()
    {
        var eye = System.Numerics.Vector3.Zero;
        System.Numerics.Vector3[] targets = [new(0, 12, 50), new(0, 25, 50), new(0, 38, 50)];
        var hits = Fade.CollectStaticHits(eye, targets,
            (_, target) => target.Y < 30 ? ["box-1", "box-1", ""] : ["wall-2"]);
        Assert.NotNull(hits);
        Assert.Equal(2, hits!.Count);
        Assert.Contains("box-1", hits);
        Assert.Contains("wall-2", hits);
    }

    [Fact]
    public void One_unavailable_sample_discards_incomplete_batch()
    {
        System.Numerics.Vector3[] targets = [new(0, 12, 50), new(0, 25, 50)];
        Assert.Null(Fade.CollectStaticHits(System.Numerics.Vector3.Zero, targets,
            (_, target) => target.Y == 12 ? ["box-1"] : null));
    }

    [Fact]
    public void No_positive_hit_is_empty_only_for_supported_query_domain()
    {
        System.Numerics.Vector3[] targets = [new(0, 25, 50)];
        Assert.Empty(Fade.CollectStaticHits(System.Numerics.Vector3.Zero, targets, (_, _) => [])!);
        Assert.Null(Fade.CollectStaticHits(System.Numerics.Vector3.Zero, [], (_, _) => ["unused"]));
    }


    [Fact]
    public void Renderer_weight_only_affects_exact_eligible_placement()
    {
        var weights = new Dictionary<string, float> { ["crate-1"] = .25f };
        Assert.Equal(.2f, Meitou.Game.Rendering.Objects.WorldObjectRenderer.AshlandsDrawWeight(.8f, "crate-1", weights, true));
        Assert.Equal(.8f, Meitou.Game.Rendering.Objects.WorldObjectRenderer.AshlandsDrawWeight(.8f, "crate-2", weights, true));
        Assert.Equal(.8f, Meitou.Game.Rendering.Objects.WorldObjectRenderer.AshlandsDrawWeight(.8f, "crate-1", weights, false));
    }

    [Fact]
    public void Renderer_weight_rejects_nonfinite_and_clamps_invalid_opacity()
    {
        var weights = new Dictionary<string, float> { ["crate"] = float.NaN };
        Assert.Equal(1f, Meitou.Game.Rendering.Objects.WorldObjectRenderer.AshlandsDrawWeight(1f, "crate", weights, true));
        weights["crate"] = -1;
        Assert.Equal(.25f, Meitou.Game.Rendering.Objects.WorldObjectRenderer.AshlandsDrawWeight(1f, "crate", weights, true));
        weights["crate"] = 2;
        Assert.Equal(1f, Meitou.Game.Rendering.Objects.WorldObjectRenderer.AshlandsDrawWeight(1f, "crate", weights, true));
    }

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
