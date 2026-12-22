#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Actions.Events;
using Content.Shared.Alert;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.ActionBlocker;

/// <summary>
/// What an action or an alert requires of its user, in <see cref="ActionComponent"/> and <see cref="AlertPrototype"/>.
/// </summary>
[TestOf(typeof(SharedActionsSystem))]
[TestOf(typeof(AlertsSystem))]
public sealed class ActionRequirementsTest : GameTest
{
    private const string Prefix = "RequirementsTest";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Prefix}Default
  components:
  - type: Action
  - type: TargetAction
    checkCanAccess: false
    range: 0

- type: entity
  parent: {Prefix}Default
  id: {Prefix}Conscious
  components:
  - type: Action
    requires: Conscious

- type: entity
  parent: {Prefix}Default
  id: {Prefix}None
  components:
  - type: Action
    requires: None

- type: entity
  parent: {Prefix}Default
  id: {Prefix}Ignoring
  components:
  - type: Action
    ignoring: Restrained

- type: alert
  id: {Prefix}Default
  icons: []
  name: test
  description: test
  clickEvent: !type:RequirementsTestAlertEvent

- type: alert
  id: {Prefix}Conscious
  icons: []
  name: test
  description: test
  clickEvent: !type:RequirementsTestAlertEvent
  requires: Conscious

- type: alert
  id: {Prefix}None
  icons: []
  name: test
  description: test
  clickEvent: !type:RequirementsTestAlertEvent
  requires: None

- type: alert
  id: {Prefix}Ignoring
  icons: []
  name: test
  description: test
  clickEvent: !type:RequirementsTestAlertEvent
  ignoring: Restrained
";

    public override PoolSettings PoolSettings => new() { Connected = false };

    [SidedDependency(Side.Server)] private AlertsSystem _alerts = default!;
    [SidedDependency(Side.Server)] private SharedActionsSystem _actions = default!;

    [Test]
    [TestCase("Default", MobCondition.None, true)]
    [TestCase("Default", MobCondition.Restrained, false)]
    [TestCase("Default", MobCondition.Incapacitated, false)]
    [TestCase("Default", MobCondition.Unconscious, false)]
    [TestCase("Conscious", MobCondition.None, true)]
    [TestCase("Conscious", MobCondition.Restrained, true)]
    [TestCase("Conscious", MobCondition.Incapacitated, true)]
    [TestCase("Conscious", MobCondition.Unconscious, false)]
    [TestCase("None", MobCondition.None, true)]
    [TestCase("None", MobCondition.Restrained, true)]
    [TestCase("None", MobCondition.Incapacitated, true)]
    [TestCase("None", MobCondition.Unconscious, true)]
    [TestCase("Ignoring", MobCondition.None, true)]
    [TestCase("Ignoring", MobCondition.Restrained, true)]
    [TestCase("Ignoring", MobCondition.Incapacitated, false)]
    [TestCase("Ignoring", MobCondition.Unconscious, false)]
    public async Task ActionRequirements(string kind, MobCondition condition, bool allowed)
    {
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.Spawn();
            var target = SEntMan.Spawn();
            var action = SEntMan.Spawn(Prefix + kind);
            SEntMan.EnsureComponent<TestCapabilitySourceComponent>(user).Adds = condition;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(CanUse(user, action), Is.EqualTo(allowed), "action");
                Assert.That(CanUseOn(user, action, target), Is.EqualTo(allowed), "action with a target");
                Assert.That(_alerts.ActivateAlert(user, SProtoMan.Index<AlertPrototype>(Prefix + kind)), Is.EqualTo(allowed), "alert");
            }

            // Only actions that interact ask the target.
            SEntMan.EnsureComponent<TestCapabilitySourceComponent>(target).Vetoes = MobCapability.Interact;
            Assert.That(CanUseOn(user, action, target), Is.EqualTo(allowed && kind is "Conscious" or "None"));

            SEntMan.DeleteEntity(user);
            SEntMan.DeleteEntity(target);
            SEntMan.DeleteEntity(action);
        });
    }

    private bool CanUse(EntityUid user, EntityUid action)
    {
        var ev = new ActionValidateEvent { User = user, Input = new RequestPerformActionEvent(SEntMan.GetNetEntity(action)) };
        SEntMan.EventBus.RaiseLocalEvent(action, ref ev);
        return !ev.Invalid;
    }

    private bool CanUseOn(EntityUid user, EntityUid action, EntityUid target)
    {
        return _actions.ValidateEntityTarget(user, target, (action, SEntMan.EnsureComponent<EntityTargetActionComponent>(action)));
    }
}

public sealed partial class RequirementsTestAlertEvent : BaseAlertEvent;

public sealed class RequirementsTestAlertSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<TestCapabilitySourceComponent, RequirementsTestAlertEvent>(OnClick);
    }

    private void OnClick(Entity<TestCapabilitySourceComponent> ent, ref RequirementsTestAlertEvent args)
    {
        args.Handled = true;
    }
}
