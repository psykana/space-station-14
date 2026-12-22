# Mob capabilities: design

Why [spec.md](spec.md) looks the way it does. The spec owns every table and rule, and this document cites
its rules by id. "Today" means upstream at `5daf73960c`, before this work.

## 1. The problem

`ActionBlockerSystem` asks "can this mob pick this up?" by raising an event for that one act. Every system
that might object subscribes to that event, and to a separate one for every other act. That is 93
handlers in 30 files. Most of them only say "no". Stun has eight, one for each act it blocks, and crit has
ten.

- **What a cause blocks is written nowhere.** Adding an act means editing every blocker, and adding a
  blocker means listing every act. Each list drifts: the ventriloquist's puppet can attack, and admin
  freeze lets you drop.
- **Nobody knows why something was blocked.** The answer is yes or no. A handler that wants to explain
  itself shows a popup from inside the question, so asking twice shows it twice.
- **Nothing can be forgiven.** To let you uncuff yourself, the cuffs switch themselves off, ask, and switch
  back on. Borg speech, gasps and Last Words skip the check altogether, so they ignore muting too.

## 2. What tgstation does

In tg, a source adds a trait such as `TRAIT_INCAPACITATED`. One table turns traits into blocked abilities,
and a call site says what it tolerates with `INCAPACITATED_IGNORING(mob, flags)`.

We take three things from it:
- A source says what is wrong, not what that blocks.
- One table says what each condition blocks.
- The act says what it forgives.

We don't take its bookkeeping. tg stores traits per source and changes them as sources come and go. A
missed removal blocks a mob for good. SS14 components already hold that state, so we ask them.

## 3. The design

**Ask live.** The answer is worked out from the components each time. It can't be stale, no source has to
announce a change, and an entity that nobody prepared is still answered correctly.

**One event on the user.** A source answers every act with one handler. The 93 handlers become 31.

**`Add` or `Cancel`.** The two calls separate what may be forgiven from what may not:
- `Add` states a condition. It can be forgiven, comes with a reason, and blocks what the table says.
- `Cancel` blocks exactly the acts the handler tests for, and nothing can forgive it. It suits an admin
  mute, a rule about the target, and a kitchen spike that must leave its victim able to unhook themselves.

**Conditions don't imply each other.** Each row of the table lists everything it blocks. Forgiving one row
can't change another, so masks need one rule.

**`CanMove` stays stored.** Movement reads it every tick for every moving mob. It is the one answer that can
go stale, so it gets a test per source (R24).

**Standing stays out.** "May this mob be upright?" and "may it try to get up?" are asked by the standing and
knockdown systems, which also need data back, such as whether to turn off auto-stand. The previous version
answered both here, and mobs stopped getting up after sleep.

**What a mob can do at all is still a component.** `SpeechComponent`, `EmotingComponent` and
`ComplexInteractionComponent` are the defaults. Sources grant and revoke on top without touching them, so
an ended effect leaves the mob as it was. Granting can't override a revoke, so no item gives a zombie its
dexterity back.

**A gasp isn't an emote.** Today gasps skip the check. Making them an `Emote` that forgives
`Unconscious` would silence the 205 prototypes that gasp or deathgasp today without an
`EmotingComponent`, cats and monkeys among them. `Reflex` is a separate act that needs no marker, and an
admin mute still stops it.

## 4. Is this new to the game?

The combination is. Nothing else gathers conditions, reasons and vetoes in one event and then forgives some
of them. Each half is common:
- **Asking live:** every `ActionBlockerSystem` check. `GetMeleeDamageEvent` on every hit.
  `GetStatusIconsEvent`, which the client raises for every visible mob on every frame.
- **Sources adding to an event:** `RefreshMovementSpeedModifiersEvent`. It stores its result, because
  movement reads it every tick. `CanMove` is stored for the same reason.

## 5. What it costs

Measured with a throwaway benchmark (Release build, .NET 10, real `MobHuman` entities, each checking an item
of its own). One operation is 200 checks, a busy server's worth for one tick. A tick lasts 33,333 µs, and the
limit set beforehand was 1% of it, 333 µs. The benchmark isn't in the repository.

| 200 checks | Plain human | With three status effects | Cuffed and stunned |
|---|---|---|---|
| Today: three events | 9 µs | 9 µs | 9 µs |
| Previous spec: stored conditions | 3 µs | 3 µs | 1 µs |
| **This spec: live** | **13 µs** | **33 µs** | **26 µs** |
| This spec, asking for the reason | 14 µs | 37 µs | 60 µs |
| *For scale: the range check a do-after makes anyway* | *2,131 µs* | *1,938 µs* | *1,997 µs* |

- **Live is slower than both alternatives:** 1.4 times today's cost on a plain human and 3.7 times with
  three effects. Storing conditions would be 4 to 30 times cheaper than live.
- **It doesn't matter at this size.** The worst case that had to pass is 0.1% of a tick, ten times under the
  limit. A do-after's own range check costs about 60 times more.
- **The cost comes from handlers, not events.** One event reaches every source on the mob, including those
  the act doesn't care about, and is passed on to each status effect.
- **If effects ever become the cost**, the relay can skip acts no effect blocks. That measured 24 µs instead
  of 33. It isn't needed now.

These checks run once per click, message or attack. Every tick, they run once for each active do-after,
pilot and turning combatant. While you drag something, they run four times a second for each entity near the
cursor. All of these ask live today.

## 6. What we lose

- **No event when a condition starts or ends.** Closing windows or dropping items when someone passes out
  has to hook the cause.
- **No stored conditions to look at in VV.** `GetConditions` answers instead, for example from a debug
  command.
- **Movement still has to be announced.** A source that blocks `Move` must call `UpdateCanMove`, as today.
- **Standing has no masks or reasons.**

## 7. Rejected alternatives

| Alternative | Why not |
|---|---|
| **Store conditions; sources call `Refresh`** (the previous version) | The fastest option, but the saving is too small to notice. In return, one missed or late refresh gives a wrong answer until the next one. Preventing that took about 30 rules and a component on every mob, and the branch still had a client that kept an old `CanMove` after a stun. |
| **Sources push and pop conditions**, as tg does | Needs an owner for every entry, and a missed removal blocks a mob for good. |
| **Keep the separate events and share handlers** | Nothing can be forgiven, there are no reasons, and every blocker still lists every act. |
| **Let conditions imply conditions** (the previous version's cascade) | It says the same thing as the table in a second way. It also needs rules for what a mask does to an implied condition, and it is what stopped mobs standing up after sleep. |
| **Capability profiles as prototypes** | A prototype type and an edit to every mob, to hold what three marker components already say. |
| **A condition that no mask may name**, for the admin mute | Nothing stops a mask written in C# from naming it. `Cancel` can't be forgiven at all. |
| **Entity conditions** (`EntityCondition`), as action requirements use | Each check raises an event per condition and allocates. It has no masks, and anyone can add to the vocabulary. It suits "has 20 chemicals", checked when a button is pressed. |

## 8. Earlier decisions this changes

| Decision | Now | What it costs |
|---|---|---|
| Conditions are cached | Live answers | The time in §5 |
| Innate capabilities are an immutable prototype | The entity prototype's marker components | `ComplexInteractionComponent` stays |
| An unforgivable block is a condition nobody ignores | `Cancel` | It gives no default reason |
| Keep `PullBlocked` | Gone; pulling asks `Interact` | Nothing can ask "is pulling blocked?" separately |
| Generic events carry a payload | The events stay, without the payload | A disarm is a capability, and the weapon is the used item |
| A changed event for capabilities, and a list of the ones that may change | Gone with the cache and the profiles | See §6 |
| `MobCapabilitiesComponent` | Gone | See §6 |

**Kept:** a mask forgives only what it names; only the act declares what it ignores; popups come from
consumers only; a forced line is its own message; `CanShiver` and `CanSweat` stay deleted; there is no
deprecation window; UI tiers come later.

## 9. Later

- **UI access tiers:** [ui-tiers.md](ui-tiers.md).
- **Hearing.** Players in crit or asleep still receive chat, because `ChatSystem.GetRecipients` filters only
  by range and map.
- **Dropping items** as a consequence of a condition. Today it hangs off crit in `MobStateSystem`.
