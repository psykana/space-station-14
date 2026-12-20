using Content.Server.Access.Components;
using Content.Shared.Access.Components;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.NameIdentifier;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.Access.Systems;

/// <summary>
/// Records successful accesses through <see cref="AccessReaderComponent"/>.
/// </summary>
public sealed partial class AccessReaderLogSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private IdentitySystem _identity = default!;
    [Dependency] private TagSystem _tag = default!;

    private static readonly ProtoId<TagPrototype> PreventAccessLoggingTag = "PreventAccessLogging";

    [SubscribeLocalEvent]
    private void OnAccessed(Entity<AccessReaderComponent> ent, ref AccessReaderAccessedEvent args)
    {
        if (!_tag.HasTag(args.User, PreventAccessLoggingTag))
            LogAccess(ent, args.User);
    }

    [SubscribeLocalEvent]
    private void OnEmagged(Entity<AccessReaderComponent> ent, ref AccessReaderEmaggedEvent args)
    {
        if (TryComp<AccessReaderLogComponent>(ent, out var log))
            log.AccessLog.Clear();
    }

    /// <summary>
    /// Logs an access for a specific entity.
    /// </summary>
    /// <param name="uid">The reader to log the access on</param>
    /// <param name="accessor">The accessor to log</param>
    public void LogAccess(EntityUid uid, EntityUid accessor)
    {
        if (IsPaused(uid) || IsLoggingDisabled(uid))
            return;

        string? name = null;
        if (TryComp<NameIdentifierComponent>(accessor, out var nameIdentifier))
            name = nameIdentifier.FullIdentifier;

        // TODO pass the ID card on IsAllowed() instead of using this expensive method
        // Set name if the accessor has a card and that card has a name and allows itself to be recorded
        name = _identity.GetIdentityShortInfo(accessor, uid, true) ?? name;

        LogAccess(uid, name ?? Loc.GetString("access-reader-unknown-id"));
    }

    /// <summary>
    /// Logs an access with a predetermined name.
    /// </summary>
    /// <param name="uid">The reader to log the access on</param>
    /// <param name="name">The name to log as</param>
    /// <param name="accessTime">Station time of the access. Defaults to now.</param>
    /// <param name="force">Log even if logging is disabled or the log is full.</param>
    public void LogAccess(EntityUid uid, string name, TimeSpan? accessTime = null, bool force = false)
    {
        if (!force && (IsPaused(uid) || IsLoggingDisabled(uid)))
            return;

        var log = EnsureComp<AccessReaderLogComponent>(uid);

        if (!force)
        {
            if (log.AccessLog.Count >= log.AccessLogLimit)
                log.AccessLog.Dequeue();
        }

        var stationTime = accessTime ?? _timing.CurTime.Subtract(_gameTicker.RoundStartTimeSpan);
        log.AccessLog.Enqueue(new AccessRecord(stationTime, name));
    }

    /// <summary>
    /// Enables/disables the logging of access attempts on an access reader entity.
    /// </summary>
    public void SetLoggingActive(EntityUid uid, bool enabled)
    {
        if (enabled && !HasComp<AccessReaderLogComponent>(uid))
            return;

        EnsureComp<AccessReaderLogComponent>(uid).LoggingDisabled = !enabled;
    }

    public bool IsLoggingDisabled(EntityUid uid)
    {
        return TryComp<AccessReaderLogComponent>(uid, out var log) && log.LoggingDisabled;
    }
}
