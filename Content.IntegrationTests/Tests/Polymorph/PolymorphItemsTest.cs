#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Polymorph.Systems;
using Content.Shared.Administration;
using Content.Shared.Disposal.Unit;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Polymorph;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.Polymorph;

/// <summary>
/// Changing form isn't something a mob does, so what the mob can't do has no say in where its items end up.
/// </summary>
[TestOf(typeof(PolymorphSystem))]
public sealed class PolymorphItemsTest : GameTest
{
    public enum State
    {
        Frozen,
        InDisposals,
        Dead,
    }

    private static readonly EntProtoId Human = "MobHuman";
    private static readonly EntProtoId Held = "Crowbar";
    private static readonly EntProtoId Worn = "ClothingHeadHatFez";
    private const string WornSlot = "head";

    private static readonly ProtoId<PolymorphPrototype> KeepsItems = "WizardForcedMonkey";
    private static readonly ProtoId<PolymorphPrototype> TransfersItems = "ArtifactMonkey";
    private static readonly ProtoId<PolymorphPrototype> DropsItems = "WizardForcedSkeleton";

    [SidedDependency(Side.Server)] private InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private PolymorphSystem _polymorph = default!;
    [SidedDependency(Side.Server)] private SharedContainerSystem _container = default!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = default!;

    private (EntityUid Held, EntityUid Worn) GiveItems(EntityUid mob)
    {
        var held = SEntMan.SpawnAtPosition(Held, TestMap!.GridCoords);
        var worn = SEntMan.SpawnAtPosition(Worn, TestMap.GridCoords);
        Assert.That(_hands.TryPickupAnyHand(mob, held));
        Assert.That(_inventory.TryEquip(mob, worn, WornSlot, force: true));
        return (held, worn);
    }

    private void SetState(EntityUid mob, State state)
    {
        switch (state)
        {
            case State.Frozen:
                SEntMan.EnsureComponent<AdminFrozenComponent>(mob);
                break;
            case State.InDisposals:
                SEntMan.EnsureComponent<BeingDisposedComponent>(mob);
                break;
            case State.Dead:
                _mobState.ChangeMobState(mob, MobState.Dead);
                break;
        }
    }

    [Test, Description("The old form is deleted, but not the items on it.")]
    public async Task RevertKeepsItems([Values] State state, [Values] bool transfers)
    {
        await CreateTestMap();

        var human = EntityUid.Invalid;
        var monkey = EntityUid.Invalid;
        (EntityUid Held, EntityUid Worn) items = default;
        await Server.WaitAssertion(() =>
        {
            human = SEntMan.SpawnAtPosition(Human, TestMap!.GridCoords);
            monkey = _polymorph.PolymorphEntity(human, transfers ? TransfersItems : KeepsItems)!.Value;
            items = GiveItems(monkey);
            SetState(monkey, state);

            Assert.That(_polymorph.Revert(monkey), Is.EqualTo(human));
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.Deleted(monkey));
                Assert.That(SEntMan.Deleted(items.Held), Is.False, "The held item was deleted.");
                Assert.That(SEntMan.Deleted(items.Worn), Is.False, "The worn item was deleted.");
                Assert.That(_hands.IsHolding(human, items.Held), Is.EqualTo(transfers && state != State.Dead)); // the dead let go
                Assert.That(_inventory.TryGetSlotEntity(human, WornSlot, out var worn) && worn == items.Worn, Is.EqualTo(transfers));
            }
        });
    }

    [Test, Description("A polymorph that drops items drops all of them.")]
    public async Task PolymorphDropsItems([Values] State state)
    {
        await CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var human = SEntMan.SpawnAtPosition(Human, TestMap!.GridCoords);
            var items = GiveItems(human);
            SetState(human, state);

            Assert.That(_polymorph.PolymorphEntity(human, DropsItems), Is.Not.Null);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(_container.IsEntityInContainer(items.Held), Is.False, "The held item wasn't dropped.");
                Assert.That(_container.IsEntityInContainer(items.Worn), Is.False, "The worn item wasn't dropped.");
            }
        });
    }
}
