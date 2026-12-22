#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client.Popups;
using Content.Client.UserInterface.Controls;
using Content.Client.UserInterface.Systems.Chat.Controls;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Helpers;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Body.Systems;
using Content.Server.Chat.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.ForceSay;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Pointing;
using Content.Shared.StatusEffectNew;
using Robust.Client.UserInterface.Controls;
using Robust.Server.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.ActionBlocker;

/// <summary>
/// What each kind of line asks of <see cref="MobCapabilitiesSystem"/>, sent the way the game sends it.
/// </summary>
[TestOf(typeof(MobCapabilitiesSystem))]
[TestOf(typeof(ChatSystem))]
public sealed class MobCapabilitySpeechTest : InteractionTest
{
    private sealed class EmoteListenerSystem : TestListenerSystem<EmoteEvent>;

    private const string Human = "MobHuman";
    private const string Fox = "MobFox";
    private const string Cat = "MobCat";
    private const string Borg = "BorgChassisGeneric";
    private const string Muted = "StatusEffectMuted";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";

    protected override string PlayerPrototype => Human;

    /// <summary>
    /// A client that reconnects loses the network events of its UI controllers, such as the one that forces lines.
    /// </summary>
    private static PoolSettings NeverReconnected => new() { Connected = true, Dirty = true, Fresh = true };

    [SidedDependency(Side.Client)] private PopupSystem _cPopups = default!;
    [SidedDependency(Side.Server)] private IServerConsoleHost _console = default!;
    [SidedDependency(Side.Server)] private AdminFrozenSystem _frozen = default!;
    [SidedDependency(Side.Server)] private ChatSystem _chat = default!;
    [SidedDependency(Side.Server)] private DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private MobCapabilitiesSystem _capabilities = default!;
    [SidedDependency(Side.Server)] private MobStateSystem _mobState = default!;
    [SidedDependency(Side.Server)] private MobThresholdSystem _thresholds = default!;
    [SidedDependency(Side.Server)] private RespiratorSystem _respirator = default!;
    [SidedDependency(Side.Server)] private SharedMindSystem _mind = default!;
    [SidedDependency(Side.Server)] private SharedPointingSystem _pointing = default!;
    [SidedDependency(Side.Server)] private StatusEffectsSystem _status = default!;

    private ChatInputBox ChatInput => ((ChatBox) GetWidget<ResizableChatBox>()).ChatInput;

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await AddAtmosphere();
        await Server.WaitPost(() => SEntMan.EnsureComponent<TestListenerComponent>(SPlayer));
        await GiveMind(SPlayer); // or they can't chat
    }

    private IEnumerable<string> Heard(EntityUid? speaker = null)
    {
        return GetEvents<EntitySpokeEvent>(speaker ?? SPlayer).Select(ev => ev.Message);
    }

    private IEnumerable<string> GetPopups()
    {
        return _cPopups.CursorLabels.Select(label => label.Text)
            .Concat(_cPopups.WorldLabels.Select(label => label.Text));
    }

    /// <summary>
    /// Sends a line the way the client does when the player has typed it.
    /// </summary>
    private async Task Type(string message, string command = "say")
    {
        await Server.WaitPost(() => _console.ExecuteCommand(ServerSession, $"{command} \"{message}\""));
        await RunTicks(5);
    }

    /// <summary>
    /// Presses the button for last words, and says them if a dialog opens.
    /// </summary>
    /// <returns>Whether a dialog opened.</returns>
    private async Task<bool> SayLastWords(EntityUid uid, string message, Action? whileTyping = null)
    {
        var ev = new CritLastWordsEvent { Performer = uid };
        await Server.WaitPost(() => SEntMan.EventBus.RaiseLocalEvent(uid, ev));
        await RunTicks(5);

        if (!ev.Handled)
            return false;

        if (whileTyping != null)
            await Server.WaitPost(whileTyping);

        await Client.WaitPost(() => GetControlFromChildren<LineEdit>(GetWindow<DialogWindow>(), recursive: true).Text = message);
        await ClickControl<DialogWindow>("OkButton");
        await RunSeconds(1); // the client may be some ticks ahead
        return true;
    }

    /// <summary>
    /// Hurts a mob enough for it to stay in crit.
    /// </summary>
    private void PutInCrit(EntityUid uid)
    {
        var amount = _thresholds.GetThresholdForState(uid, MobState.Critical);
        Assert.That(_damageable.TryChangeDamage(uid, new DamageSpecifier(ProtoMan.Index(Blunt), amount + 1), true));
        Assert.That(_mobState.IsCritical(uid));
    }

    private async Task GiveMind(EntityUid uid)
    {
        await Server.WaitPost(() =>
        {
            var mind = _mind.CreateMind(ServerSession!.UserId);
            _mind.TransferTo(mind, uid);
        });
        await RunTicks(5);
        Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(uid));
    }

    [Test, Description("Last words are heard even from someone mute, unlike what they type.")]
    public async Task LastWordsThroughChat()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(_status.TrySetStatusEffectDuration(SPlayer, Muted));
            PutInCrit(SPlayer);
        });

        await Type("Typed");
        Assert.That(Heard(), Is.Empty);

        Assert.That(await SayLastWords(SPlayer, "Bury me"));
        Assert.That(Heard(), Is.EqualTo(new[] { "Bury me..." }));
    }

    [Test, Description("An admin mute stops last words, even if the dialog is already open.")]
    public async Task AdminMuteStopsLastWords()
    {
        await Server.WaitPost(() => PutInCrit(SPlayer));

        Assert.That(await SayLastWords(SPlayer, "Bury me", () => _frozen.FreezeAndMute(SPlayer)));
        Assert.That(await SayLastWords(SPlayer, "Bury me"), Is.False, "A dialog opened.");
        await Type("Typed");

        Assert.That(Heard(), Is.Empty);
    }

    [Test, Description("A creature that can't speak has no last words, and is told so.")]
    public async Task FoxHasNoLastWords()
    {
        var reason = "";
        await Server.WaitAssertion(() => reason = Loc.GetString("mob-capability-lacking-speak"));
        var fox = EntityUid.Invalid;
        await Server.WaitPost(() => fox = SEntMan.SpawnAtPosition(Fox, SEntMan.GetCoordinates(PlayerCoords)));
        await GiveMind(fox);
        await Server.WaitPost(() => PutInCrit(fox));

        Assert.That(await SayLastWords(fox, "Bury me"), Is.False);
        Assert.That(GetPopups(), Has.One.EqualTo(reason));
    }

    [Test, Description("A player whose line is refused is told why.")]
    public async Task RefusedLineSaysWhy()
    {
        await Type("Hi");
        Assert.That(Heard(), Is.EqualTo(new[] { "Hi" }));

        var reason = "";
        await Server.WaitAssertion(() =>
        {
            reason = Loc.GetString("speech-muted");
            Assert.That(_status.TrySetStatusEffectDuration(SPlayer, Muted));
        });
        await RunTicks(5);

        await Type("Hello");
        Assert.That(Heard(), Is.EqualTo(new[] { "Hi" }));
        Assert.That(GetPopups(), Is.EqualTo(new[] { reason }));
    }

    [PairConfig(nameof(NeverReconnected))]
    [Test, Description("What a player was typing when they fell into crit is heard once, whatever they emote meanwhile.")]
    public async Task ForcedLineThroughChat()
    {
        await Client.WaitPost(() =>
        {
            ChatInput.ChannelSelector.Select(ChatSelectChannel.Local);
            ChatInput.Input.Text = "Ling in mai";
        });
        await Server.WaitAssertion(() =>
        {
            PutInCrit(SPlayer);

            // Tests have no ping, so the grant wouldn't last.
            Assert.That(SEntMan.TryGetComponent(SPlayer, out AllowNextCritSpeechComponent? grant), "The client wasn't asked.");
            grant!.Timeout = STiming.CurTime + TimeSpan.FromMinutes(1);

            _chat.TrySendInGameICMessage(SPlayer, "giggles", InGameICChatType.Emote, ChatTransmitRange.Normal, player: ServerSession);
            _chat.TrySendInGameICMessage(SPlayer, "Spoken by code", InGameICChatType.Speak, ChatTransmitRange.Normal);
            Assert.That(SEntMan.HasComponent<AllowNextCritSpeechComponent>(SPlayer), "Another line used the grant.");
        });
        await RunSeconds(1);

        Assert.That(Heard().Count(), Is.EqualTo(1));
        Assert.That(Heard().Single(), Does.StartWith("Ling in mai"));
        Assert.That(ChatInput.Input.Text, Is.Empty);
        Assert.That(SEntMan.HasComponent<AllowNextCritSpeechComponent>(SPlayer), Is.False);

        await Client.WaitPost(() =>
            CEntMan.EntityNetManager!.SendSystemNetworkMessage(new ForcedLineEvent("Again", false)));
        await RunSeconds(1);
        Assert.That(Heard().Count(), Is.EqualTo(1), "The grant was used twice.");
    }

    [Test, Description("A line that arrives just after its player fell into crit is heard, even if they were hurt just before.")]
    public async Task LateLineThroughChat([Values("say", "whisper")] string command)
    {
        await Server.WaitAssertion(() =>
        {
            // The server won't ask the client for another line yet.
            SEntMan.GetComponent<DamageForceSayComponent>(SPlayer).NextAllowedTime = STiming.CurTime + TimeSpan.FromMinutes(1);
            PutInCrit(SPlayer);

            // Tests have no ping, so the grant wouldn't last.
            Assert.That(SEntMan.TryGetComponent(SPlayer, out AllowNextCritSpeechComponent? grant), "No line is allowed.");
            grant!.Timeout = STiming.CurTime + TimeSpan.FromMinutes(1);
        });

        await Type("Ling in maint", command);
        Assert.That(Heard(), Is.EqualTo(new[] { "Ling in maint" }));

        await Type("Again", command);
        Assert.That(Heard().Count(), Is.EqualTo(1), "The grant was used twice.");
    }

    [Test, Description("Someone awake doesn't need the grant, so their lines don't use it.")]
    public async Task AwakeLineKeepsGrant()
    {
        await Server.WaitPost(() =>
            SEntMan.EnsureComponent<AllowNextCritSpeechComponent>(SPlayer).Timeout = STiming.CurTime + TimeSpan.FromMinutes(1));

        await Type("Hi");
        Assert.That(Heard(), Is.EqualTo(new[] { "Hi" }));
        Assert.That(SEntMan.HasComponent<AllowNextCritSpeechComponent>(SPlayer));
    }

    [Test, Description("Gasping is a reflex. It needs neither the ability to emote nor consciousness, but an admin mute stops it.")]
    public async Task AnimalsGasp()
    {
        var cat = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            cat = SEntMan.SpawnAtPosition(Cat, SEntMan.GetCoordinates(TargetCoords));
            SEntMan.EnsureComponent<TestListenerComponent>(cat);
            PutInCrit(cat);
            Assert.That(_capabilities.CanPerform(cat, MobCapability.Emote), Is.False);
            _respirator.UpdateSaturation(cat, -100);
        });

        await RunSeconds(10);
        Assert.That(Gasps(), Is.Not.Zero);

        await Server.WaitPost(() => _frozen.FreezeAndMute(cat));
        var before = Gasps();
        await RunSeconds(10);
        Assert.That(Gasps(), Is.EqualTo(before));
        return;

        int Gasps() => GetEvents<EmoteEvent>(cat, ev => ev.Emote.ID == "Gasp").Count();
    }

    [Test, Description("A borg in crit is awake: it can talk and point, but not act. A dead one can do nothing.")]
    public async Task CritBorg()
    {
        await Server.WaitAssertion(() =>
        {
            var borg = SEntMan.SpawnAtPosition(Borg, SEntMan.GetCoordinates(TargetCoords));
            SEntMan.EnsureComponent<TestListenerComponent>(borg);

            _mobState.ChangeMobState(borg, MobState.Critical);
            Say("In crit");
            Check(true);

            _mobState.ChangeMobState(borg, MobState.Dead);
            Say("Dead");
            Check(false);

            Assert.That(Heard(borg), Is.EqualTo(new[] { "In crit" }));
            return;

            void Say(string message) =>
                _chat.TrySendInGameICMessage(borg, message, InGameICChatType.Speak, ChatTransmitRange.Normal);

            void Check(bool awake)
            {
                using (Assert.EnterMultipleScope())
                {
                    Assert.That(_capabilities.CanPerform(borg, MobCapability.Speak), Is.EqualTo(awake));
                    Assert.That(_pointing.CanPoint(borg, SEntMan.GetCoordinates(PlayerCoords), EntityUid.Invalid), Is.EqualTo(awake));
                    Assert.That(_capabilities.CanPerform(borg, MobCapability.Interact), Is.False);
                    Assert.That(_capabilities.CanPerform(borg, MobCapability.Move), Is.False);
                }
            }
        });
    }

    [Test, Description("Asking has no side effects, however often it is done.")]
    public async Task CheckingChangesNothing()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(_status.TrySetStatusEffectDuration(SPlayer, Muted));
            SEntMan.EnsureComponent<AllowNextCritSpeechComponent>(SPlayer).Timeout = STiming.CurTime + TimeSpan.FromMinutes(1);

            for (var i = 0; i < 5; i++)
            {
                Assert.That(_capabilities.CanPerform(SPlayer, MobCapability.Speak), Is.False);
                Assert.That(_capabilities.CanPerform(SPlayer, MobCapability.Speak, out _), Is.False);
            }
        });
        await RunTicks(5);

        Assert.That(GetPopups(), Is.Empty);
        Assert.That(SEntMan.HasComponent<AllowNextCritSpeechComponent>(SPlayer));
    }
}
