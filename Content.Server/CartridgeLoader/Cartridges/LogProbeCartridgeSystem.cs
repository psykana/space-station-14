using Content.Server.Access.Components;
using Content.Shared.Access.Components;
using Content.Shared.CartridgeLoader;
using Content.Shared.CartridgeLoader.Cartridges;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;

namespace Content.Server.CartridgeLoader.Cartridges;

public sealed partial class LogProbeCartridgeSystem : SharedLogProbeCartridgeSystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void AfterInteract(Entity<LogProbeCartridgeComponent> ent, ref CartridgeRelayedEvent<AfterInteractEvent> args)
    {
        if (args.Args.Handled || !args.Args.CanReach || args.Args.Target is not { } target)
            return;

        if (!HasComp<AccessReaderComponent>(target))
            return;

        _audio.PlayPvs(ent.Comp.SoundScan, target);
        _popup.PopupCursor(Loc.GetString("log-probe-scan", ("device", target)), args.Args.User);

        var logs = new List<PulledAccessLog>();
        if (TryComp<AccessReaderLogComponent>(target, out var log))
        {
            foreach (var record in log.AccessLog)
            {
                logs.Add(new PulledAccessLog(record.AccessTime, record.Accessor));
            }

            // Reverse the list so the oldest is at the bottom
            logs.Reverse();
        }

        SetScannedLogs(ent, args.Loader, Name(target), logs);
    }
}
