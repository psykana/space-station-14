using Content.Shared.ActionBlocker;

namespace Content.Shared.Puppet;

// TODO deduplicate with BlockMovementComponent
public abstract partial class SharedVentriloquistPuppetSystem : EntitySystem
{
    [Dependency] private MobCapabilitiesSystem _capabilities = default!;

    [SubscribeLocalEvent]
    private void OnMobActionAttempt(Entity<VentriloquistPuppetComponent> ent, ref MobActionAttemptEvent args)
    {
        args.Add(ent.Comp, MobCondition.Incapacitated | MobCondition.Immobilized);

        if ((args.Required & MobCapability.Emote) != 0)
            args.Cancel(ent.Comp);
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<VentriloquistPuppetComponent> ent, ref ComponentStartup args)
    {
        _capabilities.UpdateCanMove(ent);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<VentriloquistPuppetComponent> ent, ref ComponentShutdown args)
    {
        _capabilities.UpdateCanMove(ent);
    }
}
