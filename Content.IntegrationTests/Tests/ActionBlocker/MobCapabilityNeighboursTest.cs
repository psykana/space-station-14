#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Zombies;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Components;
using Content.Shared.Buckle;
using Content.Shared.Gravity;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Pointing;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests.ActionBlocker;

/// <summary>
/// Systems that ask <see cref="MobCapabilitiesSystem"/> first and then have rules of their own.
/// </summary>
[TestOf(typeof(MobCapabilitiesSystem))]
public sealed class MobCapabilityNeighboursTest : GameTest
{
    private const string Mob = "MobHuman";

    public override PoolSettings PoolSettings => new() { Connected = false };

    [SidedDependency(Side.Server)] private InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private MobCapabilitiesSystem _capabilities = default!;
    [SidedDependency(Side.Server)] private PullingSystem _pulling = default!;
    [SidedDependency(Side.Server)] private SharedBuckleSystem _buckle = default!;
    [SidedDependency(Side.Server)] private SharedPointingSystem _pointing = default!;
    [SidedDependency(Side.Server)] private SleepingSystem _sleeping = default!;
    [SidedDependency(Side.Server)] private StandingStateSystem _standing = default!;
    [SidedDependency(Side.Server)] private ZombieSystem _zombie = default!;

    private TestCapabilitySourceComponent Source(EntityUid uid) => SEntMan.EnsureComponent<TestCapabilitySourceComponent>(uid);

    [Test]
    public async Task PointingAsksIfConscious()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnEntity(Mob, map.GridCoords);
            var other = SEntMan.SpawnEntity(Mob, map.GridCoords);
            Assert.That(CanPoint(mob));

            Source(mob).Adds = MobCondition.Incapacitated | MobCondition.Restrained;
            Assert.That(CanPoint(mob), "Someone awake can always point.");

            Source(mob).Adds = MobCondition.Unconscious;
            Assert.That(CanPoint(mob), Is.False);

            // A brain has a rule of its own.
            SEntMan.EnsureComponent<BrainComponent>(other);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_capabilities.CanPerform(other, MobCapability.Conscious));
                Assert.That(CanPoint(other), Is.False);
            }
        });

        bool CanPoint(EntityUid uid) => _pointing.CanPoint(uid, map.GridCoords, EntityUid.Invalid);
    }

    [Test]
    public async Task EquippingYourselfAsksToInteract()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnEntity(Mob, map.GridCoords);
            var other = SEntMan.SpawnEntity(Mob, map.GridCoords);
            var gloves = SEntMan.SpawnEntity("ClothingHandsGlovesColorBlack", map.GridCoords);
            Assert.That(_inventory.CanEquip(mob, gloves, "gloves", out _));

            Source(mob).Adds = MobCondition.Restrained;
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_inventory.CanEquip(mob, gloves, "gloves", out _), Is.False);
                Assert.That(_inventory.CanEquip(other, mob, gloves, "gloves", out _), "Others may dress someone cuffed.");
                Assert.That(_inventory.TryEquip(mob, gloves, "gloves", force: true), "Forced equips don't ask.");
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(_inventory.CanUnequip(mob, "gloves", out _), Is.False);
                Assert.That(_inventory.CanUnequip(other, mob, "gloves", out _), "Others may strip someone cuffed.");
            }

            Source(mob).Adds = MobCondition.None;
            Assert.That(_inventory.CanUnequip(mob, "gloves", out _));
        });
    }

    [Test]
    public async Task BuckledMobCannotPullItsChair()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnEntity(Mob, map.GridCoords);
            var chair = SEntMan.SpawnEntity("ChairOfficeDark", map.GridCoords);
            Assert.That(_pulling.CanPull(mob, chair));

            Source(mob).Adds = MobCondition.Restrained;
            Assert.That(_pulling.CanPull(mob, chair), Is.False);
            Source(mob).Adds = MobCondition.None;

            Assert.That(_buckle.TryBuckle(mob, mob, chair));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_capabilities.CanPerform(mob, MobCapability.Interact, chair));
                Assert.That(_pulling.CanPull(mob, chair), Is.False);
            }
        });
    }

    /// <summary>
    /// A zombie can't do complex things, but keeps the component that says what its species can do.
    /// </summary>
    [Test]
    public async Task ZombiesAreTooClumsy()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var mob = SEntMan.SpawnEntity(Mob, map.GridCoords);
            Assert.That(_capabilities.CanPerform(mob, MobCapability.Complex));

            _zombie.ZombifyEntity(mob);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.HasComponent<ComplexInteractionComponent>(mob));
                Assert.That(_capabilities.CanPerform(mob, MobCapability.Complex), Is.False);
            }
        });
    }

    /// <summary>
    /// Losing gravity ends a knockdown, even while asleep.
    /// </summary>
    [Test]
    public async Task WakingStandsUpWithoutKnockdown()
    {
        var map = await Pair.CreateTestMap();
        var mob = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            mob = SEntMan.SpawnEntity(Mob, map.GridCoords);
            _sleeping.TrySleeping(mob);
        });
        Assert.That(_standing.IsDown(mob), "It didn't fall asleep.");

        await Server.WaitPost(() =>
        {
            var ev = new WeightlessnessChangedEvent(true);
            SEntMan.EventBus.RaiseLocalEvent(mob, ref ev);
        });
        await Pair.RunTicksSync(5);

        await Server.WaitPost(() => _sleeping.TryWaking(mob, true));
        Assert.That(SEntMan.HasComponent<SleepingComponent>(mob), Is.False, "It didn't wake up.");
        await Pair.RunTicksSync(5);

        Assert.That(_standing.IsDown(mob), Is.False, "It didn't stand up.");
    }
}
