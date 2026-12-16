using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;

namespace Meitou.Simulation;

public sealed partial class World
{
    readonly AshlandsManualControl _ashlandsControl = new();
    long _ashlandsSequence;
    long? _ashlandsEpoch;

    internal AshlandsManualControl.Scope? AshlandsOwner => _ashlandsControl.Owner;

    /// <summary>Acquire idle manual ownership after the local session settles tick-ahead.
    /// This first slice does not issue movement or accept interaction/combat intents.</summary>
    internal bool TryAcquireAshlands(long epoch, CharacterId actor)
    {
        if (Characters.Phase != TablePhase.Outside || Settings.Server is not null
            || Players.Seats.Count != 1 || epoch < 0
            || (_ashlandsEpoch is long bound && bound != epoch)) return false;
        var scope = new AshlandsManualControl.Scope(epoch, actor);
        if (_ashlandsControl.Owner == scope) return AshlandsInterruptible(actor, out _);
        // The host must explicitly release an old scope before selecting a new actor.
        if (_ashlandsControl.Owner is not null || !TryAshlandsInterrupt(actor)) return false;
        var result = _ashlandsControl.Apply(epoch, new(++_ashlandsSequence, scope, true, true,
            AshlandsManualControl.Intent.None));
        if (result.Accepted) _ashlandsEpoch = epoch;
        return result.Accepted;
    }

    internal bool ReleaseAshlands(long epoch, CharacterId actor)
    {
        if (Characters.Phase != TablePhase.Outside) return false;
        var scope = new AshlandsManualControl.Scope(epoch, actor);
        if (_ashlandsControl.Owner != scope) return false;
        var result = _ashlandsControl.Apply(epoch, new(++_ashlandsSequence, scope, false, false,
            AshlandsManualControl.Intent.None));
        if (Characters.TryResolveNext(actor, out int slot) && Characters.Cold(slot) is { } cold)
            DecisionSystem.Request(cold);
        return result.Accepted;
    }

    // Pure own-slot read. Body orders must continue to progress; regular task starts
    // are still rejected while the actor belongs to the lease.
    internal bool AshlandsOwns(int slot)
    {
        if (_ashlandsControl.Owner is not { } owner || owner.Actor.Slot != slot
            || Settings.Server is not null || Players.Seats.Count != 1) return false;
        return Characters.TryResolveNext(owner.Actor, out int resolved) && resolved == slot
            && Characters.Cold(slot) is { IsPlayer: true, DiedTick: < 0 } cold
            && Players.Seat(0) is { } local && Players.OfCharacter(cold) == local.Faction;
    }

    internal bool AshlandsSuppressChooser(int slot)
    {
        if (!AshlandsOwns(slot)) return false;
        var cold = Characters.Cold(slot)!;
        return PlayerSideHold.Free(cold) && !DecisionSystem.Down(cold)
            && cold.InSomething == default && cold.Carrying.IsNone
            && !BodyOrders.Stumbles(cold, Tick)
            && !cold.OrderQueue.Any(o => o.Interrupts || o.Forced)
            && cold.Running?.Row is not (TaskType.GetUp or TaskType.GetOutOfBed
                or TaskType.Aoeu or TaskType.StumbleTaskForced);
    }

    internal static bool AshlandsBodyRow(TaskType row) =>
        row is TaskType.GetUp or TaskType.GetOutOfBed or TaskType.Aoeu or TaskType.StumbleTaskForced;

    void HashAshlands(ref StateHasher h)
    {
        if (_ashlandsEpoch is not long epoch) return;
        h.Add(epoch);
        h.Add(_ashlandsSequence);
        h.Add(_ashlandsControl.Owner.HasValue ? 1 : 0);
        if (_ashlandsControl.Owner is not { } owner) return;
        h.Add(owner.Actor.Slot);
        h.Add(owner.Actor.Generation);
    }

    /// <summary>
    /// First native preemption primitive for local RPG acquisition. The session must
    /// settle tick-ahead, validate its epoch and local single-player mode, and call
    /// this once for a fresh acquisition, never once per frame or key release.
    /// Does not establish the ongoing manual lease, nor block future AI decisions.
    /// </summary>
    internal bool TryAshlandsInterrupt(CharacterId actor)
    {
        if (Characters.Phase != TablePhase.Outside && Characters.Phase != TablePhase.Inputs)
            return false;
        if (!AshlandsInterruptible(actor, out _)) return false;
        if (Characters.Phase == TablePhase.Inputs) return InterruptAshlands(actor);

        // Same outside-tick transaction as GiveOrder, after the session has settled.
        Characters.BeginTick();
        Characters.Phase = TablePhase.Inputs;
        try { return InterruptAshlands(actor); }
        finally
        {
            Characters.Phase = TablePhase.Outside;
            Characters.EndTick();
        }
    }

    bool InterruptAshlands(CharacterId actor)
    {
        if (!AshlandsInterruptible(actor, out int slot)) return false;
        PlayerOrders.Stop(this, slot, Characters.Cold(slot)!);
        return true;
    }

    bool AshlandsInterruptible(CharacterId actor, out int slot)
    {
        slot = -1;
        if (Settings.Server is not null || Players.Seats.Count != 1 || Players.Seat(0) is not { } local
            || !Characters.TryResolveNext(actor, out slot)
            || Characters.Cold(slot) is not { IsPlayer: true } cold
            || Players.OfCharacter(cold) != local.Faction
            || cold.DiedTick >= 0 || cold.IsImprisoned || cold.InSomething != default
            || !cold.CarriedBy.IsNone || !cold.Carrying.IsNone
            || cold.Medical is { Incapacitated: true } || DecisionSystem.Down(cold)
            || BodyOrders.Stumbles(cold, Tick)
            || cold.OrderQueue.Any(order => order.Forced || order.Interrupts))
            return false;

        // Do not stop engine-owned or unknown body tasks. A later adapter must
        // distinguish more task kinds explicitly before widening this allowlist.
        if (cold.Running is { } running)
            return running.Source != TaskSource.Npc
                && running.Row is not (TaskType.GetUp or TaskType.GetOutOfBed
                    or TaskType.Aoeu or TaskType.StumbleTaskForced);
        var task = (CharacterTask)Characters.Next[slot].Task;
        return task is CharacterTask.Idle or CharacterTask.GoTo;
    }
}
