# Mob capabilities: specification

This is how SS14 decides whether an entity can do something: pick up an item, attack, speak, move.
It replaces `ActionBlockerSystem`.

- [design.md](design.md) explains the choices, the measured cost and the rejected alternatives.
- [plan.md](plan.md) lists the steps that get the code there.
- [ui-tiers.md](ui-tiers.md) is a later phase built on this one.

Conventions:
- Every rule has an id, such as `R12`. A new rule takes the next free number, and an id is never
  reused. Ids with letters and a dash, such as `MOV-3`, belong to the previous version (commit
  `be67dd185b`).
- "Today" means upstream at `5daf73960c`, before this work.
- Paths are relative to `Content.Shared/` unless they name another project.

## 1. The model

**Every check asks the entity's components what is true right now. Nothing is stored except
`CanMove`.**

`CanPerform` raises one event on the user, then one on the target and one on the used item. A handler
on the user can say two kinds of thing:
- **something true of the user:** `Add` a condition, or `Grant` or `Revoke` a capability;
- **"not this act":** `Cancel`.

**R1.** An act is allowed when all three hold:
1. The user has every required capability: on by default or granted, and not revoked.
2. No condition outside `ignoring` blocks a required capability.
3. Nothing cancelled.

For example, a cuffed player:

| They try to | The check | Answer |
|---|---|---|
| pick up a wrench | `Pickup`. The cuffs add `Restrained`, which blocks it. | No: "You can't do that while restrained." |
| throw what they hold | `Throw`. `Restrained` doesn't block it. | Yes |
| uncuff themselves | `Interact`, ignoring `Restrained`. | Yes |
| uncuff themselves while stunned | The same, but the stun adds `Incapacitated`, which isn't ignored. | No: "You can't do that while incapacitated." |

## 2. Scope

- **R2. One place decides.** Whether someone can do an act in §3.2 is always a `CanPerform` call. No
  system works it out from `StunnedComponent`, `CuffableComponent.CanStillInteract` or `MobState`.
- **R3. Any entity.** `CanPerform` answers for borgs, AI eyes, vehicles and crates alike. An entity
  needs no component to be checked. With no sources on it, it has the default capabilities and no
  conditions.
- **R4. Systems with special cases of their own ask first, then raise their own event.** Handlers of
  those events don't repeat what `CanPerform` already answered.

  | System | Asks | Then raises, as today |
  |---|---|---|
  | Pulling | `Interact` | `StartPullAttemptEvent`, `BeingPulledAttemptEvent`, `PullAttemptEvent` |
  | Pointing | `Conscious` | `PointAttemptEvent` |
  | Equipping and unequipping yourself | `Interact`, with yourself as the target | `IsEquippingAttemptEvent`, `IsUnequippingAttemptEvent` |

- **R5. Standing isn't answered here.** `StandAttemptEvent`, `StandUpAttemptEvent`, `DownAttemptEvent`
  and their handlers stay exactly as they are today. Buckling, climbing, slipping, seeing and stripping
  also keep their own events.

Out of scope: who hears chat, UI access tiers, and side effects of a condition, such as dropping items.

## 3. Vocabulary

Both are `[Flags]` enums in `ActionBlocker/MobCondition.cs`, namespace `Content.Shared.ActionBlocker`.

### 3.1 `MobCondition`

In order of priority: the first one that blocks explains the failure.

| Condition | Blocks | Meaning |
|---|---|---|
| `Unconscious` | everything except `Complex` and `Reflex` | The mind is unavailable. |
| `Incorporeal` | `Interact`, `UseHeld`, `Pickup`, `Drop`, `Emote` | No physical presence, like an observer. |
| `Incapacitated` | `Interact`, `UseHeld`, `Pickup`, `Drop`, `Throw`, `Attack`, `ChangeDirection` | Awake, but the body doesn't obey. |
| `Restrained` | `Interact`, `UseHeld`, `Pickup`, `Drop`, `Attack` | Bound but awake. |
| `Immobilized` | `Move` | Can't move by choice. |
| `Silenced` | `Speak` | Can't speak. |

- **R6.** `MobCapabilitiesSystem.GetBlocked` is this table, and the only place that says what a
  condition blocks. No condition implies another. A source that is two things adds both.

### 3.2 `MobCapability`

| Capability | The act |
|---|---|
| `Interact` | Use your hands on a target, or on nothing. |
| `Conscious` | Do something that takes a mind but no hands. |
| `UseHeld` | Use the held item. |
| `Pickup` | Pick up the target. |
| `Drop` | Drop a held item. |
| `Throw` | Throw the used item. |
| `Attack` | Attack, armed or not. |
| `Disarm` | Disarm or shove. Always asked together with `Attack`. |
| `ChangeDirection` | Turn. |
| `Move` | Move by choice. The game reads the stored answer (§6). |
| `Speak` | Say or whisper. |
| `Emote` | Emote by choice. |
| `Reflex` | Make a sound or gesture nobody chose: a gasp, a deathgasp. |
| `Complex` | Have the hands and wits for complex interaction. No condition blocks it. |

- **R7. Both lists are closed.** A member is added only together with the source or consumer that needs
  it. A new condition brings its table row, its place in the order and its text. A new capability brings
  its text and its entry in every row that blocks it. If a block fits no condition exactly, `Cancel`
  the exact acts instead of adding a condition for it.

## 4. Answering

```csharp
public sealed partial class MobCapabilitiesSystem : EntitySystem
{
    public bool CanPerform(EntityUid user, MobCapability required,
        EntityUid? target = null, EntityUid? used = null, MobCondition ignoring = MobCondition.None);
    public bool CanPerform(EntityUid user, MobCapability required, out string? reason,
        EntityUid? target = null, EntityUid? used = null, MobCondition ignoring = MobCondition.None);

    public MobCondition GetConditions(EntityUid uid);
    public static MobCapability GetBlocked(MobCondition conditions);

    public bool CanMove(EntityUid uid);         // the one stored answer (§6)
    public void UpdateCanMove(EntityUid uid);
}
```

- **R8. No side effects.** `CanPerform`, `GetConditions` and the handlers they reach show no popup,
  spend nothing and change nothing.
- **R9. Order.** The first step that fails decides, and supplies the reason:
  1. Raise `MobActionAttemptEvent` on the user, always, even when the target or item is unknown. Then
     test missing capabilities, then conditions, then `Cancel`.
  2. For an attack, apply the container rule (R22).
  3. Raise `MobActionTargetAttemptEvent` on the target and on the used item. Skip either one when it is
     the user, and raise it once if they are the same entity.
- **R10. Masks.** `ignoring` forgives exactly the conditions it names. It never forgives a missing
  capability or a `Cancel`.
- **R11. Default capabilities.** Everything is on by default except these three, which need a marker
  component. The marker is looked up only when the act needs it.

  | Capability | Marker |
  |---|---|
  | `Speak` | `SpeechComponent`, enabled |
  | `Emote` | `EmotingComponent`, enabled |
  | `Complex` | `ComplexInteractionComponent` |

  Sources grant and revoke on top. Revoke beats grant. Neither changes the marker.
- **R12. Reasons.** In step 1 the order is: the missing capability, the first blocking condition in the
  order of §3.1, then the text given to `Cancel`. If several sources word the same thing, any of their
  texts may be used. Text for conditions and capabilities is looked up only by the overload that returns it.
- **R13.** The reason is null while the user is `Unconscious` and the act doesn't ignore it. An
  unconscious player is told nothing.
- **R14.** An empty `required` is a mistake. `CanPerform` logs an error and answers no.
- **R15. A handler may ask about another act or another entity.** It tests `Required` first, so that it
  can't end up asking itself. Checks nested more than 8 deep log an error and answer no.
- **R16.** `GetConditions` raises the same event with `Required` set to `None` and returns what was
  added. It is for asking *what* is wrong, never for deciding whether an act is allowed.

Text lives in `Resources/Locale/en-US/mob-conditions/mob-conditions.ftl`: one
`mob-condition-blocked-<member>` per condition and one `mob-capability-lacking-<member>` per
capability, with the member name in lower case.

## 5. Sources and rules

```csharp
[ByRefEvent] // raised on the user
public record struct MobActionAttemptEvent
{
    // Readable: User, Required, Target, Used. The mask isn't.
    public void Add(IComponent source, MobCondition condition, LocId? reason = null);
    public void Grant(IComponent source, MobCapability capability);
    public void Revoke(IComponent source, MobCapability capability);
    public void Cancel(IComponent source, string? reason = null);
}

[ByRefEvent] // raised on the target and on the used item
public record struct MobActionTargetAttemptEvent
{
    // Readable: User, Required, Target, Used.
    public void Cancel(string? reason = null);
}
```

A source, replacing six handlers:

```csharp
[SubscribeLocalEvent]
private void OnAttempt(Entity<CuffableComponent> ent, ref MobActionAttemptEvent args)
{
    if (ent.Comp.CanStillInteract)
        return;

    args.Add(ent.Comp, MobCondition.Restrained);
    if (_pullableQuery.TryComp(ent, out var pullable) && pullable.BeingPulled)
        args.Add(ent.Comp, MobCondition.Immobilized);
}
```

- **R17. `Add` or `Cancel`.** `Add` what is true of the user whatever they try. `Cancel` when the block
  depends on the act or the target, or must never be forgiven.
- **R18.** A handler adds, grants and revokes without looking at `Required`, so that `GetConditions` and
  the reasons are complete. It tests `Required` before it cancels.
- **R19.** The `source` is the component that declares. A declaration from one that is shutting down is
  ignored, so no source needs its own check for that.
- **R20. The client gets the same answer.** A handler lives in shared code and reads only networked
  state. A rule may be server-only when the client never predicts the act, as for NPCs.
- **R21. Status effects** receive the event through the relay in
  `StatusEffectNew/StatusEffectSystem.Relay.cs`, and declare only while `StatusEffectComponent.Applied`
  is set. An effect may word its own condition:
  `args.Args.Add(ent.Comp, MobCondition.Silenced, ent.Comp.SpeakPopup)`. Worn items and implants get a
  relay with the first source that needs one.
- **R22. The container rule.** A target inside a container can't be attacked. A user inside a container
  can attack only the owner of the outermost one, unless `CanAttackFromContainerEvent` allows it. This
  is built in, as today, and gives no reason.

## 6. Movement

`CanMove` is stored in `InputMoverComponent` because the mover controller and NPC steering read it every
tick for every moving mob.

- **R23.** `UpdateCanMove` stores the live answer to `CanPerform(uid, Move)`. The only other writer is
  the mover's own state handling on the client. Networking and `CanMoveUpdatedEvent` stay as today.
- **R24.** A source calls `UpdateCanMove` whenever it starts or stops blocking `Move`. Cuffs, stuns and
  mob states call it on every change, because they also decide whether someone can drive a vehicle.
- **R25.** The client never recomputes while it applies server state, except for a client-side entity.
  The server's answer arrives in the mover's own state, and other components may still hold old values.

## 7. Consumers

- **R26. The mask belongs to the act.** It is written at the call site, or it is data on the act's own
  definition, such as an action's `Ignoring`. Nothing on the user adds to it. A do-after carries the
  mask of the act it delays, in `DoAfterArgs.Ignoring`.
- **R27.** Pass the target and the used item whenever there is one. The weapon is the used item of an
  attack. The dragged entity is the used item of a drag.
- **R28. Only the consumer shows a reason**, to the user alone, with `PopupEntity` or `PopupCursor`. If
  the reason is null it shows nothing, and never makes up its own text.

  | Consumer | Shows |
  |---|---|
  | Uncuffing | any reason |
  | A line or emote the player sent | any reason, sent by the server |
  | Clicking, activating and picking up | any reason except a condition's |
  | Melee attacks | any reason except a condition's, with the repeat limit `PacificationSystem` has today |
  | Do-afters, action buttons, menus, outlines, equipping | nothing new |

  "Except a condition's" keeps plain clicks silent while cuffed or stunned, as today. It also means that
  someone stunned who fails to catch an item isn't told why. The consumer tests it with
  `(GetBlocked(GetConditions(user)) & required) == 0`.
- **R29. Pickups show the reason themselves.** `TryPickup` and the methods built on it always do, as
  today. `CanPickupToHand` and `CanPickupAnyHand` do it only when asked, because menus call them too.
- **R30. Whoever owns an act retries it.** Nothing is raised when a block ends, apart from
  `CanMoveUpdatedEvent`. Code that was refused and wants to try again hooks the end of the cause, as
  `SleepingSystem` does when it stands a mob up on waking.

## 8. Speech

- **R31. One check per message, when it is sent.** No component, flag or event skips it. Every kind of
  line goes through `CanPerform` with these arguments:

  | Line | Requires | Ignoring |
  |---|---|---|
  | Typed, or spoken by code | `Speak`, or `Emote` for an emote | nothing |
  | Last Words | `Speak` | `Unconscious`, `Silenced` |
  | Typed or forced, while a grant lasts | `Speak` | `Unconscious` |
  | Gasp, deathgasp, auto-emote marked `reflex`, a hologram repeating its user's emote | `Reflex` | nothing |

  An emoticon inside a line, such as `:)`, is an emote of its own. If both are refused, only the line says
  why.

  Last Words makes the same check before it opens its dialog, because sending them also turns the player
  into a ghost. If it is refused, it shows the reason and stops.

- **R32. Forced lines** (`DamageForceSaySystem`). The server asks the client for whatever was typed when
  an awake mob is hurt badly or stunned, and when a mob falls asleep or goes from alive to crit or dead.
  The client answers with a message type of its own. Each request leaves one grant,
  `AllowNextCritSpeechComponent`, which lasts three times the ping. Falling unconscious leaves one even if
  the last request was too recent for another, because the player may have just sent a line.

  The next line from an unconscious player uses up the grant and is sent with the mask above, whether it
  was forced or came from `say` or `whisper`. Without a grant, a forced line is like any other. Emotes and
  lines spoken by code never use the grant, and neither does anyone awake.
- **R33. Reflexes aren't choices**, so they need no marker, and crit and sleep don't stop them. A
  deathgasp and a faked death still don't happen while `Silenced`, as today.
- **R34. A borg in crit is awake.** `MobStateComponent.CriticalConditions` says what crit adds. It
  defaults to `Unconscious`, and borg chassis set `[Incapacitated, Immobilized]`. A dead mob is always
  `Unconscious`.

## 9. Actions

- **R35.** `ActionComponent` has two fields: `Requires`, by default `Interact`, and `Ignoring`, by
  default `None`. `SharedActionsSystem` passes them to `CanPerform`, with the target if there is one.
  An action whose `Requires` is `None` isn't checked at all. `AlertPrototype` has the same two fields,
  checked with no target when the alert is clicked.

| Today, on an action or an alert | Becomes |
|---|---|
| neither field set | nothing to write |
| `checkCanInteract: false` | `requires: Conscious` |
| both false | `requires: None` |
| `checkConsciousness: false` | nothing to write: interacting already takes consciousness |

An ability meant to work in cuffs, such as the changeling's Biodegrade, can later become
`ignoring: Restrained`. That is a balance change of its own.

## 10. Replacing the old events

- **R36.** An act is answered by `CanPerform` or by its old events, never by both. The change that
  switches an act also deletes its old events and their handlers. A handler nobody moved then fails to
  compile instead of being skipped.
- **R37.** Every source and rule in Appendix A lands before the first act is switched. Until then they
  do nothing, because nothing asks.

While acts are being switched, `ActionBlockerSystem` keeps the methods with the most callers, and they only
forward to `MobCapabilitiesSystem`. It is deleted at the end.

## Appendix A. Sources and rules

"Same" means the acts blocked today and nothing else. Where a row says a source also stops equipping, it
means equipping yourself, because that now asks `Interact` (R4).

### A.1 Conditions

| Source | Adds | Calls `UpdateCanMove` | Change from today |
|---|---|---|---|
| `MobStateComponent`: crit, dead | `Unconscious` | on every state change | Same, except borgs (A.5) |
| `SleepingComponent` | `Unconscious` | through the stun that sleep brings | Same |
| `StunnedComponent` | `Incapacitated`, `Immobilized` | start, end | Same |
| `CuffableComponent`, cuffed | `Restrained`; `Immobilized` while pulled | on every cuff change; pull start and end | Same |
| `GhostComponent`, can't interact | `Incorporeal` | not needed | Also stops equipping |
| `AdminFrozenComponent` | `Incapacitated`, `Immobilized` | start, end | Also stops dropping and equipping |
| `VentriloquistPuppetComponent` | `Incapacitated`, `Immobilized` | start; end is missing today | Also stops attacking, throwing and equipping. The client now knows too. |
| `ReplaySpectatorComponent` (`Content.Client`) | `Incapacitated`, `Immobilized` | start, end; both missing today | Same |
| `BuckleComponent`, buckled, not relaying input | `Immobilized` | buckle, unbuckle; the relay's start and end | Same, except A.5 |
| `ClimbingComponent`, mid-climb | `Immobilized` | climb start, end | Same |
| `PilotComponent`, at a console | `Immobilized` | start, end | Same |
| `LegsParalyzedComponent` | `Immobilized` | start, end; both missing today | Same |
| `TetheredComponent` | `Immobilized` | start, end | Same |
| `ChasmFallingComponent` | `Immobilized` | start; end is missing today | Same |
| `MutedStatusEffectComponent` | `Silenced`, with its own text | not needed | Same |

### A.2 Rules on the user

| Rule | Cancels | Change from today |
|---|---|---|
| `AdminFrozenComponent`, muted | `Speak`, `Emote`, `Reflex` | Also stops Last Words and gasps |
| `VentriloquistPuppetComponent` | `Emote` | Same |
| `BeingDisposedComponent` | `Interact`, `UseHeld`, `Pickup`, `Drop`, `Attack` | The middle three are new; also stops equipping |
| `KitchenSpikeHookedComponent` | `UseHeld`, `Pickup`, `Drop`, `Throw`, `Attack`, `ChangeDirection` | Same. `Interact` stays free, so a victim can unhook themselves. |
| `BlockMovementComponent` | `ChangeDirection`; `Move` unless relaying input; `Interact`, `Pickup`, `Drop` if `BlockInteraction`; `UseHeld` if `BlockUse` | Same; `BlockInteraction` also stops equipping |
| `InputMoverComponent`, no physics body or a static one | `Move` | Same |
| `VehicleComponent`, can't run | `Move` | Same |
| `VehicleOperatorComponent`, can't operate | `Move` | Same |
| `VehicleOperatorComponent`, vehicle can attack | `Attack` on its own vehicle | Same |
| `PacifiedComponent` | `Attack` or `Disarm`, as configured | Same rule and text, shown by melee |
| `GuardianComponent` | `Attack` on its host | Same rule and text, shown by melee |
| `NPCImprintedComponent` (`Content.Server`) | `Attack` on a friend | Same |
| `StationAiHeldComponent` | `Interact` with a target other than itself that has no enabled whitelist | Same; "device not responding" shows once per click |

`ZombieComponent` revokes `Complex`, where zombification removes `ComplexInteractionComponent` today.
Making a mob sentient still adds `SpeechComponent` and `EmotingComponent`, because it changes what the mob
is. `Grant` is for abilities that can end.

### A.3 Rules on the target or used item

| Rule | Cancels | Change from today |
|---|---|---|
| `VirtualItemComponent` | `Interact` | Same |
| `SubFloorHideComponent`, hidden | `Attack`; `Interact` unless the user has `BypassInteractionChecksComponent` | Same |
| `MultiHandedItemComponent` | `Pickup` without enough free hands, with its text | Same |
| `MechComponent` | relays the event to its pilot as `MechPilotRelayedEvent<MobActionTargetAttemptEvent>`; `GuardianHostComponent` cancels an `Attack` by its guardian | Same |

### A.4 Handlers that go, and handlers that stay

- **Go**, because their system asks first (R4): the `StartPullAttemptEvent` handler of
  `MobStateComponent`; the `PointAttemptEvent` handlers of `MobStateComponent` and `SleepingComponent`;
  the equip and unequip handlers of `MobStateComponent`, `StunnedComponent`, `CuffableComponent` and
  `ReplaySpectatorComponent`.
- **Stay:** the equip handlers of `KitchenSpikeHookedComponent`; the pulling handlers of
  `BuckleComponent`, `CuffableComponent`, `AdminFrozenComponent` and `ReplaySpectatorComponent`; the
  pointing handlers of `BrainComponent`, `BorgBrainComponent` and `DNALeaderComponent`; the unbuckling
  handlers of `MobStateComponent`, `SleepingComponent` and `CuffableComponent`; every standing handler (on
  `MobStateComponent`, `SleepingComponent`, `BuckleComponent`, `KnockedDownComponent`,
  `KnockdownStatusEffectComponent`, `WormComponent` and `InsideCryoPodComponent`).
- **Become markers (R11):** the broadcast handlers of `SpeechSystem` and `EmoteSystem`.
- **Become one relay (R21):** the status-effect relays of `SpeakAttemptEvent` and `UpdateCanMoveEvent`.
- **Nobody listens today**, so they are deleted: `GettingUsedAttemptEvent`, `ThrowItemAttemptEvent`,
  `ShiverAttemptEvent`, `SweatAttemptEvent`.
- **Chat's bypasses go:** `UnblockableSpeechComponent`, `CheckIgnoreSpeechBlockerEvent` and
  `ignoreActionBlocker`. An auto-emote's `ignoreActionBlocker: true` becomes `reflex: true`.

### A.5 Other gameplay changes

| Change | Cause |
|---|---|
| A borg in crit can point and use actions that need only `Conscious`. It can already talk and emote. | R34 |
| A dead, muted or admin-muted borg can't talk. | R31 |
| A creature with no `SpeechComponent` can't give Last Words: 77 of 261 prototypes, such as foxes and penguins. | R10 |
| Hitting a mob that is already unconscious no longer sends off what its player was typing. The line was refused anyway. | R32 |
| Taking off cuffs, your own or someone else's, stops if you are stunned or fall asleep midway. | R26 |
| A failed uncuffing says what blocked it, not just that you can't. | R28 |
| Trying to speak or emote without being able to says so. | R28 |
| A spell or action that fails because its user is muted no longer adds the mute's own text. | R28 |
| Someone who stops driving while still strapped in stays put. Until now they could walk off. | R24 |
| Opening a menu no longer pops up a pacifist's "can't harm" text, or a station AI's "device not responding". | R8 |

## Appendix B. Tests

Integration tests live in `Content.IntegrationTests/Tests/ActionBlocker/`, and table tests in
`Content.Tests/Shared/ActionBlocker/`. A test for a reason also asserts that its locale key exists,
because a missing key returns its own name.

| Rules | Test | Asserts |
|---|---|---|
| R1, R10 | `MaskForgivesOnlyWhatItNames` | A cuffed mob passes `Interact` ignoring `Restrained`. It fails once stunned, once cancelled, and once the capability is revoked. |
| R3 | `NoSourcesMeansDefaults` | A bare entity passes `Interact` and fails `Speak`, `Emote` and `Complex`. |
| R4, R5 | `MobCapabilityNeighboursTest` | A brain can't point. A buckled mob can't pull its chair. Someone cuffed can't dress themselves, but others can. A mob whose knockdown ends while it sleeps stands up on waking. |
| R6 | `ConditionTable` | `GetBlocked` matches §3.1, row by row. |
| R7 | `EveryMemberHasText` | Every condition and capability has its locale key. |
| R8 | `CheckingChangesNothing` | Repeated failing checks show no popup and leave a forced-line grant in place. |
| R9 | `UserIsAlwaysAsked` | A stunned mob fails `UseHeld`, `Throw` and `Pickup` with no item given. A veto on the used item blocks. |
| R11 | `GrantAndRevoke` | A grant gives `Complex` without the marker. A revoke beats both. Ending each restores the default. |
| R12, R13 | `ReasonOrder` | Muted, cuffed and stunned: each act gives the expected text. In crit, the reason is null. |
| R14, R15 | `BadRequestsFail` | An empty request and two handlers that ask each other both log an error and answer no. |
| R16, R18, R20 | `EverySourceDeclares` | One case per row of A.1: `GetConditions` returns that row on the server and on the client, wherever the source exists. |
| R17 | `EveryRuleCancels` | One case per row of A.2 and A.3: the listed acts fail, the others pass, and a mask of every condition doesn't help. |
| R19, R23, R24 | `CanMoveStaysCurrent` | One case per source that blocks `Move`: after it starts and after it ends, `CanMove` equals a live `CanPerform(Move)`. |
| R21 | `PendingEffectIsSilent` | A delayed mute neither blocks speech nor words the reason until it starts. |
| R22 | `AttackThroughContainers` | Someone in a locker can't be hit, and can hit only the locker. A mech pilot is excepted. |
| R25 | `ClientKeepsServerCanMove` | A client that applies the cuffs' state before the end of a pull ends with the server's `CanMove`. |
| R26 | `SelfUncuffStopsWhenStunned`, `SelfUncuffFinishes` | The do-after is cancelled by a stun and not by the cuffs. |
| R27 | `DraggedItemIsNotTheTarget` | A station AI may act on a whitelisted device with a body as the used item. |
| R28 | `WhoSaysWhat` | A cuffed click shows nothing. A station AI's click on a disabled device shows one popup. A held attack on a protected target shows one popup per cooldown. |
| R29 | `PickupsExplain` | A two-handed item says why from the floor, from a bag and from an item slot. A stunned mob that fails to pick it up is told nothing, and neither is one that only checks. |
| R28, R31 | `LastWordsThroughChat`, `AdminMuteStopsLastWords`, `FoxHasNoLastWords`, `RefusedLineSaysWhy` | Sent through `ChatSystem`: a muted mob in crit is heard, a typed line isn't, and an admin mute stops both. A fox gets no dialog and is told why. So is a player whose line is refused. |
| R32 | `ForcedLineThroughChat`, `LateLineThroughChat`, `AwakeLineKeepsGrant` | An emote and a line spoken by code don't use the grant. A forced line is heard once, and the next one isn't. So is a line typed just before crit, even if the server didn't ask for one. A line from someone awake leaves the grant in place. |
| R33 | `AnimalsGasp` | A cat, which has no `EmotingComponent`, gasps in crit. It doesn't once admin-muted. |
| R34 | `CritBorg` | A crit borg talks and points but can't interact or move. Dead, it can do none of these. |
| R35 | `ActionRequirements` | Each row of the table in §9, for an action and for an alert, awake, cuffed, stunned and in crit. |
| R36 | the compiler | Once an act is switched, its old events don't exist. |
| R2, R30, R37 | review only | |
