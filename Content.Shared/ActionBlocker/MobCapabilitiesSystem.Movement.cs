using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Robust.Shared.Timing;

namespace Content.Shared.ActionBlocker;

public sealed partial class MobCapabilitiesSystem
{
    [Dependency] private IGameTiming _timing = default!;

    [Dependency] private EntityQuery<InputMoverComponent> _moverQuery = default!;

    /// <summary>
    /// Whether a mover can move. This is the one stored answer, because it is read every tick for every moving mob.
    /// </summary>
    public bool CanMove(EntityUid uid, InputMoverComponent? component = null)
    {
        return _moverQuery.Resolve(uid, ref component, false) && component.CanMove;
    }

    /// <summary>
    /// Stores whether a mover can move. Call this whenever something starts or stops blocking <see cref="MobCapability.Move"/>.
    /// </summary>
    public bool UpdateCanMove(EntityUid uid, InputMoverComponent? component = null)
    {
        if (!_moverQuery.Resolve(uid, ref component, false))
            return false;

        // The server's answer comes with the state, and other components may still hold old values.
        if (_timing.ApplyingState && !IsClientSide(uid))
            return component.CanMove;

        var canMove = CanPerform(uid, MobCapability.Move);
        if (component.CanMove != canMove)
        {
            component.CanMove = canMove;
            Dirty(uid, component);
        }

        var ev = new CanMoveUpdatedEvent(canMove);
        RaiseLocalEvent(uid, ref ev);
        return canMove;
    }
}
