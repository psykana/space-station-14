using Content.Shared.Emoting;
using Content.Shared.Interaction.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Speech;
using Robust.Shared.Containers;

namespace Content.Shared.ActionBlocker;

/// <summary>
/// Decides whether an entity can do something: pick up an item, attack, speak, move.
/// Every check asks the entity's components what is true right now.
/// </summary>
public sealed partial class MobCapabilitiesSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;

    [Dependency] private EntityQuery<ComplexInteractionComponent> _complexQuery = default!;
    [Dependency] private EntityQuery<EmotingComponent> _emotingQuery = default!;
    [Dependency] private EntityQuery<SpeechComponent> _speechQuery = default!;

    /// <summary>
    /// How many checks may be nested, when a handler asks about another act or entity.
    /// </summary>
    private const int MaxDepth = 8;

    private static readonly MobCondition[] AllConditions = Enum.GetValues<MobCondition>();

    private int _depth;

    /// <summary>
    /// Whether an entity can do everything in <paramref name="required"/>.
    /// </summary>
    /// <param name="user">The entity that acts. It needs no component to be asked about.</param>
    /// <param name="target">What the act is done to.</param>
    /// <param name="used">The item it is done with: the weapon, the thrown item, the dragged entity.</param>
    /// <param name="ignoring">Conditions this act forgives. Nothing else is forgiven.</param>
    public bool CanPerform(EntityUid user,
        MobCapability required,
        EntityUid? target = null,
        EntityUid? used = null,
        MobCondition ignoring = MobCondition.None)
    {
        return Check(user, required, target, used, ignoring, false, out _);
    }

    /// <inheritdoc cref="CanPerform(EntityUid,MobCapability,EntityUid?,EntityUid?,MobCondition)"/>
    /// <param name="reason">Text for the user. Null if there is nothing to tell them.</param>
    public bool CanPerform(EntityUid user,
        MobCapability required,
        out string? reason,
        EntityUid? target = null,
        EntityUid? used = null,
        MobCondition ignoring = MobCondition.None)
    {
        return Check(user, required, target, used, ignoring, true, out reason);
    }

    /// <summary>
    /// What is wrong with an entity. To decide whether it can do something, use <c>CanPerform</c>.
    /// </summary>
    public MobCondition GetConditions(EntityUid uid)
    {
        var ev = new MobActionAttemptEvent(uid, MobCapability.None, null, null, MobCondition.None);
        RaiseLocalEvent(uid, ref ev);
        return ev.Conditions;
    }

    /// <summary>
    /// Whether an act fails because of the user's condition. For consumers that don't explain those,
    /// because being cuffed or stunned goes without saying.
    /// </summary>
    public bool IsBlockedByCondition(EntityUid user, MobCapability required)
    {
        return (GetBlocked(GetConditions(user)) & required) != 0;
    }

    /// <summary>
    /// The acts blocked by a set of conditions. This is the only place that says so.
    /// </summary>
    public static MobCapability GetBlocked(MobCondition conditions)
    {
        const MobCapability hands = MobCapability.Interact
                                    | MobCapability.UseHeld
                                    | MobCapability.Pickup
                                    | MobCapability.Drop;

        const MobCapability mind = hands
                                   | MobCapability.Conscious
                                   | MobCapability.Throw
                                   | MobCapability.Attack
                                   | MobCapability.Disarm
                                   | MobCapability.ChangeDirection
                                   | MobCapability.Move
                                   | MobCapability.Speak
                                   | MobCapability.Emote;

        var blocked = MobCapability.None;

        if ((conditions & MobCondition.Unconscious) != 0)
            blocked |= mind;

        if ((conditions & MobCondition.Incorporeal) != 0)
            blocked |= hands | MobCapability.Emote;

        if ((conditions & MobCondition.Incapacitated) != 0)
            blocked |= hands | MobCapability.Throw | MobCapability.Attack | MobCapability.ChangeDirection;

        if ((conditions & MobCondition.Restrained) != 0)
            blocked |= hands | MobCapability.Attack;

        if ((conditions & MobCondition.Immobilized) != 0)
            blocked |= MobCapability.Move;

        if ((conditions & MobCondition.Silenced) != 0)
            blocked |= MobCapability.Speak;

        return blocked;
    }

    /// <summary>
    /// The condition of a set that comes first in priority.
    /// </summary>
    internal static MobCondition GetFirst(MobCondition conditions)
    {
        var bits = (int) conditions;
        return (MobCondition) (bits & -bits);
    }

    private bool Check(EntityUid user,
        MobCapability required,
        EntityUid? target,
        EntityUid? used,
        MobCondition ignoring,
        bool explain,
        out string? reason)
    {
        reason = null;

        if (required == MobCapability.None)
        {
            Log.Error($"Asked whether {ToPrettyString(user)} can do nothing.\n{Environment.StackTrace}");
            return false;
        }

        if (_depth >= MaxDepth)
        {
            Log.Error($"Too many nested checks while asking for {required} on {ToPrettyString(user)}.\n{Environment.StackTrace}");
            return false;
        }

        _depth++;
        try
        {
            return CheckUser(user, required, target, used, ignoring, ref explain, out reason)
                   && CheckContainers(user, required, target)
                   && CheckOther(target, user, required, target, used, explain, out reason)
                   && (used == target || CheckOther(used, user, required, target, used, explain, out reason));
        }
        finally
        {
            _depth--;
        }
    }

    private bool CheckUser(EntityUid user,
        MobCapability required,
        EntityUid? target,
        EntityUid? used,
        MobCondition ignoring,
        ref bool explain,
        out string? reason)
    {
        reason = null;

        var worded = explain ? GetBlocking(required) & ~ignoring : MobCondition.None;
        var ev = new MobActionAttemptEvent(user, required, target, used, worded);
        RaiseLocalEvent(user, ref ev);

        var conditions = ev.Conditions & ~ignoring;
        var missing = GetMissing(user, required, ev.Granted, ev.Revoked);
        var blocked = (GetBlocked(conditions) & required) != 0;

        // An unconscious player is told nothing.
        if ((conditions & MobCondition.Unconscious) != 0)
            explain = false;

        if (missing == MobCapability.None && !blocked && !ev.Cancelled)
            return true;

        if (!explain)
            return false;

        if (missing != MobCapability.None)
        {
            reason = Loc.GetString($"mob-capability-lacking-{GetFirst(missing).ToString().ToLowerInvariant()}");
        }
        else if (blocked)
        {
            var first = GetFirst(conditions & worded);
            reason = Loc.GetString(ev.GetReason(first) ?? $"mob-condition-blocked-{first.ToString().ToLowerInvariant()}");
        }
        else
        {
            reason = ev.CancelReason;
        }

        return false;
    }

    /// <summary>
    /// Asks the target or the used item.
    /// </summary>
    private bool CheckOther(EntityUid? asked,
        EntityUid user,
        MobCapability required,
        EntityUid? target,
        EntityUid? used,
        bool explain,
        out string? reason)
    {
        reason = null;

        if (asked == null || asked == user)
            return true;

        var ev = new MobActionTargetAttemptEvent(user, required, target, used);
        RaiseLocalEvent(asked.Value, ref ev);

        if (!ev.Cancelled)
            return true;

        if (explain)
            reason = ev.CancelReason;

        return false;
    }

    /// <summary>
    /// Nobody can hit something inside a container. From inside one, you can hit only the outermost container.
    /// </summary>
    private bool CheckContainers(EntityUid user, MobCapability required, EntityUid? target)
    {
        if ((required & MobCapability.Attack) == 0 || target == null)
            return true;

        if (_container.IsEntityInContainer(target.Value))
            return false;

        if (!_container.IsEntityInContainer(user))
            return true;

        if (_container.TryGetOuterContainer(user, Transform(user), out var outer) && outer.Owner == target)
            return true;

        var ev = new CanAttackFromContainerEvent(user, target);
        RaiseLocalEvent(user, ev);
        return ev.CanAttack;
    }

    /// <summary>
    /// The required capabilities that the user doesn't have, whatever condition they are in.
    /// </summary>
    private MobCapability GetMissing(EntityUid user, MobCapability required, MobCapability granted, MobCapability revoked)
    {
        var missing = required & revoked;
        var unsure = required & ~granted & ~revoked;

        if ((unsure & MobCapability.Speak) != 0 && !(_speechQuery.TryComp(user, out var speech) && speech.Enabled))
            missing |= MobCapability.Speak;

        if ((unsure & MobCapability.Emote) != 0 && !(_emotingQuery.TryComp(user, out var emoting) && emoting.Enabled))
            missing |= MobCapability.Emote;

        if ((unsure & MobCapability.Complex) != 0 && !_complexQuery.HasComp(user))
            missing |= MobCapability.Complex;

        return missing;
    }

    /// <summary>
    /// The conditions that block any of the required capabilities.
    /// </summary>
    private static MobCondition GetBlocking(MobCapability required)
    {
        var blocking = MobCondition.None;
        foreach (var condition in AllConditions)
        {
            if ((GetBlocked(condition) & required) != 0)
                blocking |= condition;
        }

        return blocking;
    }

    private static MobCapability GetFirst(MobCapability capabilities)
    {
        var bits = (int) capabilities;
        return (MobCapability) (bits & -bits);
    }
}
