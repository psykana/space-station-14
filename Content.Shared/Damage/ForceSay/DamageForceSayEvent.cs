using Robust.Shared.Serialization;

namespace Content.Shared.Damage.ForceSay;

/// <summary>
///     Sent to clients as a network event when their entity contains <see cref="DamageForceSayComponent"/>
///     that COMMANDS them to speak the current message in their chatbox
/// </summary>
[Serializable, NetSerializable]
public sealed class DamageForceSayEvent : EntityEventArgs
{
    public string? Suffix;
}

/// <summary>
///     The client's answer to <see cref="DamageForceSayEvent"/>: what the player had typed so far.
/// </summary>
[Serializable, NetSerializable]
public sealed class ForcedLineEvent(string message, bool whisper) : EntityEventArgs
{
    public readonly string Message = message;
    public readonly bool Whisper = whisper;
}
