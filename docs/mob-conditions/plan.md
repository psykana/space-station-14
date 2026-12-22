# Mob capabilities: plan

The steps from upstream's code to [spec.md](spec.md). Status lives here only: `[x]` means done. The file is
deleted when the refactor is finished. [design.md](design.md) has the reasons.

File counts are from `upstream/master` at `97ab05f658`. None of the commits since the spec's audit
(`5daf73960c`) adds, removes or changes a handler of the old events.

## 1. Approach

- **Start clean.** The code starts from `upstream/master`, not from the partial implementation on
  `mob-conditions`. That code was built on the cache, and most of it would have to be undone.
- **Add everything first, then switch one act at a time.** Steps 1 and 2 only add code that nothing asks.
  Each later step switches a few acts and deletes their old events, so a forgotten handler fails to compile
  (R36). The game works after every step.
- **Compare before switching.** Step 2 adds a temporary test, `OldAndNewAgree`. For every source in
  Appendix A it asks both systems about every act, and it lists the few differences that are intended. A
  switch deletes its acts from that test together with their events.
- **Leave the busiest call sites for last.** `CanInteract`, `CanMove` and `UpdateCanMove` have 89 calls in 53
  files. Until step 13, those three methods forward to the new system. Every other method goes in the step
  that switches its act.

Reused from `mob-conditions`:
- the text in `mob-conditions.ftl` for the six conditions that remain, and for `Complex`;
- from `MobConditionTest`, the helpers that cuff, stun, mute, put to sleep and kill the test mob, and the
  tests for Last Words, forced lines, muting, waking up and the client's `CanMove`;
- from `MultiHandedItemTest`, the test for picking up from storage.

## 2. Order

| # | Step | Needs | Files | What players notice |
|---|---|---|---|---|
| 1 | Core | | 6 new | nothing |
| 2 | Sources and rules | 1 | about 30 | nothing |
| 3 | Turning and throwing | 2 | 13 | puppets can't throw |
| 4 | Picking up, dropping, using | 2 | 22 | admin freeze stops dropping; disposals stop all three |
| 5 | Interacting and being conscious | 2 | about 22 | a borg in crit can use actions that need no hands, such as screaming; the AI's "device not responding" shows once per click |
| 6 | Uncuffing | 5 | 5 | uncuffing yourself stops when you are stunned, and a refusal says why |
| 7 | Pointing, pulling, equipping | 5 | 7 | a borg in crit can point; ghosts, puppets, `BlockInteraction` users, and people frozen by an admin or inside disposals can't equip themselves |
| 8 | Actions and alerts | 5 | 9 | nothing |
| 9 | Attacking and disarming | 2 | 20 | puppets can't attack; menus stop showing a pacifist's text |
| 10 | Speech | 2, 7 | about 36 | the speech rows of A.5 |
| 11 | Complex interaction | 2 | 16 | nothing |
| 12 | Movement | 2 | 18 | someone who stops driving while still strapped in stays put |
| 13 | Cleanup | all | 53 | nothing |

Steps 3, 4, 5, 9, 11 and 12 don't depend on each other. They do delete neighbouring lines in the same
source files, so do them one after another on one branch.

## 3. Steps

### Step 1. Core

- [x] `ActionBlocker/MobCondition.cs`: both enums (spec §3).
- [x] `ActionBlocker/MobActionEvents.cs`: both events. `Add`, `Grant`, `Revoke` and `Cancel` ignore a source
  whose life stage is `Stopping` or later (R19).
- [x] `ActionBlocker/MobCapabilitiesSystem.cs`: `CanPerform`, `GetConditions` and `GetBlocked`, with the marker
  lookup (R11), the container rule (R22) and the depth limit (R15). A check allocates nothing unless it
  returns a reason.
- [x] `mob-conditions.ftl`: a line for every condition and capability.
- [x] Tests: `ConditionTable`, `EveryMemberHasText`, `NoSourcesMeansDefaults`, `GrantAndRevoke`,
  `BadRequestsFail`, `MaskForgivesOnlyWhatItNames`, `UserIsAlwaysAsked`, `ReasonOrder`. They use a source that exists only in the tests. No game source grants anything yet.

### Step 2. Sources and rules

- [x] One handler for each row of A.1, A.2 and A.3.
- [x] The status-effect relay (R21) and the mech's relay to its pilot.
- [x] `MobStateComponent.CriticalConditions`, set in `base_borg_chassis.yml` (R34). The xenoborg chassis
  inherits it.
- [x] `Content.Client/Puppet/VentriloquistPuppetSystem.cs`. Puppets had no client system, so the client
  didn't know they were blocked (R20).
- [x] `ZombieComponent` revokes `Complex`. Zombification keeps removing the marker until step 11.
- [x] Tests: `EverySourceDeclares`, `EveryRuleCancels`, `PendingEffectIsSilent`, and the temporary
  `OldAndNewAgree`.

`OldAndNewAgree` expects exactly these differences:

| Source | Blocks only in the new system | Blocks only in the old one |
|---|---|---|
| Admin freeze | `Drop` | |
| Puppet | `Throw`, `Attack` | |
| Disposals | `UseHeld`, `Pickup`, `Drop` | |
| Borg in crit | | `Conscious`, `Speak`, `Emote` |

### Step 3. Turning and throwing

The smallest switch, to prove the method.

- [x] Move the 6 calls of `CanChangeDirection` and `CanThrow` to `CanPerform`, passing the thrown item as
  `used`.
- [x] Delete `ChangeDirectionAttemptEvent`, `ThrowAttemptEvent` and `ThrowItemAttemptEvent`, with their
  handlers.

### Step 4. Picking up, dropping, using

- [x] Move the 12 calls of `CanPickup`, `CanDrop` and `CanUseHeldEntity`.
- [x] `CanPickupToHand` and `ItemSlotsSystem.TryEject` show the reason (R28, R29). `MultiHandedItemSystem`
  stops showing its own popup.
- [x] Delete `PickupAttemptEvent`, `GettingPickedUpAttemptEvent`, `DropAttemptEvent`, `UseAttemptEvent` and
  `GettingUsedAttemptEvent`.
- [x] Test: `PickupsExplain`.

### Step 5. Interacting and being conscious

- [x] `ActionBlockerSystem.CanInteract` forwards to `CanPerform(user, Interact, target)`.
- [x] Move the 6 calls of `CanConsciouslyPerformAction`.
- [x] `SharedInteractionSystem` shows the reason for a click, except a condition's. The station AI's handler
  stops showing "device not responding" itself.
- [x] `DragDropSystem.ValidDragDrop` passes the dragged entity as `used`, instead of raising the target's
  event by hand (R27).
- [x] Delete `InteractionAttemptEvent`, `GettingInteractedWithAttemptEvent` and `ConsciousAttemptEvent`.
- [x] Tests: `DraggedItemIsNotTheTarget`, and the click cases of `WhoSaysWhat`.

### Step 6. Uncuffing

- [x] Add `DoAfterArgs.Ignoring`. `SharedDoAfterSystem` passes it to `CanPerform`, together with the do-after's
  target.
- [x] `TryUncuff` asks `CanPerform` directly, forgiving `Restrained` when you uncuff yourself. `Uncuff` doesn't
  ask: its check never ran, because the event wasn't broadcast, and freedom implants and changelings rely on
  breaking cuffs while stunned.
- [x] The do-after sets the same mask and drops `RequireCanInteract = false`.
- [x] Delete `UncuffAttemptEvent`, which only the cuffs listen to, and the switching of `CanStillInteract`
  inside its handler.
- [x] Test: `SelfUncuffStopsWhenStunned`.

### Step 7. Pointing, pulling, equipping

- [x] `SharedPointingSystem` asks `Conscious` before it raises `PointAttemptEvent`.
- [x] `CanEquip` and `CanUnequip` ask `Interact` when the actor is the target. Forced equips skip both methods,
  as today.
- [x] Pulling already asks. Delete the handlers listed under "Go" in A.4.
- [x] Test: `MobCapabilityNeighboursTest`.

### Step 8. Actions and alerts

- [x] `Requires` and `Ignoring` replace `CheckCanInteract` and `CheckConsciousness` on `ActionComponent` and
  `AlertPrototype` (R35).
- [x] Migrate the prototypes:

| Becomes | Prototypes |
|---|---|
| `requires: Conscious` | `ActionChangelingBiodegrade`, `ActionScream`, `ActionActivateFreedomImplant`, `ActionActivateEmpImplant`, `ActionActivateScramImplant`, `ActionToggleWagging`, `ActionStethoscope`; the alerts `Fire` and `Handcuffed` |
| `requires: None` | `ActionChangelingStasis`, `ActionChangelingLastResort`, `ActionChangelingRapidRecovery`, `ActionChangelingAdaptiveCamouflage`, `BaseMentalAction` and what inherits it, such as `ActionGhostBoo` |

- [x] Test: `ActionRequirements`.

### Step 9. Attacking and disarming

- [x] Move the 7 calls of `CanAttack`. A disarm asks `Attack | Disarm`. The weapon is `used`.
- [x] `SharedMeleeWeaponSystem` shows the reason, except a condition's. The repeat limit moves from
  `PacifiedComponent` and `GuardianComponent` to two fields on `MeleeWeaponComponent` that aren't networked.
  `PacifiedComponent` keeps its own for guns.
- [x] Delete `AttackAttemptEvent` and `GettingAttackedAttemptEvent`. `CanAttackFromContainerEvent` stays.
- [x] Tests: `AttackThroughContainers`, and the melee cases of `WhoSaysWhat`.

### Step 10. Speech

The riskiest step. The new message for forced lines can go first, as a PR of its own: until the rest lands, the
server handles it like a typed line.

- [x] Replace the `ignoreActionBlocker` parameters with a `MobCapability` and a `MobCondition` mask. This also
  fixes an upstream bug: `TrySendInGameICMessage` passes the bool where `SendEntityEmote` expects `hideLog`,
  so a borg's typed emoticon is missing from the admin log.
- [x] Check once per message (R31). `TryEmoteWithChat` checks twice today.
- [x] Use the mask table in R31 for typed lines, Last Words, forced lines and reflexes. Refused players are
  told why.
- [x] Give forced lines a network message of their own (R32). It must still respect the chat rate limit, the
  selected channel and the prefix, which the chat box handles today.
- [x] Move the 9 calls of `CanSpeak` and `CanEmote`.
- [x] Delete `SpeakAttemptEvent`, `EmoteAttemptEvent`, `CheckIgnoreSpeechBlockerEvent` and
  `UnblockableSpeechComponent`. In `auto_emotes.yml`, `ignoreActionBlocker` becomes `reflex`.
- [x] Tests: `LastWordsThroughChat`, `ForcedLineThroughChat`, `AnimalsGasp`, `CritBorg`, and
  `CheckingChangesNothing`.

### Step 11. Complex interaction

- [x] Move the 16 calls of `CanComplexInteract` to `CanPerform(user, Complex)`.
- [x] Zombification stops removing `ComplexInteractionComponent`.

### Step 12. Movement

- [x] `UpdateCanMove` stores the answer to `CanPerform(uid, Move)`. It returns early while the client applies
  server state, except for client-side entities (R25).
- [x] Add the missing calls: `LegsParalyzedComponent` and `ReplaySpectatorComponent` at start and end,
  `VentriloquistPuppetComponent` and `ChasmFallingComponent` at the end. This is a fix of its own and could go
  upstream at any time.
- [x] Delete `UpdateCanMoveEvent`. `CanMoveUpdatedEvent` stays.
- [x] Tests: `CanMoveStaysCurrent`, `ClientKeepsServerCanMove`.
- [ ] By hand: drive a vehicle and a mech, ride a wheelchair, and fly a shuttle.
  With paralysed legs the wheelchair should not move: since #43525 upstream ignores a driver who can't move.

### Step 13. Cleanup

- [x] Move the 89 remaining calls. This is a rename, except that dragging someone onto a table now asks once,
  with them as the used item (R27).
- [x] Delete `ActionBlockerSystem`, `OldAndNewAgree`, and `ShiverAttemptEvent` and `SweatAttemptEvent`, which
  nobody listens to.

## 4. Before a step counts as done

1. `git grep` finds none of the names the step deletes.
2. The tests in `Tests/ActionBlocker/` pass, and so does the whole integration suite.
3. The YAML linter passes, if the step changed a prototype.
4. Every change players notice is in the table above and in Appendix A. Anything else is a bug.

## 5. Landing upstream

- **Ask first.** Before step 3 goes up, show maintainers the spec and the list of gameplay changes (Q7). If they
  refuse some of them, the matching rows of Appendix A change, not the model.
- **Steps 1 to 3 are one PR**, so that nothing lands unused. It is large by upstream's standards: half of the
  last 300 commits touch 2 files or fewer, and nine in ten touch 13 or fewer. Keep the three steps as
  separate commits so it can be read in order.
- **After that, one PR per step.** Each one lists the events it removes under "Breaking changes", and the
  changes players notice in its changelog.

## 6. Open questions

| # | Question | Needed by |
|---|---|---|
| Q7 | Do maintainers accept the gameplay changes in Appendix A? | the first upstream PR |
| Q4 | May a cuffed mob struggle out of a container? `EscapeInventorySystem` asks `Interact`, so today it can't. Forgiving `Restrained` would allow it. | nothing; it is a balance change of its own |

Later, and not part of this plan: UI tiers ([ui-tiers.md](ui-tiers.md)), dropping items because of a condition,
and replacing `CheckIncapacitatedCuffEvent` with `GetConditions`.
