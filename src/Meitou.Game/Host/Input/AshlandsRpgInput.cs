using System.Numerics;

namespace Meitou.Game.Host.Input;

/// <summary>
/// M10-A candidate: one physical control tick, one owner of movement and camera input.
/// This policy is not connected to the live host yet. UI must receive the original events,
/// before this policy, and the native gameplay resolver must receive only NativeInput.
/// </summary>
internal sealed class AshlandsRpgInput
{
    internal readonly record struct ActorScope(long World, long Actor);

    internal readonly record struct Route(
        TickInput NativeInput, ActorScope? Owner, ActorScope? ReleaseOwnedMove,
        Vector2 Move, bool Sprint, bool ToggleSneak, bool ToggleWalk,
        Vector2 Look, float Wheel, bool Capture);

    static readonly Key[] OwnedKeys =
    [
        Key.W, Key.A, Key.S, Key.D, Key.LeftShift, Key.RightShift,
        Key.LeftControl, Key.RightControl, Key.CapsLock,
    ];

    ActorScope? _owner;
    bool _armed;
    bool _drainNative;
    bool _wasRpg;

    /// <summary>
    /// CapsLock comes from the native key snapshot; optional edges are retained for
    /// synthetic adapters. Ctrl chords must be classified by the host before routing.
    /// ReleaseOwnedMove identifies the OLD owner, never a newly selected character.
    /// </summary>
    internal Route Update(TickInput raw, bool rpg, bool eligible, ActorScope? selected,
        bool capsDown = false, bool capsPressed = false, bool otherCtrlChord = false)
    {
        capsDown |= raw.IsDown(Key.CapsLock);
        capsPressed |= raw.WasPressed(Key.CapsLock);
        var requested = rpg && eligible ? selected : null;
        ActorScope? release = null;
        if (_owner != requested)
        {
            release = _owner;
            _owner = requested;
            _armed = false;
        }

        bool neutral = !OwnedKeys.Any(k => raw.IsDown(k) || raw.WasPressed(k))
            && !Enum.GetValues<MouseButton>().Any(button => raw.IsDown(button) || raw.WasPressed(button))
            && !capsDown && !capsPressed;

        if (rpg)
        {
            _wasRpg = true;
            _drainNative = true;
            // RPG reserves its movement controls even when suspended. The UI event path
            // remains untouched. E and combat buttons are not captured in this slice.
            var native = WithoutRpgControls(raw);
            if (_owner is null)
                return Idle(native, null, release);
            if (!_armed)
            {
                _armed = neutral;
                return Idle(native, _owner, release);
            }

            float x = (raw.IsDown(Key.D) ? 1 : 0) - (raw.IsDown(Key.A) ? 1 : 0);
            float y = (raw.IsDown(Key.W) ? 1 : 0) - (raw.IsDown(Key.S) ? 1 : 0);
            var move = new Vector2(x, y);
            if (move.LengthSquared() > 1) move = Vector2.Normalize(move);
            bool ctrlEdge = raw.WasPressed(Key.LeftControl) || raw.WasPressed(Key.RightControl);
            // If both Ctrl keys are involved, require one fresh single-key press;
            // pressing the second while the first is held must not toggle again.
            bool ctrlOverlap = raw.IsDown(Key.LeftControl) && raw.IsDown(Key.RightControl);
            bool sneak = ctrlEdge && !ctrlOverlap && !otherCtrlChord;
            return new(native, _owner, release, move,
                raw.IsDown(Key.LeftShift) || raw.IsDown(Key.RightShift),
                sneak, capsPressed, new Vector2(Finite(raw.MouseDelta.X, 500),
                Finite(raw.MouseDelta.Y, 500)), Finite(raw.Wheel, 8), true);
        }

        // The first neutral frame after leaving RPG is swallowed too, including any
        // accumulated mouse delta. Fresh RTS input resumes on the following tick.
        if (_wasRpg) { _wasRpg = false; _drainNative = true; }
        if (_drainNative)
        {
            if (neutral) _drainNative = false;
            return Idle(WithoutRpgControls(raw), null, release);
        }
        return Idle(raw, null, release);
    }

    // A frame boundary cannot prove that physical keys are neutral. Retain the
    // RTS drain latch until an actual input tick confirms their release.
    internal void Suspend()
    {
        _owner = null;
        _armed = false;
    }

    static Route Idle(TickInput native, ActorScope? owner, ActorScope? release) =>
        new(native, owner, release, Vector2.Zero, false, false, false, Vector2.Zero, 0, false);

    static float Finite(float value, float limit) =>
        float.IsFinite(value) ? Math.Clamp(value, -limit, limit) : 0;

    static TickInput WithoutRpgControls(TickInput raw)
    {
        // Never modify the shared raw tick or TickInput.None.
        var filtered = new TickInput { MousePosition = raw.MousePosition };
        Array.Copy(raw.KeyDown, filtered.KeyDown, raw.KeyDown.Length);
        Array.Copy(raw.KeyPressed, filtered.KeyPressed, raw.KeyPressed.Length);
        Array.Copy(raw.KeyReleased, filtered.KeyReleased, raw.KeyReleased.Length);
        Array.Copy(raw.ButtonDown, filtered.ButtonDown, raw.ButtonDown.Length);
        Array.Copy(raw.ButtonPressed, filtered.ButtonPressed, raw.ButtonPressed.Length);
        Array.Copy(raw.ButtonReleased, filtered.ButtonReleased, raw.ButtonReleased.Length);
        foreach (var key in OwnedKeys)
        {
            int i = (int)key;
            filtered.KeyDown[i] = filtered.KeyPressed[i] = filtered.KeyReleased[i] = false;
        }
        int middle = (int)MouseButton.Middle;
        filtered.ButtonDown[middle] = filtered.ButtonPressed[middle] = filtered.ButtonReleased[middle] = false;
        // Delta and wheel deliberately stay zero: the RPG camera owns both.
        return filtered;
    }
}
