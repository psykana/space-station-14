using Content.Shared.ActionBlocker;
using Content.Shared.Interaction.Components;
using Content.Shared.Movement.Components;

namespace Content.Shared.Interaction;

// TODO deduplicate with AdminFrozenComponent
/// <summary>
/// Handles <see cref="BlockMovementComponent"/>, which prevents various
/// kinds of movement and interactions when attached to an entity.
/// </summary>
public partial class SharedInteractionSystem
{
    [Dependency] private EntityQuery<RelayInputMoverComponent> _relayInputMoverQuery;

    [SubscribeLocalEvent]
    private void OnMobActionAttempt(Entity<BlockMovementComponent> ent, ref MobActionAttemptEvent args)
    {
        var blocked = MobCapability.ChangeDirection;

        if (ent.Comp.BlockInteraction)
            blocked |= MobCapability.Interact | MobCapability.Pickup | MobCapability.Drop;

        if (ent.Comp.BlockUse)
            blocked |= MobCapability.UseHeld;

        // Someone who relays their input moves something else.
        if (!_relayInputMoverQuery.TryComp(ent, out var relay) || relay.LifeStage >= ComponentLifeStage.Stopping)
            blocked |= MobCapability.Move;

        if ((args.Required & blocked) != 0)
            args.Cancel(ent.Comp);
    }

    [SubscribeLocalEvent]
    private void OnBlockingStartup(Entity<BlockMovementComponent> ent, ref ComponentStartup args)
    {
        _capabilities.UpdateCanMove(ent);
    }

    [SubscribeLocalEvent]
    private void OnBlockingRemove(Entity<BlockMovementComponent> ent, ref ComponentRemove args)
    {
        _capabilities.UpdateCanMove(ent);
    }
}
