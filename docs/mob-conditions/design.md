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

Rounds reach 80 players and more, so the benchmark makes one tick's checks for 100 `MobHuman` entities. Each
is checked twice: once as a running do-after would, and once as turning in combat mode would. The processor's
cache is cleared before every tick, because the rest of the game uses it in between. A tick lasts 33,333 µs,
and the limit set beforehand was 1% of it, 333 µs.

| 100 busy humans, one tick | Plain | Three status effects each | All cuffed and stunned |
|---|---|---|---|
| `ActionBlockerSystem` | 27 µs | 27 µs | 29 µs |
| **`MobCapabilitiesSystem`** | **50 µs** | **76 µs** | **84 µs** |
| Share of the tick | 0.15% | 0.23% | 0.25% |

Measured on the finished code: Release build, .NET 10, Ryzen 7 7800X3D. The old system is deleted, so its row
comes from a copy of its events and handlers. The benchmark isn't in the repository, and nobody has measured
a live round.

- **It costs 2 to 3 times what the old system did.** The worst case is still a quarter of the limit. At
  0.4 µs a check, the limit allows about 800 checks per tick.
- **A do-after's own range check costs far more**, about 9 µs each time.
- **The cost comes from handlers, not events.** One event reaches every source on the mob, including those
  the act doesn't care about, and is passed on to each status effect.
- **Asking for the reason costs more only when something blocks**, because the text is looked up then. That
  about doubles the check on a mob that is cuffed and stunned.
- **Storing conditions would be faster.** With a warm cache, a prototype of the previous spec took 1 to 3 µs
  for 200 checks. This code takes 18 to 34 µs in the same test.
- **If effects ever become the cost**, the relay can skip acts no effect blocks. In the prototype, that cut
  the case with three effects by about a quarter. It isn't needed now.

**How often it runs.** Most checks run once per click, message, attack or menu. Every tick, the server runs
one for each active do-after, pilot and turning combatant. Walking adds none, because `CanMove` is stored.
While you drag something, the client runs one four times a second for each entity near the cursor. All of
these asked live before, too.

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
