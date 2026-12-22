using Robust.Shared.GameStates;

namespace Content.Shared.Damage.ForceSay;

/// <summary>
///     Lets one <see cref="ForcedLineEvent"/> through even though the mob has fallen unconscious since the server asked for it.
///     The server doesn't know what was typed, so it has to wait for the client to answer.
///     Removed by that line, or after <see cref="Timeout"/>. Typed lines and emotes don't use it.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class AllowNextCritSpeechComponent : Component
{
    /// <summary>
    ///     Should be set when adding the component to specify the time that this should be valid for,
    ///     if it should stay valid for some amount of time.
    /// </summary>
    public TimeSpan? Timeout = null;
}
