using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;

namespace Meitou.Simulation;

public sealed partial class World
{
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
        if (Players.Seats.Count != 1 || Players.Seat(0) is not { } local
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
