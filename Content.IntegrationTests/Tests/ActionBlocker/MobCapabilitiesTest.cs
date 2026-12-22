#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.ActionBlocker;
using Content.Shared.Emoting;
using Content.Shared.Interaction.Components;
using Content.Shared.Speech;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests.ActionBlocker;

/// <summary>
/// How <see cref="MobCapabilitiesSystem"/> answers, without any of the game's own sources.
/// </summary>
[TestFixture]
[TestOf(typeof(MobCapabilitiesSystem))]
public sealed class MobCapabilitiesTest : GameTest
{
    [SidedDependency(Side.Server)] private readonly MobCapabilitiesSystem _capabilities = default!;
    [SidedDependency(Side.Server)] private readonly ILocalizationManager _loc = default!;
    [SidedDependency(Side.Server)] private readonly SpeechSystem _speech = default!;

    private const MobCapability NeedMarker = MobCapability.Speak | MobCapability.Emote | MobCapability.Complex;

    private static readonly MobCapability[] Capabilities =
        Enum.GetValues<MobCapability>().Where(c => c != MobCapability.None).ToArray();

    private static readonly MobCondition[] Conditions =
        Enum.GetValues<MobCondition>().Where(c => c != MobCondition.None).ToArray();

    private (EntityUid, TestCapabilitySourceComponent) SpawnSource()
    {
        var uid = SSpawn(null);
        return (uid, SEntMan.AddComponent<TestCapabilitySourceComponent>(uid));
    }

    private string? Reason(EntityUid user,
        MobCapability required,
        EntityUid? target = null,
        EntityUid? used = null,
        MobCondition ignoring = MobCondition.None)
    {
        Assert.That(_capabilities.CanPerform(user, required, out var reason, target, used, ignoring), Is.False);
        Assert.That(_capabilities.CanPerform(user, required, target, used, ignoring), Is.False);
        return reason;
    }

    [Test, RunOnSide(Side.Server)]
    public void EveryMemberHasText()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var condition in Conditions)
            {
                Assert.That(_loc.HasString($"mob-condition-blocked-{condition.ToString().ToLowerInvariant()}"), $"{condition}");
            }

            foreach (var capability in Capabilities)
            {
                Assert.That(_loc.HasString($"mob-capability-lacking-{capability.ToString().ToLowerInvariant()}"), $"{capability}");
            }
        }
    }

    [Test, RunOnSide(Side.Server), Description("An entity that nothing knows about can do everything that needs no marker component.")]
    public void NoSourcesMeansDefaults()
    {
        var uid = SSpawn(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_capabilities.GetConditions(uid), Is.EqualTo(MobCondition.None));

            foreach (var capability in Capabilities)
            {
                Assert.That(_capabilities.CanPerform(uid, capability), Is.EqualTo((capability & NeedMarker) == 0), $"{capability}");
            }
        }

        SEntMan.AddComponent<SpeechComponent>(uid);
        SEntMan.AddComponent<EmotingComponent>(uid);
        SEntMan.AddComponent<ComplexInteractionComponent>(uid);
        Assert.That(_capabilities.CanPerform(uid, NeedMarker));

        _speech.SetSpeech(uid, false);
        Assert.That(_capabilities.CanPerform(uid, MobCapability.Speak), Is.False);
    }

    [Test, RunOnSide(Side.Server), Description("A grant stands in for the marker, a revoke beats both, and neither changes the default.")]
    public void GrantAndRevoke()
    {
        var (uid, source) = SpawnSource();
        Assert.That(_capabilities.CanPerform(uid, MobCapability.Complex), Is.False);

        source.Grants = MobCapability.Complex;
        Assert.That(_capabilities.CanPerform(uid, MobCapability.Complex));

        source.Revokes = MobCapability.Complex | MobCapability.Throw;
        SEntMan.AddComponent<ComplexInteractionComponent>(uid);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_capabilities.CanPerform(uid, MobCapability.Complex), Is.False);
            Assert.That(_capabilities.CanPerform(uid, MobCapability.Throw), Is.False);
            Assert.That(_capabilities.CanPerform(uid, MobCapability.Interact));
        }

        SEntMan.RemoveComponent<TestCapabilitySourceComponent>(uid);
        Assert.That(_capabilities.CanPerform(uid, MobCapability.Complex | MobCapability.Throw));

        SEntMan.RemoveComponent<ComplexInteractionComponent>(uid);
        Assert.That(_capabilities.CanPerform(uid, MobCapability.Complex), Is.False);
    }

    [Test, RunOnSide(Side.Server), Description("A mask forgives the conditions it names and nothing else.")]
    public void MaskForgivesOnlyWhatItNames()
    {
        var (uid, source) = SpawnSource();
        var all = Conditions.Aggregate((a, b) => a | b);

        source.Adds = MobCondition.Restrained | MobCondition.Incapacitated;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_capabilities.GetConditions(uid), Is.EqualTo(source.Adds));
            Assert.That(_capabilities.CanPerform(uid, MobCapability.Interact, ignoring: MobCondition.Restrained), Is.False);
            Assert.That(_capabilities.CanPerform(uid, MobCapability.Interact, ignoring: source.Adds));
        }

        source.Revokes = MobCapability.Interact;
        source.Cancels = MobCapability.Throw;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_capabilities.CanPerform(uid, MobCapability.Interact, ignoring: all), Is.False);
            Assert.That(_capabilities.CanPerform(uid, MobCapability.Throw, ignoring: all), Is.False);
            Assert.That(_capabilities.CanPerform(uid, MobCapability.Attack, ignoring: all));
        }
    }

    [Test, RunOnSide(Side.Server), Description("The user is always asked first. Then the target and the used item are, once each.")]
    public void UserIsAlwaysAsked()
    {
        var (user, userSource) = SpawnSource();
        var (target, targetSource) = SpawnSource();
        var (used, usedSource) = SpawnSource();

        Assert.That(_capabilities.CanPerform(user, MobCapability.UseHeld, target, used));
        Assert.That((userSource.AskedAsUser, userSource.AskedAsTarget), Is.EqualTo((1, 0)));
        Assert.That((targetSource.AskedAsUser, targetSource.AskedAsTarget), Is.EqualTo((0, 1)));
        Assert.That((usedSource.AskedAsUser, usedSource.AskedAsTarget), Is.EqualTo((0, 1)));

        // The same item as target and used item, and the user as its own target.
        Assert.That(_capabilities.CanPerform(user, MobCapability.UseHeld, used, used));
        Assert.That(_capabilities.CanPerform(user, MobCapability.UseHeld, user));
        Assert.That(usedSource.AskedAsTarget, Is.EqualTo(2));
        Assert.That((userSource.AskedAsUser, userSource.AskedAsTarget), Is.EqualTo((3, 0)));

        usedSource.Vetoes = MobCapability.UseHeld;
        usedSource.CancelReason = "veto";
        Assert.That(Reason(user, MobCapability.UseHeld, target, used), Is.EqualTo("veto"));
        Assert.That(_capabilities.CanPerform(user, MobCapability.Throw, target, used));

        // A user who can't act is refused without asking anyone else.
        var asked = targetSource.AskedAsTarget;
        userSource.Adds = MobCondition.Incapacitated;
        Assert.That(_capabilities.CanPerform(user, MobCapability.UseHeld, target, used), Is.False);
        Assert.That(_capabilities.CanPerform(user, MobCapability.UseHeld), Is.False);
        Assert.That(targetSource.AskedAsTarget, Is.EqualTo(asked));
    }

    [Test, RunOnSide(Side.Server), Description("A missing capability explains first, then conditions in order of priority, then a cancel.")]
    public void ReasonOrder()
    {
        var (uid, source) = SpawnSource();
        source.Cancels = MobCapability.Interact;
        source.CancelReason = "cancelled";
        Assert.That(Reason(uid, MobCapability.Interact), Is.EqualTo("cancelled"));

        source.Adds = MobCondition.Silenced | MobCondition.Restrained;
        Assert.That(Reason(uid, MobCapability.Interact), Is.EqualTo(_loc.GetString("mob-condition-blocked-restrained")));

        source.Adds |= MobCondition.Incapacitated;
        Assert.That(Reason(uid, MobCapability.Interact), Is.EqualTo(_loc.GetString("mob-condition-blocked-incapacitated")));
        Assert.That(Reason(uid, MobCapability.Interact, ignoring: MobCondition.Incapacitated),
            Is.EqualTo(_loc.GetString("mob-condition-blocked-restrained")));

        // A source's own wording goes to the condition that explains the failure, and only if it is that source's.
        source.AddReason = "mob-capability-lacking-complex";
        Assert.That(Reason(uid, MobCapability.Interact), Is.EqualTo(_loc.GetString("mob-capability-lacking-complex")));

        source.Revokes = MobCapability.Interact;
        Assert.That(Reason(uid, MobCapability.Interact), Is.EqualTo(_loc.GetString("mob-capability-lacking-interact")));

        // Nobody explains anything to an unconscious player, unless the act ignores that.
        source.Adds |= MobCondition.Unconscious;
        Assert.That(Reason(uid, MobCapability.Interact), Is.Null);
        Assert.That(Reason(uid, MobCapability.Interact, ignoring: MobCondition.Unconscious), Is.Not.Null);
    }

    [Test, RunOnSide(Side.Server), Description("Asking for nothing, or two handlers that ask each other, is an error and answers no.")]
    public void BadRequestsFail()
    {
        var errors = 0;
        bool Judge(string sawmill, Serilog.Events.LogEvent log)
        {
            if (sawmill != "system.mob_capabilities")
                return false;

            errors++;
            return true;
        }

        Pair.ServerLogHandler.JudgeLog += Judge;
        try
        {
            var (a, aSource) = SpawnSource();
            var (b, bSource) = SpawnSource();

            Assert.That(_capabilities.CanPerform(a, MobCapability.None), Is.False);
            Assert.That(errors, Is.EqualTo(1));

            aSource.Depends = b;
            Assert.That(_capabilities.CanPerform(a, MobCapability.Interact));
            Assert.That(errors, Is.EqualTo(1));

            bSource.Depends = a;
            Assert.That(_capabilities.CanPerform(a, MobCapability.Interact), Is.False);
            Assert.That(errors, Is.EqualTo(2));

            // The next question starts from scratch.
            bSource.Depends = null;
            Assert.That(_capabilities.CanPerform(a, MobCapability.Interact));
        }
        finally
        {
            Pair.ServerLogHandler.JudgeLog -= Judge;
        }
    }
}
