using System.Numerics;

namespace Meitou.Game.Host.Cameras;

/// <summary>
/// Conservative sampled camera boom policy. The scene adapter must distinguish
/// a verified miss from missing geometry. Parallel rays approximate clearance
/// around the eye; they are not a continuous swept sphere or a proof of safety
/// between poses. The live host must not install this as a complete scene query
/// until collision coverage, streaming and interior cutaways are validated.
/// </summary>
internal static class AshlandsCameraClearance
{
    internal enum Status : byte { Unavailable, Clear, Hit }
    internal readonly record struct RayResult(Status State, float Distance)
    {
        internal static RayResult Clear => new(Status.Clear, 0);
        internal static RayResult Unavailable => default;
        internal static RayResult Hit(float distance) => new(Status.Hit, distance);
    }

    internal static float? Resolve(Vector3 anchor, Vector3 requestedEye,
        Func<Vector3, Vector3, float, RayResult> trace, float radius = 3f, float margin = 2f)
    {
        if (!Finite(anchor) || !Finite(requestedEye) || !float.IsFinite(radius)
            || !float.IsFinite(margin) || radius < 0 || margin < 0) return null;
        var delta = requestedEye - anchor;
        float length = delta.Length();
        if (!float.IsFinite(length) || length <= .01f) return null;
        var direction = delta / length;
        var up = MathF.Abs(Vector3.Dot(direction, Vector3.UnitY)) > .98f
            ? Vector3.UnitX : Vector3.UnitY;
        var side = Vector3.Normalize(Vector3.Cross(direction, up));
        var vertical = Vector3.Normalize(Vector3.Cross(side, direction));

        // Use central and eight surrounding rays. The scene adapter owns
        // readiness and any self-geometry exclusions for the actor.
        Vector3[] offsets =
        [
            Vector3.Zero,
            side * radius, -side * radius, vertical * radius, -vertical * radius,
            (side + vertical) * radius * .70710678f,
            (side - vertical) * radius * .70710678f,
            (-side + vertical) * radius * .70710678f,
            (-side - vertical) * radius * .70710678f,
        ];
        float allowed = length;
        foreach (var offset in offsets)
        {
            var result = trace(anchor + offset, direction, length);
            if (result.State == Status.Clear) continue;
            if (result.State != Status.Hit || !float.IsFinite(result.Distance)
                || result.Distance < 0 || result.Distance > length) return null;
            allowed = MathF.Min(allowed, result.Distance - margin);
        }
        return allowed > .01f ? allowed : null;
    }

    static bool Finite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
