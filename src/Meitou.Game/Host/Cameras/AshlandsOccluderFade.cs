namespace Meitou.Game.Host.Cameras;

/// <summary>
/// Render-only opacity intent for objects confirmed between the displayed camera
/// and the controlled actor. A scene adapter must supply stable instance IDs,
/// depth-tested occluders, complete query status and eligibility (no terrain,
/// actor, UI or unrelated objects). This does not alter collision, pathfinding,
/// object materials globally, or interactability. Renderer integration pending.
/// </summary>
internal sealed class AshlandsOccluderFade
{
    internal readonly record struct Scope(long Epoch, long Actor);
    internal readonly record struct Occluder(string InstanceId, bool Eligible);
    const float MinOpacity = .25f;
    const float FadeOutSeconds = .15f, RestoreSeconds = .25f;
    const int MaxOccluders = 32;
    readonly Dictionary<string, float> _opacity = new(StringComparer.Ordinal);
    Scope? _scope;

    internal IReadOnlyDictionary<string, float> Update(Scope? scope, bool complete,
        IEnumerable<Occluder> hits, float dt)
    {
        if (_scope != scope)
        {
            _opacity.Clear();
            _scope = scope;
        }
        if (scope is null) return Snapshot();
        dt = float.IsFinite(dt) ? Math.Clamp(dt, 0f, .1f) : 0f;
        var desired = complete
            ? hits.Where(h => h.Eligible && !string.IsNullOrWhiteSpace(h.InstanceId))
                .Select(h => h.InstanceId).Distinct(StringComparer.Ordinal)
                .OrderBy(id => id, StringComparer.Ordinal).Take(MaxOccluders)
                .ToHashSet(StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in _opacity.Keys.ToArray())
        {
            if (desired.Contains(id)) continue;
            float next = Math.Min(1f, _opacity[id] + dt * (1f - MinOpacity) / RestoreSeconds);
            if (next >= .9999f) _opacity.Remove(id);
            else _opacity[id] = next;
        }
        foreach (var id in desired)
        {
            if (!_opacity.TryGetValue(id, out float previous))
            {
                if (_opacity.Count >= MaxOccluders) continue;
                previous = 1f;
            }
            float next = Math.Max(MinOpacity, previous - dt * (1f - MinOpacity) / FadeOutSeconds);
            if (next < 1f) _opacity[id] = next;
        }
        return Snapshot();
    }

    // All samples must have answered in the supported static query domain.
    // An empty answer is a miss only in that domain, never proof of a clear scene.
    internal static HashSet<string>? CollectStaticHits(System.Numerics.Vector3 eye,
        IReadOnlyList<System.Numerics.Vector3> targets,
        Func<System.Numerics.Vector3, System.Numerics.Vector3, string[]?> query)
    {
        if (targets.Count == 0 || targets.Count > 3) return null;
        var hits = new HashSet<string>(StringComparer.Ordinal);
        foreach (var target in targets)
        {
            var answer = query(eye, target);
            if (answer is null) return null;
            foreach (var id in answer)
                if (!string.IsNullOrWhiteSpace(id)) hits.Add(id);
        }
        return hits;
    }

    // A frame consumer cannot mutate or retain a reference to the live map.
    IReadOnlyDictionary<string, float> Snapshot() =>
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, float>(
            new Dictionary<string, float>(_opacity, StringComparer.Ordinal));
}
