#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Popups;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Cuffs;
using Content.Shared.ActionBlocker;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.IoC;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests.ActionBlocker;

/// <summary>
/// What systems do with the answers of <see cref="MobCapabilitiesSystem"/>, with a real player.
/// </summary>
[TestOf(typeof(MobCapabilitiesSystem))]
public sealed class MobCapabilityConsumersTest : InteractionTest
{
    private const string Device = "MobCapabilityConsumersDevice";
    private const string Item = "MobCapabilityConsumersItem";
    private const string Mob = "MobCapabilityConsumersMob";
    private const string Cuffs = "MobCapabilityConsumersCuffs";
    private const string Dangerous = "MobCapabilityConsumersDangerous";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: InteractionTestMob
  id: {Mob}
  components:
  - type: Hands
    hands:
      hand_right:
        location: Right
      hand_left:
        location: Left
    sortedHands:
    - hand_right
    - hand_left
  - type: Cuffable
  - type: MeleeWeapon
    damage:
      types:
        Blunt: 1

- type: entity
  id: {Cuffs}
  components:
  - type: Handcuff
    breakoutTime: 1
    used: true
  - type: UseDelay

- type: entity
  id: {Device}
  components:
  - type: Clickable
  - type: StationAiWhitelist

- type: entity
  id: {Dangerous}
  components:
  - type: Clickable
  - type: Damageable
  - type: PacifismDangerousAttack

- type: entity
  parent: BaseItem
  id: {Item}
  components:
  - type: Sprite
    sprite: Objects/Tools/crowbar.rsi
    state: icon
";

    protected override string PlayerPrototype => Mob;

    [SidedDependency(Side.Client)] private PopupSystem _cPopups = default!;
    [SidedDependency(Side.Server)] private CuffableSystem _cuffable = default!;
    [SidedDependency(Side.Server)] private MobCapabilitiesSystem _capabilities = default!;
    [SidedDependency(Side.Server)] private SharedStationAiSystem _stationAi = default!;

    /// <summary>
    /// Clicks are predicted, so this also fails if the client and the server both show their popup.
    /// </summary>
    private async Task AssertClickSays(params string[] messages)
    {
        await PressKey(EngineKeyFunctions.Use);
        await RunTicks(10);

        Assert.That(GetPopups(), Is.EquivalentTo(messages));
    }

    private IEnumerable<string> GetPopups()
    {
        return _cPopups.CursorLabels.Select(label => label.Text)
            .Concat(_cPopups.WorldLabels.Select(label => label.Text));
    }

    private async Task<string> GetText(string key, params (string, object)[] args)
    {
        string? text = null;
        await Server.WaitAssertion(() => Assert.That(Loc.TryGetString(key, out text, args)));
        return text!;
    }

    [Test]
    public async Task ClickOnADeadDeviceSaysSoOnce()
    {
        await SpawnTarget(Device);
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<StationAiHeldComponent>(SPlayer);
            var whitelist = SEntMan.GetComponent<StationAiWhitelistComponent>(STarget!.Value);
            _stationAi.SetWhitelistEnabled((STarget.Value, whitelist), false);
        });
        await RunTicks(5);

        await AssertClickSays(await GetText("ai-device-not-responding"));
    }

    [Test]
    public async Task ClickWhileCuffedSaysNothing()
    {
        await SpawnTarget(Item);
        await Server.WaitPost(() =>
            SEntMan.EnsureComponent<TestCapabilitySourceComponent>(SPlayer).Adds = MobCondition.Restrained);
        await RunTicks(5);

        await AssertClickSays();

        await Server.WaitAssertion(() =>
            Assert.That(HandSys.IsHolding(SPlayer, STarget!.Value), Is.False));
    }

    /// <summary>
    /// Attacks on every tick, as the client does while the attack button is held.
    /// </summary>
    private async Task HoldAttack(int ticks = 10)
    {
        for (var i = 0; i < ticks; i++)
        {
            await Client.WaitPost(() =>
                CEntMan.RaisePredictiveEvent(new LightAttackEvent(Target, CEntMan.GetNetEntity(CPlayer), TargetCoords)));
            await RunTicks(1);
        }

        await RunTicks(5);
    }

    private int CountPopups()
    {
        return _cPopups.CursorLabels.Sum(label => label.Repeats) + _cPopups.WorldLabels.Sum(label => label.Repeats);
    }

    [Test]
    public async Task HeldAttackSaysWhyOncePerCooldown()
    {
        await SpawnTarget(Dangerous);
        await Server.WaitPost(() => SEntMan.EnsureComponent<PacifiedComponent>(SPlayer));
        await SetCombatMode(true);
        await RunTicks(5);

        var reason = await GetText("pacified-cannot-harm-indirect", ("entity", STarget!.Value));
        await HoldAttack();
        Assert.That(GetPopups(), Is.EqualTo(new[] { reason }));
        Assert.That(CountPopups(), Is.EqualTo(1));

        await RunSeconds(6);
        Assert.That(CountPopups(), Is.EqualTo(0));

        await HoldAttack();
        Assert.That(CountPopups(), Is.EqualTo(1));
    }

    [Test]
    public async Task HeldAttackWhileCuffedSaysNothing()
    {
        await SpawnTarget(Dangerous);
        await CuffPlayer();
        await SetCombatMode(true);
        await RunTicks(5);

        var before = GetPopups().ToList();
        await HoldAttack();
        Assert.That(GetPopups(), Is.EquivalentTo(before));
    }

    private async Task CuffPlayer()
    {
        await Server.WaitAssertion(() =>
        {
            var cuffs = SEntMan.SpawnAtPosition(Cuffs, SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(_cuffable.TryAddNewCuffs(SPlayer, SPlayer, cuffs), "Failed to cuff the player.");
            Assert.That(_capabilities.GetConditions(SPlayer), Is.EqualTo(MobCondition.Restrained));
        });
        await RunTicks(5);
    }

    private async Task StartSelfUncuff()
    {
        await CuffPlayer();
        await Server.WaitPost(() => _cuffable.TryUncuff(SPlayer, SPlayer));
        await RunTicks(5);

        Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1), "The cuffs stopped the player from taking them off.");
    }

    [Test]
    public async Task SelfUncuffFinishes()
    {
        await StartSelfUncuff();
        await AwaitDoAfters();

        await Server.WaitAssertion(() =>
            Assert.That(_capabilities.GetConditions(SPlayer), Is.EqualTo(MobCondition.None)));
    }

    [Test]
    public async Task SelfUncuffStopsWhenStunned()
    {
        await StartSelfUncuff();

        await Server.WaitPost(() =>
            SEntMan.EnsureComponent<TestCapabilitySourceComponent>(SPlayer).Adds = MobCondition.Incapacitated);
        await RunTicks(5);

        var reason = await GetText("mob-condition-blocked-incapacitated");
        Assert.That(ActiveDoAfters, Is.Empty, "A stunned player kept taking off their cuffs.");
        Assert.That(GetPopups(), Has.None.EqualTo(reason));

        // Wait for the delay between attempts.
        await RunSeconds(2);
        await Server.WaitPost(() => _cuffable.TryUncuff(SPlayer, SPlayer));
        await RunTicks(5);

        Assert.That(ActiveDoAfters, Is.Empty);
        Assert.That(GetPopups(), Has.One.EqualTo(reason));
        await Server.WaitAssertion(() =>
            Assert.That(_capabilities.GetConditions(SPlayer), Is.EqualTo(MobCondition.Restrained | MobCondition.Incapacitated)));
    }

    [Test]
    public async Task DraggedItemIsNotTheTarget()
    {
        await SpawnTarget(Device);
        await Server.WaitAssertion(() =>
        {
            var body = SEntMan.SpawnAtPosition(Item, SEntMan.GetCoordinates(TargetCoords));
            var device = STarget!.Value;
            SEntMan.EnsureComponent<StationAiHeldComponent>(SPlayer);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(_capabilities.CanPerform(SPlayer, MobCapability.Interact, body),
                    Is.False,
                    "An AI can't use a body.");
                Assert.That(_capabilities.CanPerform(SPlayer, MobCapability.Interact, device, body),
                    "An AI may drag a body onto a device.");
            }

            SEntMan.EnsureComponent<TestCapabilitySourceComponent>(body).Vetoes = MobCapability.Interact;
            Assert.That(_capabilities.CanPerform(SPlayer, MobCapability.Interact, device, body),
                Is.False,
                "The dragged entity has a say too.");
        });
    }
}
