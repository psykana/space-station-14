using Content.Shared.ActionBlocker;
using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameStates;

namespace Content.Shared.Mobs.Components;

/// <summary>
///     When attached to an <see cref="DamageableComponent"/>,
///     this component will handle critical and death behaviors for mobs.
///     Additionally, it handles sending effects to clients
///     (such as blur effect for unconsciousness) and managing the health HUD.
/// </summary>
[RegisterComponent, NetworkedComponent]
[AutoGenerateComponentState]
[Access(typeof(MobStateSystem), typeof(MobThresholdSystem))]
public sealed partial class MobStateComponent : Component
{
    /// <summary>
    /// The current mob state the entity is in.
    /// </summary>
    [DataField, AutoNetworkedField]
    public MobState CurrentState = MobState.Alive; //default mobstate is always the lowest state level

    /// <summary>
    /// What is wrong with the mob while it is critical.
    /// </summary>
    [DataField]
    public MobCondition CriticalConditions = MobCondition.Unconscious;

    [DataField, AutoNetworkedField]
    public HashSet<MobState> AllowedStates = new()
    {
        MobState.Alive,
        MobState.Critical,
        MobState.Dead
    };
}
