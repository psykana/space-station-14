using Content.Shared.Emoting;
using Content.Shared.Hands;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Pointing;
using Content.Shared.Pulling.Events;
using Content.Shared.Speech;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Containers;

namespace Content.Shared.ActionBlocker;

/// <summary>
/// The consumer side of the bookkeeper: everything <see cref="ActionBlockerSystem"/> used to answer.
/// </summary>
public sealed partial class MobCapabilitiesSystem
{
    [Dependency] private SharedContainerSystem _container = default!;

    [Dependency] private EntityQuery<ComplexInteractionComponent> _complexQuery = default!;
    [Dependency] private EntityQuery<InputMoverComponent> _moverQuery = default!;

    /// <summary>
    /// Whether <paramref name="user"/> has every capability in <see cref="InteractionRequirements.Required"/>, on
    /// <paramref name="target"/> and with <paramref name="used"/> if given.
    /// </summary>
    public bool CanPerform(EntityUid user,
        in InteractionRequirements req,
        EntityUid? target = null,
        EntityUid? used = null)
    {
        return CanPerform(user, req, target, used, out _);
    }

    /// <inheritdoc cref="CanPerform(EntityUid, in InteractionRequirements, EntityUid?, EntityUid?)"/>
    /// <param name="reason">A localized explanation, if whatever blocked the action gave one.</param>
    public bool CanPerform(EntityUid user,
        in InteractionRequirements req,
        EntityUid? target,
        EntityUid? used,
        out string? reason)
    {
        return Perform(user, req, target, used, default, out reason);
    }

    /// <inheritdoc cref="CanPerform(EntityUid, in InteractionRequirements, EntityUid?, EntityUid?, out string?)"/>
    /// <param name="payload">Per-capability data the rules need, such as the weapon for an attack.</param>
    public bool CanPerform(EntityUid user,
        in InteractionRequirements req,
        EntityUid? target,
        EntityUid? used,
        in MobActionPayload payload,
        out string? reason)
    {
        return Perform(user, req, target, used, payload, out reason);
    }

    /// <summary>
    /// Whether the entity has the hands and wits for complex interactions. A mouse doesn't.
    /// </summary>
    public bool CanComplexInteract(EntityUid user)
    {
        return _complexQuery.HasComp(user);
    }

    /// <summary>
    /// The cached answer to whether the entity can move.
    /// </summary>
    public bool CanMove(EntityUid uid, InputMoverComponent? mover = null)
    {
        return _moverQuery.Resolve(uid, ref mover, false) && mover.CanMove;
    }

    /// <summary>
    /// Recomputes <see cref="CanMove"/>. Callers are sources of movement blocking whose state changed.
    /// </summary>
    /// <remarks>
    /// Does nothing while the client applies server state. The mover's own state carries the server's answer, and the
    /// mob's other components may still hold old values, so recomputing could replace it with a wrong one (MOV-3).
    /// </remarks>
    public bool UpdateCanMove(EntityUid uid, InputMoverComponent? mover = null)
    {
        if (!_moverQuery.Resolve(uid, ref mover, false))
            return false;

        // A client-side entity has no server state to wait for.
        if (_timing.ApplyingState && !IsClientSide(uid))
            return mover.CanMove;

        var canMove = !IsBlocked(uid, MobCapability.Move);
        if (canMove)
        {
            var ev = new UpdateCanMoveEvent(uid);
            RaiseLocalEvent(uid, ev);
            canMove = !ev.Cancelled;
        }

        if (mover.CanMove != canMove)
            Dirty(uid, mover);

        mover.CanMove = canMove;
        var updatedEv = new CanMoveUpdatedEvent(canMove);
        RaiseLocalEvent(uid, ref updatedEv);
        return canMove;
    }

    /// <summary>
    /// <see cref="CanPerform(EntityUid, in InteractionRequirements, EntityUid?, EntityUid?)"/> for
    /// <see cref="MobCapability.StandUp"/>. The legacy event carries data back out (autostand, a message), so the caller
    /// supplies it.
    /// </summary>
    public bool CanStandUp(EntityUid uid, ref StandUpAttemptEvent ev)
    {
        var req = new InteractionRequirements { Required = MobCapability.StandUp };

        if (!CheckSelf(uid, req, out _))
        {
            ev.Cancelled = true;
            return false;
        }

        RaiseLocalEvent(uid, ref ev);
        if (ev.Cancelled)
            return false;

        if (!CheckRules(uid, req.Required, null, null, default, out _))
        {
            ev.Cancelled = true;
            return false;
        }

        return true;
    }

    private bool Perform(EntityUid user,
        in InteractionRequirements req,
        EntityUid? target,
        EntityUid? used,
        in MobActionPayload payload,
        out string? reason)
    {
        if (Check(user, req, target, used, payload, out reason))
            return true;

        // An unconscious mind gets no feedback, whichever step failed (RSN-7).
        if (reason != null && IsUnconscious(user, req.Ignoring))
            reason = null;

        return false;
    }

    private bool Check(EntityUid user,
        in InteractionRequirements req,
        EntityUid? target,
        EntityUid? used,
        in MobActionPayload payload,
        out string? reason)
    {
        reason = null;

        if ((req.Required & MobCapability.Move) != 0)
        {
            // Move is a cache: use CanMove (MOV-5).
            Log.Error($"{nameof(CanPerform)} does not support {MobCapability.Move}.");
            return false;
        }

        if (!CheckSelf(user, req, out reason))
            return false;

        // Sources that haven't migrated yet still cancel their attempt events.
        if (!RaiseLegacyAttempts(user, req.Required, target, used, payload))
            return false;

        return CheckRules(user, req.Required, target, used, payload, out reason);
    }

    /// <summary>
    /// What the entity itself can do: its capabilities, then its conditions from the cache. A missing capability is
    /// more basic than any condition, so it explains the failure first (CP-1, CP-2).
    /// </summary>
    private bool CheckSelf(EntityUid user, in InteractionRequirements req, out string? reason)
    {
        reason = null;

        var missing = req.Required & GetPropertyBlocked(user);
        if (missing != MobCapability.None)
        {
            reason = GetLackingReason(missing);
            return false;
        }

        if (IsBlocked(user, req.Required, req.Ignoring))
        {
            if (TryGetBlockedReason(user, req.Required, out var conditionReason, req.Ignoring))
                reason = conditionReason;

            return false;
        }

        return true;
    }

    /// <summary>
    /// Whether the user is still unconscious once <paramref name="ignoring"/> is forgiven.
    /// </summary>
    private bool IsUnconscious(EntityUid user, MobCondition ignoring)
    {
        return _query.TryComp(user, out var comp) &&
               (Effective(comp.Declared, ignoring) & MobCondition.Unconscious) != 0;
    }

    /// <summary>
    /// The reason for a missing capability names its lowest missing bit (RSN-6).
    /// </summary>
    private string GetLackingReason(MobCapability missing)
    {
        var lowest = (MobCapability) ((uint) missing & (~(uint) missing + 1));
        return Loc.GetString($"mob-capability-lacking-{lowest.ToString().ToLowerInvariant()}");
    }

    /// <summary>
    /// The capabilities this kind of creature lacks, whatever its conditions. Read at query time: they change rarely.
    /// </summary>
    private MobCapability GetPropertyBlocked(EntityUid user)
    {
        return _complexQuery.HasComp(user) ? MobCapability.None : MobCapability.Complex;
    }

    /// <summary>
    /// Rules about this user and target, then things that can't be acted on at all.
    /// </summary>
    private bool CheckRules(EntityUid user,
        MobCapability required,
        EntityUid? target,
        EntityUid? used,
        in MobActionPayload payload,
        out string? reason)
    {
        reason = null;

        var ev = new MobActionAttemptEvent(user, required, target, used, payload);
        RaiseLocalEvent(user, ref ev);
        if (ev.Cancelled)
        {
            reason = ev.Reason;
            return false;
        }

        if (target != null && target != user && !TargetAllows(user, required, target.Value, used, payload, out reason))
            return false;

        if (used != null && (required & (MobCapability.UseHeld | MobCapability.Throw)) != 0 &&
            !TargetAllows(user, required, used.Value, used, payload, out reason))
        {
            return false;
        }

        return true;
    }

    private bool TargetAllows(EntityUid user,
        MobCapability required,
        EntityUid target,
        EntityUid? used,
        in MobActionPayload payload,
        out string? reason)
    {
        var ev = new MobActionTargetAttemptEvent(user, required, used, payload);
        RaiseLocalEvent(target, ref ev);
        reason = ev.Reason;
        return !ev.Cancelled;
    }

    /// <summary>
    /// Raises the typed attempt events that <see cref="ActionBlockerSystem"/> used to raise, once for each required
    /// capability that has one. Each goes once its last subscriber has moved to a source, rule or capability.
    /// </summary>
#pragma warning disable CS0618
    private bool RaiseLegacyAttempts(EntityUid user, MobCapability required, EntityUid? target, EntityUid? used, in MobActionPayload payload)
    {
        // The interaction check includes the consciousness check.
        if ((required & MobCapability.Interact) != 0)
        {
            if (!RaiseConsciousAttempt(user))
                return false;

            var ev = new InteractionAttemptEvent(user, target);
            RaiseLocalEvent(user, ref ev);
            if (ev.Cancelled)
                return false;

            if (target != null && target != user)
            {
                var targetEv = new GettingInteractedWithAttemptEvent(user, target);
                RaiseLocalEvent(target.Value, ref targetEv);
                if (targetEv.Cancelled)
                    return false;
            }
        }
        else if ((required & MobCapability.Conscious) != 0 && !RaiseConsciousAttempt(user))
        {
            return false;
        }

        if ((required & MobCapability.UseHeld) != 0 && used != null)
        {
            var ev = new UseAttemptEvent(user, used.Value);
            RaiseLocalEvent(user, ev);
            if (ev.Cancelled)
                return false;

            var usedEv = new GettingUsedAttemptEvent(user);
            RaiseLocalEvent(used.Value, usedEv);
            if (usedEv.Cancelled)
                return false;
        }

        if ((required & MobCapability.Pickup) != 0 && target != null)
        {
            var ev = new PickupAttemptEvent(user, target.Value, false);
            RaiseLocalEvent(user, ev);
            if (ev.Cancelled)
                return false;

            var itemEv = new GettingPickedUpAttemptEvent(user, target.Value, false);
            RaiseLocalEvent(target.Value, itemEv);
            if (itemEv.Cancelled)
                return false;
        }

        if ((required & MobCapability.Drop) != 0)
        {
            var ev = new DropAttemptEvent();
            RaiseLocalEvent(user, ev);
            if (ev.Cancelled)
                return false;
        }

        if ((required & MobCapability.Attack) != 0 && !RaiseAttackAttempts(user, target, payload))
            return false;

        if ((required & MobCapability.Throw) != 0 && used != null)
        {
            var ev = new ThrowAttemptEvent(user, used.Value);
            RaiseLocalEvent(user, ev);
            if (ev.Cancelled)
                return false;

            var itemEv = new ThrowItemAttemptEvent(user);
            RaiseLocalEvent(used.Value, ref itemEv);
            if (itemEv.Cancelled)
                return false;
        }

        if ((required & MobCapability.Speak) != 0)
        {
            // Raised broadcast too.
            var ev = new SpeakAttemptEvent(user);
            RaiseLocalEvent(user, ev, true);
            if (ev.Cancelled)
                return false;
        }

        if ((required & MobCapability.Emote) != 0)
        {
            // Raised broadcast too.
            var ev = new EmoteAttemptEvent(user);
            RaiseLocalEvent(user, ev, true);
            if (ev.Cancelled)
                return false;
        }

        if ((required & MobCapability.Point) != 0)
        {
            var ev = new PointAttemptEvent(user);
            RaiseLocalEvent(user, ref ev);
            if (ev.Cancelled)
                return false;
        }

        if ((required & MobCapability.Stand) != 0)
        {
            var ev = new StandAttemptEvent();
            RaiseLocalEvent(user, ev);
            if (ev.Cancelled)
                return false;
        }

        if ((required & MobCapability.Pull) != 0 && target != null)
        {
            // Raised broadcast too.
            var ev = new StartPullAttemptEvent(user, target.Value);
            RaiseLocalEvent(user, ev, true);
            if (ev.Cancelled)
                return false;
        }

        if ((required & MobCapability.ChangeDirection) != 0)
        {
            var ev = new ChangeDirectionAttemptEvent(user);
            RaiseLocalEvent(user, ev);
            if (ev.Cancelled)
                return false;
        }

        if ((required & MobCapability.StandUp) != 0)
        {
            // Callers that need the event's data use CanStandUp.
            var ev = new StandUpAttemptEvent();
            RaiseLocalEvent(user, ref ev);
            if (ev.Cancelled)
                return false;
        }

        if ((required & MobCapability.Down) != 0)
        {
            var ev = new DownAttemptEvent();
            RaiseLocalEvent(user, ev);
            if (ev.Cancelled)
                return false;
        }

        return true;
    }

#pragma warning restore CS0618

    private bool RaiseConsciousAttempt(EntityUid user)
    {
        var ev = new ConsciousAttemptEvent(user);
        RaiseLocalEvent(user, ref ev);
        return !ev.Cancelled;
    }

#pragma warning disable CS0618
    private bool RaiseAttackAttempts(EntityUid user, EntityUid? target, in MobActionPayload payload)
    {
        // If target is in a container can we attack
        if (target != null && _container.IsEntityInContainer(target.Value))
            return false;

        _container.TryGetOuterContainer(user, Transform(user), out var outerContainer);

        // If we're in a container can we attack the target.
        if (target != null && target != outerContainer?.Owner && _container.IsEntityInContainer(user))
        {
            var containerEv = new CanAttackFromContainerEvent(user, target);
            RaiseLocalEvent(user, containerEv);
            if (!containerEv.CanAttack)
                return false;
        }

        var ev = new AttackAttemptEvent(user, target, payload.Weapon, payload.Disarm);
        RaiseLocalEvent(user, ev);
        if (ev.Cancelled)
            return false;

        if (target == null)
            return true;

        var targetEv = new GettingAttackedAttemptEvent(user, payload.Weapon, payload.Disarm);
        RaiseLocalEvent(target.Value, ref targetEv);
        return !targetEv.Cancelled;
    }
#pragma warning restore CS0618
}
