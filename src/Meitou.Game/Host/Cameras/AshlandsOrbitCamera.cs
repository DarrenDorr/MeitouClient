using System.Numerics;

namespace Meitou.Game.Host.Cameras;

/// <summary>
/// Third-person camera pose policy. Input units match TickInput (right/down pixels,
/// wheel away positive). All lengths are world units. The host supplies the actual
/// selected character's anchor and collision clearance; this class does not sample
/// terrain or infer floors. Not yet connected to the rendering host.
/// </summary>
internal sealed class AshlandsOrbitCamera
{
    internal const float PitchLimit = MathF.PI / 2 - .01f;
    internal const float MinBoom = 20f, MaxBoom = 300f;
    float _yaw, _pitch = .2f, _requestedBoom = 120f;
    float? _effectiveBoom;

    internal float RequestedBoom => _requestedBoom;

    internal void Reset(float yaw, float pitch, float distance)
    {
        _effectiveBoom = null;
        _yaw = Wrap(float.IsFinite(yaw) ? yaw : 0f);
        _pitch = Math.Clamp(float.IsFinite(pitch) ? pitch : .2f, -PitchLimit, PitchLimit);
        _requestedBoom = Math.Clamp(float.IsFinite(distance) ? distance : 120f, MinBoom, MaxBoom);
    }

    internal void Input(Vector2 mouse, float wheel)
    {
        _yaw = Wrap(_yaw - Finite(mouse.X, 500f) * .003f);
        _pitch = Math.Clamp(_pitch + Finite(mouse.Y, 500f) * .003f, -PitchLimit, PitchLimit);
        _requestedBoom = Math.Clamp(_requestedBoom * MathF.Pow(.85f, Finite(wheel, 8f)), MinBoom, MaxBoom);
    }

    /// <summary>
    /// Camera clearance is the maximum permitted boom along this exact anchor-to-eye ray.
    /// False means the host has no valid safe pose; it must not substitute an untested
    /// position or reuse a clearance from an earlier actor/floor/ray.
    /// </summary>
    internal bool TryPose(Vector3 anchor, Func<Vector3, Vector3, float?> clearance, out CameraState pose,
        float maxExtension = float.PositiveInfinity)
    {
        pose = default;
        if (!Finite(anchor)) { _effectiveBoom = null; return false; }
        var requestedEye = CameraState.EyeFor(anchor, _yaw, _pitch, _requestedBoom);
        if (!Finite(requestedEye) || float.IsNaN(maxExtension) || maxExtension < 0)
        { _effectiveBoom = null; return false; }
        var allowed = clearance(anchor, requestedEye);
        if (allowed is not float distance || !float.IsFinite(distance) || distance <= .01f)
        { _effectiveBoom = null; return false; }
        distance = Math.Min(distance, _requestedBoom);
        // Contract immediately to the newly validated bound. Extend only at the
        // recovery rate, always on the current ray, never through a stale pose.
        if (_effectiveBoom is float previous) distance = Math.Min(distance, previous + maxExtension);
        var eye = CameraState.EyeFor(anchor, _yaw, _pitch, distance);
        var look = anchor - eye;
        if (!Finite(look) || look.LengthSquared() < 1e-8f)
        { _effectiveBoom = null; return false; }
        _effectiveBoom = distance;
        pose = new CameraState(eye, Vector3.Normalize(look), Vector3.UnitY,
            anchor, _yaw, _pitch, distance, false);
        return true;
    }

    /// <summary>Horizontal movement uses heading, not pitch or obstruction-adjusted eye.</summary>
    internal Vector3 WorldMove(Vector2 intent) => WorldMoveAtYaw(intent, _yaw);

    internal static Vector3 WorldMoveAtYaw(Vector2 intent, float yaw)
    {
        if (!float.IsFinite(yaw)) return Vector3.Zero;
        if (!float.IsFinite(intent.X) || !float.IsFinite(intent.Y)) return Vector3.Zero;
        intent = Vector2.Clamp(intent, new Vector2(-1f), Vector2.One);
        if (intent.LengthSquared() > 1f) intent = Vector2.Normalize(intent);
        var forward = new Vector3(-MathF.Sin(yaw), 0f, -MathF.Cos(yaw));
        var right = new Vector3(MathF.Cos(yaw), 0f, -MathF.Sin(yaw));
        return right * intent.X + forward * intent.Y;
    }

    static float Finite(float v, float max) => float.IsFinite(v) ? Math.Clamp(v, -max, max) : 0f;
    static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    static float Wrap(float v) => MathF.IEEERemainder(v, 2f * MathF.PI);
}
