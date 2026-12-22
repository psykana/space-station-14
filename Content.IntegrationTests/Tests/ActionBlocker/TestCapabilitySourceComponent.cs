#nullable enable
using Content.Shared.ActionBlocker;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests.ActionBlocker;

/// <summary>
/// Says whatever a test wants about the entity it is on.
/// </summary>
[RegisterComponent]
public sealed partial class TestCapabilitySourceComponent : Component
{
    public MobCondition Adds;
    public LocId? AddReason;
    public MobCapability Grants;
    public MobCapability Revokes;

    /// <summary>
    /// Acts this entity refuses, as the user.
    /// </summary>
    public MobCapability Cancels;

    /// <summary>
    /// Acts this entity refuses, as the target or the used item.
    /// </summary>
    public MobCapability Vetoes;

    public string? CancelReason;

    /// <summary>
    /// Another entity that must be able to interact before this one can.
    /// </summary>
    public EntityUid? Depends;

    /// <summary>
    /// How often this entity was asked, as the user and as the target or used item.
    /// </summary>
    public int AskedAsUser;
    public int AskedAsTarget;
}

public sealed partial class TestCapabilitySourceSystem : EntitySystem
{
    [Dependency] private MobCapabilitiesSystem _capabilities = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<TestCapabilitySourceComponent, MobActionAttemptEvent>(OnAttempt);
        SubscribeLocalEvent<TestCapabilitySourceComponent, MobActionTargetAttemptEvent>(OnTargetAttempt);
    }

    private void OnAttempt(Entity<TestCapabilitySourceComponent> ent, ref MobActionAttemptEvent args)
    {
        var comp = ent.Comp;
        comp.AskedAsUser++;

        args.Add(comp, comp.Adds, comp.AddReason);
        args.Grant(comp, comp.Grants);
        args.Revoke(comp, comp.Revokes);

        if ((args.Required & comp.Cancels) != 0)
            args.Cancel(comp, comp.CancelReason);

        if ((args.Required & MobCapability.Interact) != 0
            && comp.Depends is { } other
            && !_capabilities.CanPerform(other, MobCapability.Interact))
        {
            args.Cancel(comp);
        }
    }

    private void OnTargetAttempt(Entity<TestCapabilitySourceComponent> ent, ref MobActionTargetAttemptEvent args)
    {
        ent.Comp.AskedAsTarget++;

        if ((args.Required & ent.Comp.Vetoes) != 0)
            args.Cancel(ent.Comp.CancelReason);
    }
}
