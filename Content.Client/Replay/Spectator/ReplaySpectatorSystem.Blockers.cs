using Content.Shared.ActionBlocker;
using Content.Shared.Movement.Pulling.Events;

namespace Content.Client.Replay.Spectator;

public sealed partial class ReplaySpectatorSystem
{
    [Dependency] private MobCapabilitiesSystem _capabilities = default!;

    private void InitializeBlockers()
    {
        // Block most interactions to avoid mispredicts
        // This **shouldn't** be required, but just in case.
        SubscribeLocalEvent<ReplaySpectatorComponent, PullAttemptEvent>(OnPullAttempt);
    }

    [SubscribeLocalEvent]
    private void OnMobActionAttempt(Entity<ReplaySpectatorComponent> ent, ref MobActionAttemptEvent args)
    {
        args.Add(ent.Comp, MobCondition.Incapacitated | MobCondition.Immobilized);
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<ReplaySpectatorComponent> ent, ref ComponentStartup args)
    {
        _capabilities.UpdateCanMove(ent);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<ReplaySpectatorComponent> ent, ref ComponentShutdown args)
    {
        _capabilities.UpdateCanMove(ent);
    }

    private void OnPullAttempt(EntityUid uid, ReplaySpectatorComponent component, PullAttemptEvent args)
    {
        args.Cancelled = true;
    }
}
