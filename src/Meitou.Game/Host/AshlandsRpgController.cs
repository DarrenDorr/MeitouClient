using System.Numerics;
using Meitou.Game.Host.Cameras;
using Meitou.Game.Host.Input;
using Meitou.Simulation;

namespace Meitou.Game.Host;

/// <summary>
/// Local-session coordinator. The window must supply an explicit mode, safe
/// UI/focus state, one selected actor and a geometry clearance provider.
/// No automatic window attachment or unvalidated camera fallback.
/// </summary>
internal sealed class AshlandsRpgController
{
    internal readonly record struct Frame(bool Requested, bool Eligible, CharacterId? Actor,
        bool OtherCtrlChord = false);

    readonly WorldSession _session;
    readonly Func<Frame> _frame;
    readonly Func<Vector3, Vector3, float?> _clearance;
    readonly AshlandsRpgInput _input = new();
    readonly AshlandsOrbitCamera _orbit = new();

    CharacterId? _owned;
    long _epoch;
    long _sequence;
    bool _prepared;
    bool _disposed;

    internal AshlandsRpgController(WorldSession session, Func<Frame> frame,
        Func<Vector3, Vector3, float?> clearance)
    {
        _session = session;
        _frame = frame;
        _clearance = clearance;
        _epoch = session.Epoch;
        _sequence = session.World.AshlandsLastInputSequence;
    }

    static AshlandsRpgInput.ActorScope Scope(long epoch, CharacterId actor) =>
        new(epoch, ((long)(uint)actor.Generation << 32) | (uint)actor.Slot);

    bool Eligible(Frame f) =>
        !_disposed && _epoch == _session.Epoch && f.Requested && f.Eligible
        && f.Actor is { IsNone: false } && !_session.Simulation.IsPaused
        && _session.World.Settings.Server is null
        && _session.World.Players.Seats.Count == 1
        && !_session.CurrentSnapshot.Rules.ForceCameraLeash && _session.Camera.Bounds is null;

    internal AshlandsRpgInput.Route Route(TickInput raw)
    {
        _prepared = false;
        var f = _frame();
        bool eligible = Eligible(f);
        if (!eligible || _owned != f.Actor) Release();
        return _input.Update(raw, f.Requested, eligible,
            eligible && f.Actor is { } actor ? Scope(_epoch, actor) : null,
            otherCtrlChord: f.OtherCtrlChord);
    }

    internal CameraState? Pose(AshlandsRpgInput.Route route)
    {
        var f = _frame();
        if (!Eligible(f) || f.Actor is not { } actor || !route.Capture
            || route.Owner != Scope(_epoch, actor)
            || !_session.World.Characters.TryResolveNext(actor, out int slot))
        {
            Release();
            return null;
        }

        // The foot position is authoritative. A provisional world-unit torso
        // offset is used until the window provides a rendered skeletal anchor.
        var anchor = _session.World.Characters.Previous[slot].Position + new Vector3(0, 25, 0);
        if (_owned != actor)
        {
            var native = _session.Camera.Current;
            _orbit.Reset(native.Yaw, .2f, 120f);
        }
        _orbit.Input(route.Look, route.Wheel);
        if (!_session.World.TryAcquireAshlands(_epoch, actor))
        {
            Release();
            _input.Suspend();
            return null;
        }
        _owned = actor;
        _prepared = true;
        // Camera obstruction is not an actor eligibility failure. If the current
        // orbit ray has no verified safe pose, the rig restores its native view.
        // Keep the manual lease so the player can back out or turn to an exit.
        return _orbit.TryPose(anchor, _clearance, out var pose, maxExtension: 8f) ? pose : null;
    }

    internal void Apply(AshlandsRpgInput.Route route)
    {
        var f = _frame();
        if (!_prepared || !Eligible(f) || _owned is not { } actor
            || f.Actor != actor || route.Owner != Scope(_epoch, actor))
        {
            Release();
            _session.Camera.EndAshlands();
            return;
        }

        // Direction must match the view actually displayed, even when the orbit
        // is unavailable and the native view is temporarily used.
        var move = _session.Camera.IsAshlands ? _orbit.WorldMove(route.Move)
            : AshlandsOrbitCamera.WorldMoveAtYaw(route.Move, _session.Camera.Current.Yaw);
        var result = _session.World.ApplyAshlandsMovement(_epoch, actor,
            ++_sequence, new Vector2(move.X, move.Z), route.Sprint, route.ToggleWalk, route.ToggleSneak);
        if (result == World.AshlandsMoveResult.Rejected)
        {
            Release();
            _session.Camera.EndAshlands();
            _input.Suspend();
        }
        _prepared = false;
    }

    /// <summary>
    /// Required at frame boundaries even if no control tick was owed (e.g. loading,
    /// focus lost, modal window). Do not touch the world from an OS input callback.
    /// </summary>
    internal void Refresh()
    {
        var f = _frame();
        if (!Eligible(f) || (_owned is not null && _owned != f.Actor))
        {
            Release();
            _session.Camera.EndAshlands();
            // Force neutral re-arm on the next eligible control tick.
            _input.Suspend();
        }
    }

    internal void SuspendForSave()
    {
        Release();
        _input.Suspend();
        _session.Camera.EndAshlands();
    }

    internal void Detach()
    {
        Release();
        _disposed = true;
        _session.Camera.EndAshlands();
    }

    void Release()
    {
        _prepared = false;
        if (_owned is not { } actor) return;
        // Never resolve an old generation against a newly loaded world.
        if (_epoch == _session.Epoch
            && !_session.World.ReleaseAshlands(_epoch, actor))
            throw new InvalidOperationException("RPG ownership release failed at session boundary");
        _owned = null;
    }
}
