using Robust.Shared.GameStates;

namespace Content.Shared.Damage.ForceSay;

/// <summary>
///     Lets one line through even though the mob has fallen unconscious: a <see cref="ForcedLineEvent"/>,
///     or a line that the player sent before their client knew.
///     Removed by that line, or after <see cref="Timeout"/>. Emotes don't use it.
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
