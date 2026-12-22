#nullable enable
using System.Linq;
using Content.Client.Popups;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.ActionBlocker;
using Content.Shared.Silicons.StationAi;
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

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Device}
  components:
  - type: Clickable
  - type: StationAiWhitelist

- type: entity
  parent: BaseItem
  id: {Item}
  components:
  - type: Sprite
    sprite: Objects/Tools/crowbar.rsi
    state: icon
";

    [SidedDependency(Side.Client)] private PopupSystem _cPopups = default!;
    [SidedDependency(Side.Server)] private MobCapabilitiesSystem _capabilities = default!;
    [SidedDependency(Side.Server)] private SharedStationAiSystem _stationAi = default!;

    /// <summary>
    /// Clicks are predicted, so this also fails if the client and the server both show their popup.
    /// </summary>
    private async Task AssertClickSays(params string[] messages)
    {
        await PressKey(EngineKeyFunctions.Use);
        await RunTicks(10);

        var labels = _cPopups.CursorLabels.Select(label => label.Text)
            .Concat(_cPopups.WorldLabels.Select(label => label.Text));
        Assert.That(labels, Is.EquivalentTo(messages));
    }

    private async Task<string> GetText(string key)
    {
        string? text = null;
        await Server.WaitAssertion(() => Assert.That(Loc.TryGetString(key, out text)));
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
