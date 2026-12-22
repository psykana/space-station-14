using Robust.Shared.Serialization;

namespace Content.Shared.ActionBlocker;

/// <summary>
/// Things that can be wrong with a mob. <see cref="MobCapabilitiesSystem.GetBlocked"/> says what each one blocks.
/// </summary>
/// <remarks>
/// In order of priority: the first one that blocks an act explains the failure.
/// </remarks>
[Flags, Serializable, NetSerializable]
public enum MobCondition : byte
{
    None = 0,

    /// <summary>
    /// The mind is unavailable: critical, dead or asleep.
    /// </summary>
    Unconscious = 1 << 0,

    /// <summary>
    /// No physical presence, like an observer.
    /// </summary>
    Incorporeal = 1 << 1,

    /// <summary>
    /// Awake, but the body doesn't obey.
    /// </summary>
    Incapacitated = 1 << 2,

    /// <summary>
    /// Bound but awake.
    /// </summary>
    Restrained = 1 << 3,

    /// <summary>
    /// Can't move by choice.
    /// </summary>
    Immobilized = 1 << 4,

    /// <summary>
    /// Can't speak.
    /// </summary>
    Silenced = 1 << 5,
}

/// <summary>
/// Acts that <see cref="MobCapabilitiesSystem"/> allows or refuses.
/// </summary>
[Flags, Serializable, NetSerializable]
public enum MobCapability : ushort
{
    None = 0,

    /// <summary>
    /// Use your hands on a target, or on nothing.
    /// </summary>
    Interact = 1 << 0,

    /// <summary>
    /// Do something that takes a mind but no hands.
    /// </summary>
    Conscious = 1 << 1,

    /// <summary>
    /// Use the held item.
    /// </summary>
    UseHeld = 1 << 2,

    /// <summary>
    /// Pick up the target.
    /// </summary>
    Pickup = 1 << 3,

    /// <summary>
    /// Drop a held item.
    /// </summary>
    Drop = 1 << 4,

    /// <summary>
    /// Throw the used item.
    /// </summary>
    Throw = 1 << 5,

    /// <summary>
    /// Attack, armed or not.
    /// </summary>
    Attack = 1 << 6,

    /// <summary>
    /// Disarm or shove. Always asked together with <see cref="Attack"/>.
    /// </summary>
    Disarm = 1 << 7,

    /// <summary>
    /// Turn.
    /// </summary>
    ChangeDirection = 1 << 8,

    /// <summary>
    /// Move by choice.
    /// </summary>
    Move = 1 << 9,

    /// <summary>
    /// Say or whisper. Needs an enabled <see cref="Speech.SpeechComponent"/>.
    /// </summary>
    Speak = 1 << 10,

    /// <summary>
    /// Emote by choice. Needs an enabled <see cref="Emoting.EmotingComponent"/>.
    /// </summary>
    Emote = 1 << 11,

    /// <summary>
    /// Make a sound or gesture nobody chose, like a gasp.
    /// </summary>
    Reflex = 1 << 12,

    /// <summary>
    /// Have the hands and wits for complex interaction. Needs a
    /// <see cref="Interaction.Components.ComplexInteractionComponent"/>.
    /// </summary>
    Complex = 1 << 13,
}
