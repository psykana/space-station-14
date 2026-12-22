using Content.Server.Administration;
using Content.Server.Chat.Systems;
using Content.Server.Ghost;
using Content.Server.Popups;
using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Speech.Muting;
using Content.Shared.StatusEffectNew;
using Robust.Server.Console;
using Robust.Shared.Player;

namespace Content.Server.Mobs;

/// <summary>
///     Handles performing crit-specific actions.
/// </summary>
public sealed partial class CritMobActionsSystem : EntitySystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private DeathgaspSystem _deathgasp = default!;
    [Dependency] private GhostSystem _ghost = default!;
    [Dependency] private IServerConsoleHost _host = default!;
    [Dependency] private MobCapabilitiesSystem _capabilities = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private PopupSystem _popupSystem = default!;
    [Dependency] private QuickDialogSystem _quickDialog = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;

    private const int MaxLastWordsLength = 30;

    /// <summary>
    /// Being in crit is the point of last words, and even the mute get to say them.
    /// </summary>
    private const MobCondition LastWordsIgnoring = MobCondition.Unconscious | MobCondition.Silenced;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MobStateActionsComponent, CritSuccumbEvent>(OnSuccumb);
        SubscribeLocalEvent<MobStateActionsComponent, CritFakeDeathEvent>(OnFakeDeath);
        SubscribeLocalEvent<MobStateActionsComponent, CritLastWordsEvent>(OnLastWords);
    }

    private void OnSuccumb(EntityUid uid, MobStateActionsComponent component, CritSuccumbEvent args)
    {
        if (!TryComp<ActorComponent>(uid, out var actor) || !_mobState.IsCritical(uid))
            return;

        if (!_ghost.CanEntityGhost(uid))
            return;

        _host.ExecuteCommand(actor.PlayerSession, "ghost");
        args.Handled = true;
    }

    private void OnFakeDeath(EntityUid uid, MobStateActionsComponent component, CritFakeDeathEvent args)
    {
        if (!_mobState.IsCritical(uid))
            return;

        if (_statusEffects.HasEffectComp<MutedStatusEffectComponent>(uid))
        {
            _popupSystem.PopupEntity(Loc.GetString("fake-death-muted"), uid, uid);
            return;
        }

        args.Handled = _deathgasp.Deathgasp(uid);
    }

    private void OnLastWords(EntityUid uid, MobStateActionsComponent component, CritLastWordsEvent args)
    {
        if (!TryComp<ActorComponent>(uid, out var actor))
            return;

        if (!_ghost.CanEntityGhost(uid) || !CanSayLastWords(uid))
            return;

        _quickDialog.OpenDialog(actor.PlayerSession, Loc.GetString("action-name-crit-last-words"), "",
            (string lastWords) =>
            {
                // if a person is gibbed/deleted, they can't say last words
                if (Deleted(uid))
                    return;

                if (actor.PlayerSession.AttachedEntity != uid
                    || !_mobState.IsCritical(uid))
                    return;

                // Double check that they can ghost for SURE, and don't make them if nobody would hear them.
                if (!_ghost.CanEntityGhost(uid) || !CanSayLastWords(uid))
                    return;

                if (lastWords.Length > MaxLastWordsLength)
                {
                    lastWords = lastWords.Substring(0, MaxLastWordsLength);
                }
                lastWords += "...";

                _chat.TrySendInGameICMessage(uid, lastWords, InGameICChatType.Whisper, ChatTransmitRange.Normal, checkRadioPrefix: false, ignoring: LastWordsIgnoring);
                _host.ExecuteCommand(actor.PlayerSession, "ghost");
            });

        args.Handled = true;
    }

    private bool CanSayLastWords(EntityUid uid)
    {
        if (_capabilities.CanPerform(uid, MobCapability.Speak, out var reason, ignoring: LastWordsIgnoring))
            return true;

        _popupSystem.PopupEntity(reason, uid, uid);
        return false;
    }
}
