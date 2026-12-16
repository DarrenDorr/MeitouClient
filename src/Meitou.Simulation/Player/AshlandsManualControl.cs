namespace Meitou.Simulation.Player;

/// <summary>
/// Serial simulation-side policy for an exclusive local RPG actor. This is transient
/// runtime state, not a save field or a replicated command. The caller must validate
/// the current world, local seat, physical state and actual task ownership. It must
/// apply transitions through native task/order lifecycles. Not wired into World yet.
/// </summary>
internal sealed class AshlandsManualControl
{
    internal readonly record struct Scope(long Epoch, CharacterId Actor);
    internal enum Intent : byte { None, Move, Interact, Attack }
    internal readonly record struct Request(long Sequence, Scope Scope, bool Enabled,
        bool Eligible, Intent Action);
    internal readonly record struct Transition(bool Accepted, Scope? Released,
        Scope? Acquired, bool PreemptCompeting, bool StopOwnedMove, Intent Action);

    Scope? _owner;
    long _lastSequence = -1;
    Intent _action;

    internal Scope? Owner => _owner;
    internal Intent CurrentAction => _action;

    // One instance belongs to one world/adapter lifetime. Sequence must be monotonic
    // across all actor changes within that lifetime. Stale epoch requests do nothing.
    internal Transition Apply(long currentEpoch, Request request)
    {
        if (request.Sequence < 0 || request.Sequence <= _lastSequence
            || request.Scope.Epoch != currentEpoch)
            return default;
        _lastSequence = request.Sequence;

        var requested = request.Enabled && request.Eligible && !request.Scope.Actor.IsNone
            ? (Scope?)request.Scope : null;
        var old = _owner;
        bool change = old != requested;
        var previousAction = _action;
        if (change)
        {
            _owner = requested;
            _action = Intent.None;
        }

        if (requested is null)
            return new(true, change ? old : null, null, false, false, Intent.None);

        // Acquiring direct control cancels incompatible native orders once, even if
        // idle. Repeating the same movement only refreshes its owned intent.
        bool replace = !change && request.Action != Intent.None
            && request.Action != previousAction && previousAction != Intent.None;
        bool stop = !change && previousAction == Intent.Move && request.Action == Intent.None;
        _action = request.Action;
        return new(true, change ? old : null, change ? requested : null,
            change || replace, stop, _action);
    }

    /// <summary>
    /// The actual chooser/dispatch adapter should consult this in addition to
    /// checking current body eligibility. No automatic resume while owned and idle.
    /// </summary>
    internal bool SuppressVoluntary(long epoch, CharacterId actor, bool bodyAllowsControl) =>
        bodyAllowsControl && _owner == new Scope(epoch, actor);

    // A world replacement disposes the old instance. Never apply a release to the
    // new world's reused slot; native cleanup must validate the released scope.
}
