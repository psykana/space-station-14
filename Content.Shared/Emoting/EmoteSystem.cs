namespace Content.Shared.Emoting;

public sealed partial class EmoteSystem : EntitySystem
{
    /// <summary>
    /// Tries to enable emoting component on an entity.
    /// </summary>
    public void SetEmoting(EntityUid uid, bool value, EmotingComponent? component = null)
    {
        if (value && !Resolve(uid, ref component))
            return;

        component = EnsureComp<EmotingComponent>(uid);

        if (component.Enabled == value)
            return;

        Dirty(uid, component);
    }
}
