using System;
using System.Linq;
using Content.Shared.ActionBlocker;
using NUnit.Framework;

namespace Content.Tests.Shared.ActionBlocker;

[Parallelizable]
[TestFixture]
[TestOf(typeof(MobCapabilitiesSystem))]
public sealed class MobConditionTableTest
{
    private const MobCapability Hands =
        MobCapability.Interact | MobCapability.UseHeld | MobCapability.Pickup | MobCapability.Drop;

    // The table in docs/mob-conditions/spec.md, §3.1.
    [Test]
    [TestCase(MobCondition.None, MobCapability.None)]
    [TestCase(MobCondition.Incorporeal, Hands | MobCapability.Emote)]
    [TestCase(MobCondition.Incapacitated,
        Hands | MobCapability.Throw | MobCapability.Attack | MobCapability.ChangeDirection)]
    [TestCase(MobCondition.Restrained, Hands | MobCapability.Attack)]
    [TestCase(MobCondition.Immobilized, MobCapability.Move)]
    [TestCase(MobCondition.Silenced, MobCapability.Speak)]
    public void ConditionTable(MobCondition condition, MobCapability blocked)
    {
        Assert.That(MobCapabilitiesSystem.GetBlocked(condition), Is.EqualTo(blocked));
    }

    [Test]
    public void UnconsciousBlocksEverythingElse()
    {
        var all = Enum.GetValues<MobCapability>().Aggregate((a, b) => a | b);

        Assert.That(MobCapabilitiesSystem.GetBlocked(MobCondition.Unconscious),
            Is.EqualTo(all & ~(MobCapability.Complex | MobCapability.Reflex)));
    }

    [Test, Description("No condition implies another, so a set blocks exactly what its members block.")]
    public void ConditionsAreIndependent()
    {
        var conditions = Enum.GetValues<MobCondition>();
        var all = conditions.Aggregate((a, b) => a | b);

        for (var set = 0; set <= (int) all; set++)
        {
            var expected = conditions
                .Where(c => ((int) c & set) != 0)
                .Aggregate(MobCapability.None, (blocked, c) => blocked | MobCapabilitiesSystem.GetBlocked(c));

            Assert.That(MobCapabilitiesSystem.GetBlocked((MobCondition) set), Is.EqualTo(expected));
        }
    }
}
