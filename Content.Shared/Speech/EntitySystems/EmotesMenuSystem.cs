using Content.Shared.ActionBlocker;
using Content.Shared.Chat;
using Content.Shared.Popups;

namespace Content.Shared.Speech.EntitySystems;

public sealed partial class EmotesMenuSystem : EntitySystem
{
    [Dependency] private MobCapabilitiesSystem _capabilities = default!;
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeAllEvent<PlayEmoteMessage>(OnPlayEmote);
    }

    private void OnPlayEmote(PlayEmoteMessage msg, EntitySessionEventArgs args)
    {
        var player = args.SenderSession.AttachedEntity;
        if (!player.HasValue)
            return;

        if (!ProtoMan.Resolve(msg.ProtoId, out var proto) || proto.ChatTriggers.Count == 0)
            return;

        if (!_chat.TryEmoteWithChat(player.Value, msg.ProtoId)
            && !_capabilities.CanPerform(player.Value, MobCapability.Emote, out var reason))
        {
            _popup.PopupEntity(reason, player.Value, player.Value);
        }
    }
}
