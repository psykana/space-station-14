namespace Content.Shared.ActionBlocker;

/// <summary>
/// Raised on an entity to ask what is wrong with it and whether it may do <see cref="Required"/>.
/// Handlers must not change anything or show popups.
/// </summary>
[ByRefEvent]
public record struct MobActionAttemptEvent
{
    public readonly EntityUid User;

    /// <summary>
    /// The act, or <see cref="MobCapability.None"/> if only the conditions are asked for. Test this before cancelling.
    /// </summary>
    public readonly MobCapability Required;

    public readonly EntityUid? Target;
    public readonly EntityUid? Used;

    internal MobCondition Conditions;
    internal MobCapability Granted;
    internal MobCapability Revoked;
    internal bool Cancelled;
    internal string? CancelReason;

    // Only the wording of the condition that will explain the failure is kept.
    private readonly MobCondition _worded;
    private MobCondition _reasonFor;
    private LocId? _reason;

    internal MobActionAttemptEvent(EntityUid user,
        MobCapability required,
        EntityUid? target,
        EntityUid? used,
        MobCondition worded)
    {
        User = user;
        Required = required;
        Target = target;
        Used = used;
        _worded = worded;
    }

    /// <summary>
    /// Declares something that is true of the user, whatever they are trying to do.
    /// </summary>
    /// <param name="reason">Replaces the default text of the condition.</param>
    public void Add(IComponent source, MobCondition condition, LocId? reason = null)
    {
        if (IsStopping(source))
            return;

        Conditions |= condition;

        if (reason == null)
            return;

        var first = MobCapabilitiesSystem.GetFirst(condition & _worded);
        if (first == MobCondition.None || _reasonFor != MobCondition.None && _reasonFor <= first)
            return;

        _reasonFor = first;
        _reason = reason;
    }

    /// <summary>
    /// Gives a capability that the user lacks by default.
    /// </summary>
    public void Grant(IComponent source, MobCapability capability)
    {
        if (!IsStopping(source))
            Granted |= capability;
    }

    /// <summary>
    /// Takes a capability away. Beats <see cref="Grant"/>.
    /// </summary>
    public void Revoke(IComponent source, MobCapability capability)
    {
        if (!IsStopping(source))
            Revoked |= capability;
    }

    /// <summary>
    /// Refuses this act. No caller can ignore it.
    /// </summary>
    /// <param name="reason">Finished text for the user.</param>
    public void Cancel(IComponent source, string? reason = null)
    {
        if (IsStopping(source))
            return;

        Cancelled = true;
        CancelReason ??= reason;
    }

    internal readonly LocId? GetReason(MobCondition condition)
    {
        return _reasonFor == condition ? _reason : null;
    }

    private static bool IsStopping(IComponent source)
    {
        return source.LifeStage >= ComponentLifeStage.Stopping;
    }
}

/// <summary>
/// Raised on the target of an act and on the item used for it, after the user turned out to be able to do it.
/// Handlers must not change anything or show popups.
/// </summary>
[ByRefEvent]
public record struct MobActionTargetAttemptEvent
{
    public readonly EntityUid User;

    /// <summary>
    /// The act. Test this before cancelling.
    /// </summary>
    public readonly MobCapability Required;

    public readonly EntityUid? Target;
    public readonly EntityUid? Used;

    internal bool Cancelled;
    internal string? CancelReason;

    internal MobActionTargetAttemptEvent(EntityUid user, MobCapability required, EntityUid? target, EntityUid? used)
    {
        User = user;
        Required = required;
        Target = target;
        Used = used;
    }

    /// <summary>
    /// Refuses this act. No caller can ignore it.
    /// </summary>
    /// <param name="reason">Finished text for the user.</param>
    public void Cancel(string? reason = null)
    {
        Cancelled = true;
        CancelReason ??= reason;
    }
}
