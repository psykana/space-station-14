using Content.Shared.ActionBlocker;
using Content.Shared.Shuttles.BUIStates;
using Content.Shared.Shuttles.Components;
using Robust.Shared.Serialization;

namespace Content.Shared.Shuttles.Systems
{
    public abstract partial class SharedShuttleConsoleSystem : EntitySystem
    {
        [Dependency] protected MobCapabilitiesSystem Capabilities = default!;

        public override void Initialize()
        {
            base.Initialize();
            SubscribeLocalEvent<PilotComponent, ComponentStartup>(OnStartup);
            SubscribeLocalEvent<PilotComponent, ComponentShutdown>(HandlePilotShutdown);
        }

        [Serializable, NetSerializable]
        protected sealed class PilotComponentState : ComponentState
        {
            public NetEntity? Console { get; }

            public PilotComponentState(NetEntity? uid)
            {
                Console = uid;
            }
        }

        protected virtual void HandlePilotShutdown(EntityUid uid, PilotComponent component, ref ComponentShutdown args)
        {
            Capabilities.UpdateCanMove(uid);
        }

        private void OnStartup(EntityUid uid, PilotComponent component, ComponentStartup args)
        {
            Capabilities.UpdateCanMove(uid);
        }

        [SubscribeLocalEvent]
        private void OnMobActionAttempt(Entity<PilotComponent> ent, ref MobActionAttemptEvent args)
        {
            if (ent.Comp.Console != null)
                args.Add(ent.Comp, MobCondition.Immobilized);
        }
    }
}
