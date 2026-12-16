using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;

namespace Meitou.Simulation;

public sealed partial class World
{
    internal enum AshlandsMoveResult : byte { Rejected, Idle, Held, Started, Blocked }

    // Transient local-only state; the host supplies a strictly increasing input
    // sequence for this world's lifetime, not a render-frame number that resets.
    long _ashlandsInputSequence = -1;
    internal long AshlandsLastInputSequence => _ashlandsInputSequence;
    int _ashlandsStartingSlot = -1;
    bool _ashlandsWalk;
    Vector2 _ashlandsHeading;
    const float AshlandsLookAhead = 36f;
    const float AshlandsProbe = 4f;
    const float AshlandsHeightStep = 8f;
    const float AshlandsRecoveryReach = 12f;
    long _ashlandsProgressTick = -1;
    Vector2 _ashlandsProgressAt, _ashlandsProgressHeading;

    internal bool AshlandsPermitsMoveStart(int slot, in TaskRequest request) =>
        Characters.Phase == TablePhase.Inputs && _ashlandsStartingSlot == slot
        && AshlandsOwns(slot) && AshlandsSuppressChooser(slot)
        && request.Task == CharacterTask.GoTo && request.Row == TaskType.MoveCusOrdered
        && request.Source == TaskSource.AshlandsManual && !request.Forced
        && request.Goal is null;

    /// <summary>
    /// Apply a single camera-relative horizontal intent, already rotated to world
    /// coordinates by the host. No position teleport or direct velocity writes.
    /// The caller must settle tick-ahead before entering this transaction.
    /// A Started result means a task was submitted, NOT that a path was found.
    /// </summary>
    internal AshlandsMoveResult ApplyAshlandsMovement(long epoch, CharacterId actor,
        long sequence, Vector2 heading, bool sprint, bool toggleWalk, bool toggleSneak)
    {
        if (Characters.Phase != TablePhase.Outside || sequence < 0
            || sequence <= _ashlandsInputSequence
            || _ashlandsControl.Owner != new AshlandsManualControl.Scope(epoch, actor)
            || !float.IsFinite(heading.X) || !float.IsFinite(heading.Y)
            || !Characters.TryResolveNext(actor, out int slot) || !AshlandsOwns(slot))
            return AshlandsMoveResult.Rejected;

        _ashlandsInputSequence = sequence;
        Characters.BeginTick();
        Characters.Phase = TablePhase.Inputs;
        try
        {
            // The body may have changed since the host acquired the lease. Never
            // overwrite a forced task or a task whose provenance is not ours.
            if (!AshlandsSuppressChooser(slot) || !AshlandsInterruptible(actor, out _))
                return AshlandsMoveResult.Rejected;

            var cold = Characters.Cold(slot)!;
            ref var n = ref Characters.Next[slot];
            bool owned = cold.Running?.Source == TaskSource.AshlandsManual;
            if (!owned && (n.Task != (byte)CharacterTask.Idle || cold.Running is not null))
                return AshlandsMoveResult.Rejected;

            if (toggleWalk) _ashlandsWalk = !_ashlandsWalk;
            if (toggleSneak)
            {
                if (Orders.Has(cold, CharacterOrders.Sneak))
                {
                    cold.Orders &= ~CharacterOrders.Sneak;
                    if (cold.Medical is { } low) low.StayingLow = false;
                }
                else Orders.SneakOn(cold);
            }

            // The native speed caps still apply injury, load, water and stealth.
            byte mode = sprint ? SpeedMode.Free : _ashlandsWalk ? SpeedMode.Walk : SpeedMode.Run;
            heading = Vector2.Clamp(heading, -Vector2.One, Vector2.One);
            if (heading.LengthSquared() <= 1e-6f)
            {
                StopAshlandsOwnedMove(slot);
                ResetAshlandsProgress();
                return AshlandsMoveResult.Idle;
            }
            heading = Vector2.Normalize(heading);

            // A queued path is not proof of displacement. Retry on a shorter
            // corridor after a bounded no-progress interval; new input direction
            // is never held hostage by the preceding failed request.
            bool retry = AshlandsNeedsReplan(n.Position, heading);
            if (retry && owned)
            {
                StopAshlandsOwnedMove(slot);
                owned = false;
            }
            if (!TryAshlandsLocalTarget(n.Position, heading,
                cold.FootprintRadius > 0 ? cold.FootprintRadius : CombatTuning.DefaultFootprint, out var target,
                retry ? AshlandsRecoveryReach : AshlandsLookAhead))
            {
                StopAshlandsOwnedMove(slot);
                return AshlandsMoveResult.Blocked;
            }

            if (DestinationAccess.WalkRefused(this, slot, TaskType.MoveCusOrdered, target))
            {
                StopAshlandsOwnedMove(slot);
                return AshlandsMoveResult.Blocked;
            }

            // Keep an existing forward path until it needs extending. A turn
            // cancels the old owned path, so it cannot steer the character back.
            bool sameHeading = Vector2.Dot(_ashlandsHeading, heading) >= .995f;
            var position = new Vector2(n.Position.X, n.Position.Z);
            var remaining = n.Goal - position;
            var validated = new Vector2(target.X, target.Z) - position;
            bool shortened = Vector2.Dot(remaining, heading) > Vector2.Dot(validated, heading) + .1f
                || (remaining.LengthSquared() > 1e-6f && validated.LengthSquared() > 1e-6f
                    && Vector2.Dot(Vector2.Normalize(remaining), Vector2.Normalize(validated)) < .995f);
            if (owned && n.Task == (byte)CharacterTask.GoTo && sameHeading && !shortened
                && Vector2.Dot(remaining, heading) > AshlandsLookAhead * .5f
                && Vector2.DistanceSquared(remaining, validated) < 20f * 20f)
            {
                n.Mode = mode;
                return AshlandsMoveResult.Held;
            }

            // A short valid corridor must not be resubmitted every control tick
            // while the path worker is still answering. The watchdog above owns
            // bounded retries. A new heading always supersedes the old request.
            if (owned && sameHeading && !shortened
                && cold.PathRequest != 0
                && (n.Flags & (ushort)MoveFlags.Pending) != 0)
            {
                n.Mode = mode;
                return AshlandsMoveResult.Held;
            }
            if (owned && (!sameHeading || shortened)) StopAshlandsOwnedMove(slot);
            if (retry || !sameHeading) cold.GivenUpRetryTick = 0;
            _ashlandsStartingSlot = slot;
            StartResult started;
            try
            {
                started = TaskStart.Start(this, slot,
                    new TaskRequest(CharacterTask.GoTo, TaskType.MoveCusOrdered, TaskSource.AshlandsManual)
                    { Point = target, Mode = mode });
            }
            finally { _ashlandsStartingSlot = -1; }

            if (started != StartResult.Started)
            {
                StopAshlandsOwnedMove(slot);
                return AshlandsMoveResult.Blocked;
            }
            _ashlandsHeading = heading;
            return AshlandsMoveResult.Started;
        }
        finally
        {
            Characters.Phase = TablePhase.Outside;
            Characters.EndTick();
        }
    }

    // Walk the existing near-height surface in short samples, using the native
    // wall sweep and stand query. Do not choose a random neighbouring floor or
    // use unloaded-zone fallback. Native path service does the actual movement.
    internal bool TryAshlandsLocalTarget(Vector3 from, Vector2 heading, float radius, out Vector3 target,
        float reach = AshlandsLookAhead)
    {
        target = from;
        if (!float.IsFinite(from.X) || !float.IsFinite(from.Y) || !float.IsFinite(from.Z)
            || !float.IsFinite(heading.X) || !float.IsFinite(heading.Y)
            || heading.LengthSquared() < .99f || heading.LengthSquared() > 1.01f
            || !float.IsFinite(radius) || radius <= 0
            || !float.IsFinite(reach) || reach < AshlandsProbe || reach > AshlandsLookAhead
            || Walkability.AwaitsMesh(from.X, from.Z)) return false;

        // The native surface query can identify an inset point on the nearby
        // polygon when an actor is touching a furniture cutout. Permit a short
        // WALK back onto it only in the direction the player actually requested.
        // Deep/disconnected off-mesh positions remain a separate recovery case.
        if (!Walkability.IsOnSurface(from.X, from.Z, from.Y))
            return TryAshlandsEdgeExit(from, heading, radius, out target);

        var at = from;
        var lastVisible = from;
        for (float distance = 0; distance < reach; distance += AshlandsProbe)
        {
            var step = Walkability.Slide(at, heading * AshlandsProbe, radius);
            if (!float.IsFinite(step.X) || !float.IsFinite(step.Y)
                || step.LengthSquared() > AshlandsProbe * AshlandsProbe + .001f
                || Vector2.Dot(step, heading) <= .05f) break;
            float x = at.X + step.X, z = at.Z + step.Y;
            if (Walkability.AwaitsMesh(x, z)
                || !Walkability.TryStand(x, z, at.Y, out float y)
                || !float.IsFinite(y) || MathF.Abs(y - at.Y) > AshlandsHeightStep
                || !Walkability.IsOnSurface(x, z, y)) break;
            at = new Vector3(x, y, z);
            // A wall-slide corridor can bend around a corner. Keep the longest
            // directly visible prefix instead of rejecting every valid short step.
            if (!Walkability.LineOfSight(from, at)) break;
            lastVisible = at;
        }

        // WalkPath uses FinalArrive (1) for the final ordinary waypoint, not
        // ArriveRadius (10), which is used for corner/occupied-goal logic.
        // Keep valid short destinations in tight corridors; never reduce the
        // actor footprint or skip the native wall/height checks.
        if (Vector2.DistanceSquared(new(from.X, from.Z), new(lastVisible.X, lastVisible.Z))
            <= MovementSystem.FinalArrive * MovementSystem.FinalArrive) return false;
        target = lastVisible;
        return true;
    }

    bool TryAshlandsEdgeExit(Vector3 from, Vector2 heading, float radius, out Vector3 target)
    {
        target = from;
        if (!Walkability.IsWalkable(from.X, from.Z, from.Y)) return false;
        var point = Walkability.SurfacePoint(from, 2f);
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z)
            || MathF.Abs(point.Y - from.Y) > AshlandsHeightStep) return false;
        var step = new Vector2(point.X - from.X, point.Z - from.Z);
        float length = step.Length();
        if (length <= MovementSystem.FinalArrive || length > AshlandsRecoveryReach
            || Vector2.Dot(step / length, heading) < .7071f
            || Walkability.AwaitsMesh(point.X, point.Z)) return false;
        var swept = Walkability.Slide(from, step, radius);
        if (!float.IsFinite(swept.X) || !float.IsFinite(swept.Y)
            || Vector2.DistanceSquared(swept, step) > .0001f
            || !Walkability.TryStand(point.X, point.Z, from.Y, out float y)
            || !float.IsFinite(y) || MathF.Abs(y - from.Y) > AshlandsHeightStep
            || !Walkability.IsOnSurface(point.X, point.Z, y)) return false;
        // Native path request/door access and movement-step checks still apply.
        // No coordinate assignment or direct teleport.
        target = new Vector3(point.X, y, point.Z);
        return true;
    }

    void StopAshlandsOwnedMove(int slot)
    {
        var cold = Characters.Cold(slot)!;
        if (cold.Running?.Source == TaskSource.AshlandsManual
            && Characters.Next[slot].Task is (byte)CharacterTask.GoTo or (byte)CharacterTask.Idle
            && AshlandsSuppressChooser(slot))
            TaskStart.End(this, slot, TaskEnd.Stopped);
        _ashlandsHeading = Vector2.Zero;
    }

    bool AshlandsNeedsReplan(Vector3 position, Vector2 heading)
    {
        var at = new Vector2(position.X, position.Z);
        if (_ashlandsProgressTick < 0 || Vector2.Dot(_ashlandsProgressHeading, heading) < .995f
            || Vector2.DistanceSquared(at, _ashlandsProgressAt) >= 1.5f * 1.5f)
        {
            _ashlandsProgressTick = Tick;
            _ashlandsProgressAt = at;
            _ashlandsProgressHeading = heading;
            return false;
        }
        long interval = Math.Max(1, (long)MathF.Ceiling(.75f / TickSeconds));
        if (Tick - _ashlandsProgressTick < interval) return false;
        _ashlandsProgressTick = Tick;
        _ashlandsProgressAt = at;
        return true;
    }

    void ResetAshlandsProgress()
    {
        _ashlandsProgressTick = -1;
        _ashlandsProgressAt = _ashlandsProgressHeading = Vector2.Zero;
    }

    void ResetAshlandsMovement()
    {
        ResetAshlandsProgress();
        _ashlandsWalk = false;
        _ashlandsHeading = Vector2.Zero;
    }

    void HashAshlandsMovement(ref StateHasher h)
    {
        h.Add(_ashlandsInputSequence);
        h.Add(_ashlandsWalk ? 1 : 0);
        h.Add(_ashlandsHeading.X);
        h.Add(_ashlandsHeading.Y);
        h.Add(_ashlandsProgressTick);
        h.Add(_ashlandsProgressAt.X);
        h.Add(_ashlandsProgressAt.Y);
        h.Add(_ashlandsProgressHeading.X);
        h.Add(_ashlandsProgressHeading.Y);
    }
}
