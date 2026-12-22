#nullable enable
#pragma warning disable RA0002 // Sets up states directly, without the systems that own them.
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client.Replay.Spectator;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Cuffs;
using Content.Server.NPC.Components;
using Content.Server.Physics.Controllers;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Server.Weapons.Misc;
using Content.Shared.ActionBlocker;
using Content.Shared.Administration;
using Content.Shared.Administration.Systems;
using Content.Shared.Bed.Sleep;
using Content.Shared.Buckle;
using Content.Shared.Chasm;
using Content.Shared.Climbing.Components;
using Content.Shared.Climbing.Systems;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Disposal.Unit;
using Content.Shared.Ghost.Components;
using Content.Shared.Guardian.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Components;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Item;
using Content.Shared.Kitchen.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Puppet;
using Content.Shared.Shuttles.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Sound.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.SubFloor;
using Content.Shared.Traits.Assorted;
using Content.Shared.Vehicle.Components;
using Content.Shared.Vehicle.Systems;
using Content.Shared.Weapons.Misc;
using Content.Shared.Zombies;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests.ActionBlocker;

/// <summary>
/// What each source and rule of the game says to <see cref="MobCapabilitiesSystem"/>.
/// The cases are the rows of Appendix A in docs/mob-conditions/spec.md.
/// </summary>
[TestFixture]
[TestOf(typeof(MobCapabilitiesSystem))]
public sealed class MobCapabilitySourcesTest : InteractionTest
{
    private const string TestMob = "MobHuman";
    private const string KeyedVehicle = "MobCapabilityTestVehicle";
    private const string TestCuffs = "MobCapabilityTestCuffs";
    private const string PulledMob = "MobCapabilityTestPulledMob";
    private const string TestItem = "MobCapabilityTestItem";
    private const string Borg = "BorgChassisGeneric";
    private const string Mech = "MechRipley";
    private const string Chair = "Chair";
    private const string TetherGun = "WeaponTetherGunAdmin";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private const string ForcedSleep = "StatusEffectForcedSleeping";
    private const string Muted = "StatusEffectMuted";
    private const string MimeMuted = "StatusEffectMimeMuted";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: MobCapabilityTestVehicle
  parent: MobHuman
  components:
  - type: Vehicle
  - type: GenericKeyedVehicle
    containerId: key
    keyWhitelist:
      tags:
      - JanicartKeys
  - type: ContainerContainer
    containers:
      key: !type:ContainerSlot

- type: entity
  id: MobCapabilityTestPulledMob # the client applies the states in the order of the last three
  components:
  - type: Physics
    bodyType: KinematicController
  - type: Hands
    hands:
      hand_right:
        location: Right
    sortedHands:
    - hand_right
  - type: InputMover
  - type: Cuffable
  - type: Pullable

- type: entity
  id: MobCapabilityTestCuffs
  components:
  - type: Handcuff

- type: entity
  id: MobCapabilityTestItem
  components:
  - type: Item
";

    [SidedDependency(Side.Server)] private readonly MobCapabilitiesSystem _capabilities = default!;
    [SidedDependency(Side.Server)] private readonly ActionBlockerSystem _blocker = default!;
    [SidedDependency(Side.Server)] private readonly AdminFrozenSystem _frozen = default!;
    [SidedDependency(Side.Server)] private readonly SharedBuckleSystem _buckle = default!;
    [SidedDependency(Side.Server)] private readonly SharedContainerSystem _container = default!;
    [SidedDependency(Side.Server)] private readonly ChasmSystem _chasm = default!;
    [SidedDependency(Side.Server)] private readonly ClimbSystem _climb = default!;
    [SidedDependency(Side.Server)] private readonly CuffableSystem _cuffable = default!;
    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly MobThresholdSystem _thresholds = default!;
    [SidedDependency(Side.Server)] private readonly MoverController _mover = default!;
    [SidedDependency(Side.Server)] private readonly SharedPhysicsSystem _physics = default!;
    [SidedDependency(Side.Server)] private readonly PullingSystem _pulling = default!;
    [SidedDependency(Side.Server)] private readonly RejuvenateSystem _rejuvenate = default!;
    [SidedDependency(Side.Server)] private readonly SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private readonly ShuttleConsoleSystem _shuttleConsole = default!;
    [SidedDependency(Side.Server)] private readonly StatusEffectsSystem _status = default!;
    [SidedDependency(Side.Server)] private readonly SharedStunSystem _stun = default!;
    [SidedDependency(Side.Server)] private readonly TetherGunSystem _tether = default!;
    [SidedDependency(Side.Server)] private readonly VehicleSystem _vehicle = default!;
    [SidedDependency(Side.Client)] private readonly MobCapabilitiesSystem _cCapabilities = default!;
    [SidedDependency(Side.Client)] private readonly ActionBlockerSystem _cBlocker = default!;

    private const MobCondition Helpless = MobCondition.Incapacitated | MobCondition.Immobilized;
    private const MobCapability Hands =
        MobCapability.Interact | MobCapability.UseHeld | MobCapability.Pickup | MobCapability.Drop;

    /// <summary>
    /// Everything that is asked. A disarm is always asked together with an attack.
    /// </summary>
    private static readonly MobCapability[] Acts = Enum.GetValues<MobCapability>()
        .Where(c => c != MobCapability.None)
        .Select(c => c == MobCapability.Disarm ? MobCapability.Attack | MobCapability.Disarm : c)
        .ToArray();

    /// <param name="Adds">The conditions it declares.</param>
    /// <param name="Cancels">The acts it refuses or revokes by itself.</param>
    /// <param name="Start">Puts the mob in this state, and returns the target of its acts.</param>
    private sealed record Case(string Name, MobCondition Adds, MobCapability Cancels, Func<EntityUid, EntityUid?> Start)
    {
        public string Mob = TestMob;
        public Action<EntityUid>? End;

        /// <summary>
        /// A disarm passes, although an attack doesn't.
        /// </summary>
        public bool AllowsDisarm;

        /// <summary>
        /// The client doesn't have what it takes to answer, because the state is only sent to its owner.
        /// </summary>
        public bool OwnerOnly;

        // How the answers differ from ActionBlockerSystem's.
        public MobCapability NewlyBlocked;
        public MobCapability NewlyAllowed;
    }

    private List<Case> GetCases()
    {
        return
        [
            // A.1
            new("nothing", MobCondition.None, MobCapability.None, _ => null),
            new("crit", MobCondition.Unconscious, MobCapability.None, uid => Hurt(uid, 150)) { End = _rejuvenate.PerformRejuvenate },
            new("dead", MobCondition.Unconscious, MobCapability.None, uid => Hurt(uid, 250)) { End = _rejuvenate.PerformRejuvenate },
            new("borg in crit", Helpless, MobCapability.None, uid => Hurt(uid, 150))
            {
                Mob = Borg,
                NewlyAllowed = MobCapability.Conscious | MobCapability.Speak | MobCapability.Emote,
                End = _rejuvenate.PerformRejuvenate,
            },
            new("dead borg", MobCondition.Unconscious, MobCapability.None, uid =>
            {
                _thresholds.SetMobStateThreshold(uid, 140, MobState.Dead); // before it falls apart
                return Hurt(uid, 150);
            }) { Mob = Borg, End = _rejuvenate.PerformRejuvenate },
            new("asleep", MobCondition.Unconscious | Helpless, MobCapability.None, uid =>
            {
                SEntMan.RemoveComponent<SleepEmitSoundComponent>(uid);
                return Did(_status.TrySetStatusEffectDuration(uid, ForcedSleep));
            })
            {
                End = uid => // a mob can't be deleted while it sleeps
                {
                    _status.TryRemoveStatusEffect(uid, ForcedSleep);
                    SEntMan.RemoveComponent<SleepingComponent>(uid);
                },
            },
            new("stunned", Helpless, MobCapability.None, uid => Did(_stun.TryAddStunDuration(uid, TimeSpan.FromMinutes(1))))
            {
                End = uid => _status.TryRemoveStatusEffect(uid, SharedStunSystem.StunId),
            },
            new("cuffed", MobCondition.Restrained, MobCapability.None, Cuff),
            new("cuffed and pulled", MobCondition.Restrained | MobCondition.Immobilized, MobCapability.None, uid =>
            {
                Cuff(uid);
                return Did(_pulling.TryStartPull(SpawnHere(TestMob), uid));
            })
            {
                End = uid => _pulling.TryStopPull(uid, SComp<PullableComponent>(uid)),
            },
            new("ghost", MobCondition.Incorporeal, MobCapability.None, Add<GhostComponent>),
            new("admin ghost", MobCondition.None, MobCapability.None, uid => Add<GhostComponent>(uid, c => c.CanGhostInteract = true)),
            new("frozen", Helpless, MobCapability.None, Add<AdminFrozenComponent>) { End = Remove<AdminFrozenComponent> },
            new("puppet", Helpless, MobCapability.Emote, Add<VentriloquistPuppetComponent>)
            {
                NewlyBlocked = MobCapability.Attack,
                End = Remove<VentriloquistPuppetComponent>,
            },
            new("buckled", MobCondition.Immobilized, MobCapability.None, uid => Did(_buckle.TryBuckle(uid, uid, SpawnHere(Chair))))
            {
                End = uid => _buckle.Unbuckle(uid, null),
            },
            new("buckled driver", MobCondition.None, MobCapability.None, uid =>
            {
                Did(_buckle.TryBuckle(uid, uid, SpawnHere(Chair)));
                return Add<RelayInputMoverComponent>(uid);
            }),
            new("climbing", MobCondition.Immobilized, MobCapability.None,
                uid => Add<ClimbingComponent>(uid, c => c.NextTransition = STiming.CurTime + TimeSpan.FromMinutes(1))),
            new("done climbing", MobCondition.None, MobCapability.None, Add<ClimbingComponent>),
            new("piloting", MobCondition.Immobilized, MobCapability.None, uid => Add<PilotComponent>(uid, c => c.Console = SpawnHere(TestItem)))
            {
                OwnerOnly = true,
            },
            new("paralyzed legs", MobCondition.Immobilized, MobCapability.None, Add<LegsParalyzedComponent>) { End = Remove<LegsParalyzedComponent> },
            new("tethered", MobCondition.Immobilized, MobCapability.None, Add<TetheredComponent>),
            new("falling", MobCondition.Immobilized, MobCapability.None,
                uid => Add<ChasmFallingComponent>(uid, c => c.NextDeletionTime = STiming.CurTime + TimeSpan.FromMinutes(1))),
            new("muted", MobCondition.Silenced, MobCapability.None, uid => Did(_status.TrySetStatusEffectDuration(uid, Muted))),
            new("mime", MobCondition.Silenced, MobCapability.None, uid => Did(_status.TrySetStatusEffectDuration(uid, MimeMuted))),

            // A.2
            new("frozen and muted", Helpless, MobCapability.Speak | MobCapability.Emote | MobCapability.Reflex, uid =>
            {
                _frozen.FreezeAndMute(uid);
                return null;
            }) { End = Remove<AdminFrozenComponent> },
            new("in disposals", MobCondition.None, Hands | MobCapability.Attack, Add<BeingDisposedComponent>),
            new("on a kitchen spike", MobCondition.None,
                MobCapability.UseHeld | MobCapability.Pickup | MobCapability.Drop | MobCapability.Throw | MobCapability.Attack | MobCapability.ChangeDirection,
                Add<KitchenSpikeHookedComponent>),
            new("blocked", MobCondition.None, Hands | MobCapability.ChangeDirection | MobCapability.Move, Add<BlockMovementComponent>)
            {
                End = Remove<BlockMovementComponent>,
            },
            new("blocked movement only", MobCondition.None, MobCapability.ChangeDirection | MobCapability.Move,
                uid => Add<BlockMovementComponent>(uid, c => c.BlockInteraction = c.BlockUse = false))
            {
                End = Remove<BlockMovementComponent>,
            },
            new("blocked driver", MobCondition.None, Hands | MobCapability.ChangeDirection, uid =>
            {
                Add<RelayInputMoverComponent>(uid);
                return Add<BlockMovementComponent>(uid);
            }),
            new("static body", MobCondition.None, MobCapability.Move, uid =>
            {
                _physics.SetBodyType(uid, BodyType.Static);
                return null;
            })
            {
                End = uid => _physics.SetBodyType(uid, BodyType.KinematicController),
            },
            new("vehicle without a key", MobCondition.None, MobCapability.Move, _ => null)
            {
                Mob = KeyedVehicle,
                End = uid => Did(_container.Insert(SpawnHere("VehicleKeyJanicart"), _container.GetContainer(uid, "key"))),
            },
            new("driver without hands", MobCondition.None, MobCapability.Move, uid =>
            {
                Drive(uid);
                SEntMan.RemoveComponent<HandsComponent>(uid);
                return null;
            }),
            new("driver and vehicle", MobCondition.None, MobCapability.Attack, uid => Drive(uid)),
            new("driver and someone else", MobCondition.None, MobCapability.None, uid =>
            {
                Drive(uid);
                return SpawnHere(TestMob);
            }),
            new("pacifist", MobCondition.None, MobCapability.Attack, uid =>
            {
                Add<PacifiedComponent>(uid);
                return SpawnHere(TestMob);
            }) { AllowsDisarm = true },
            new("pacifist without a target", MobCondition.None, MobCapability.None, Add<PacifiedComponent>),
            new("pacifist who can't disarm", MobCondition.None, MobCapability.Disarm,
                uid => Add<PacifiedComponent>(uid, c => c.DisallowDisarm = true)),
            new("pacifist who can't fight", MobCondition.None, MobCapability.Attack | MobCapability.Disarm,
                uid => Add<PacifiedComponent>(uid, c => c.DisallowAllCombat = true)),
            new("guardian and host", MobCondition.None, MobCapability.Attack, uid =>
            {
                var host = SpawnHere(TestMob);
                Add<GuardianComponent>(uid, c => c.Host = host);
                return host;
            }),
            new("guardian and someone else", MobCondition.None, MobCapability.None, uid =>
            {
                Add<GuardianComponent>(uid, c => c.Host = SpawnHere(TestMob));
                return SpawnHere(TestMob);
            }),
            new("imprinted mob and friend", MobCondition.None, MobCapability.Attack, uid =>
            {
                var friend = SpawnHere(TestMob);
                Add<NPCImprintedComponent>(uid, c => c.Friendly.Add(friend));
                return friend;
            }),
            new("AI and a body", MobCondition.None, MobCapability.Interact, uid =>
            {
                Add<StationAiHeldComponent>(uid);
                return SpawnHere(TestMob);
            }),
            new("AI and itself", MobCondition.None, MobCapability.None, uid =>
            {
                Add<StationAiHeldComponent>(uid);
                return uid;
            }),
            new("AI and a device", MobCondition.None, MobCapability.None, uid =>
            {
                Add<StationAiHeldComponent>(uid);
                return SpawnWith<StationAiWhitelistComponent>();
            }),
            new("AI and a disabled device", MobCondition.None, MobCapability.Interact, uid =>
            {
                Add<StationAiHeldComponent>(uid);
                return SpawnWith<StationAiWhitelistComponent>(c => c.Enabled = false);
            }),
            new("zombie", MobCondition.None, MobCapability.Complex, Add<ZombieComponent>),

            // A.3
            new("virtual item", MobCondition.None, MobCapability.Interact, _ => SpawnWith<VirtualItemComponent>()),
            new("hidden under the floor", MobCondition.None, MobCapability.Interact | MobCapability.Attack,
                _ => SpawnWith<SubFloorHideComponent>(c => c.IsUnderCover = true)),
            new("hidden from an admin", MobCondition.None, MobCapability.Attack, uid =>
            {
                Add<BypassInteractionChecksComponent>(uid);
                return SpawnWith<SubFloorHideComponent>(c => c.IsUnderCover = true);
            }),
            new("too big to hold", MobCondition.None, MobCapability.Pickup, _ => SpawnWith<MultiHandedItemComponent>(c => c.HandsNeeded = 3)),
            new("guardian and its host's mech", MobCondition.None, MobCapability.Attack, uid =>
            {
                var host = SpawnHere(TestMob);
                Add<GuardianHostComponent>(host, c => c.HostedGuardian = uid);
                return Drive(host);
            }),
        ];
    }

    /// <summary>
    /// Sources of <see cref="GetCases"/> that tell the mover about themselves only when the game starts them,
    /// and drivers that leave their vehicle.
    /// </summary>
    private List<Case> GetMovementCases()
    {
        return
        [
            new("climbing", MobCondition.Immobilized, MobCapability.None, uid =>
            {
                var table = SpawnHere("Table");
                _transform.SetCoordinates(uid, _transform.GetMoverCoordinates(table).Offset(new Vector2(1, 0)));
                SEntMan.EnsureComponent<ClimbingComponent>(uid);
                _climb.Climb(uid, uid, table, silent: true);
                return null;
            })
            {
                End = _ => { }, // it ends by itself
            },
            new("piloting", MobCondition.Immobilized, MobCapability.None, uid =>
            {
                var console = SpawnHere("ComputerShuttle");
                SEntMan.EnsureComponent<PilotComponent>(uid);
                _shuttleConsole.AddPilot(console, uid, SComp<ShuttleConsoleComponent>(console));
                return null;
            })
            {
                End = _shuttleConsole.RemovePilot,
            },
            new("tethered", MobCondition.Immobilized, MobCapability.None, uid =>
            {
                var gun = SpawnHere(TetherGun);
                return Did(_tether.TryTether(gun, uid, null, SComp<TetherGunComponent>(gun)));
            })
            {
                End = uid =>
                {
                    var gun = SComp<TetheredComponent>(uid).Tetherer;
                    SEntMan.EventBus.RaiseLocalEvent(gun, new ActivateInWorldEvent(uid, gun, true));
                },
            },
            new("falling", MobCondition.Immobilized, MobCapability.None, uid =>
            {
                Did(_chasm.StartFalling(SpawnWith<ChasmComponent>(), uid, playSound: false, playEmote: false) != null);
                return null;
            })
            {
                End = Remove<ChasmFallingComponent>,
            },
            new("cuffed driver", MobCondition.Restrained, MobCapability.Move, uid =>
            {
                Drive(uid);
                return Cuff(uid);
            })
            {
                End = uid => _vehicle.TryRemoveOperator((uid, SComp<VehicleOperatorComponent>(uid))),
            },
            new("buckled, no longer driving", MobCondition.Immobilized, MobCapability.None, uid =>
            {
                Did(_buckle.TryBuckle(uid, uid, SpawnHere(Chair)));
                _mover.SetRelay(uid, SpawnHere(TestMob));
                Assert.That(_capabilities.CanMove(uid), "A driver can be buckled.");
                Remove<RelayInputMoverComponent>(uid);
                return null;
            })
            {
                End = uid => _buckle.Unbuckle(uid, null),
            },
            new("blocked, no longer driving", MobCondition.None, MobCapability.Move, uid =>
            {
                Add<BlockMovementComponent>(uid);
                _mover.SetRelay(uid, SpawnHere(TestMob));
                Assert.That(_capabilities.CanMove(uid), "A driver can be blocked.");
                Remove<RelayInputMoverComponent>(uid);
                return null;
            })
            {
                End = Remove<BlockMovementComponent>,
            },
        ];
    }

    #region Setup

    private EntityUid SpawnHere(string? id)
    {
        return SSpawnAtPosition(id, SEntMan.GetCoordinates(PlayerCoords));
    }

    private static EntityUid? Did(bool success)
    {
        Assert.That(success, "Failed to set up a case.");
        return null;
    }

    private EntityUid? Add<T>(EntityUid uid) where T : IComponent, new()
    {
        return Add<T>(uid, null);
    }

    private EntityUid? Add<T>(EntityUid uid, Action<T>? setup) where T : IComponent, new()
    {
        var comp = SEntMan.EnsureComponent<T>(uid);
        setup?.Invoke(comp);
        if (SEntMan.ComponentFactory.GetRegistration<T>().NetID != null)
            SEntMan.Dirty(uid, comp);
        return null;
    }

    private void Remove<T>(EntityUid uid) where T : IComponent
    {
        SEntMan.RemoveComponent<T>(uid);
    }

    private EntityUid SpawnWith<T>(Action<T>? setup = null) where T : IComponent, new()
    {
        var uid = SpawnHere(TestItem);
        Add(uid, setup);
        return uid;
    }

    private EntityUid? Hurt(EntityUid uid, int amount)
    {
        var damage = new DamageSpecifier(ProtoMan.Index(Blunt), amount);
        return Did(_damageable.TryChangeDamage(uid, damage, true));
    }

    private EntityUid? Cuff(EntityUid uid)
    {
        return Did(_cuffable.TryAddNewCuffs(uid, uid, SpawnHere(TestCuffs)));
    }

    private EntityUid Drive(EntityUid uid)
    {
        var mech = SpawnHere(Mech);
        var vehicle = SComp<VehicleComponent>(mech);
        vehicle.OperatorWhitelist = null; // it wants a humanoid
        Did(_vehicle.TrySetOperator((mech, vehicle), uid));
        return mech;
    }

    #endregion

    private (EntityUid, EntityUid?) Spawn(Case test)
    {
        var uid = SpawnHere(test.Mob);
        return (uid, test.Start(uid));
    }

    [Test, Description("Each source declares its row of A.1, on the server and on the client.")]
    public async Task EverySourceDeclares()
    {
        var spawned = new List<(Case, EntityUid)>();
        await AddGravity(); // a floating mob can't be knocked down
        await AddAtmosphere();

        await Server.WaitPost(() =>
        {
            foreach (var test in GetCases())
            {
                spawned.Add((test, SpawnHere(test.Mob)));
            }
        });

        await RunTicks(10);

        // On waking, the client removes the snoring twice and warns about it.
        await Client.WaitPost(() =>
        {
            foreach (var (_, uid) in spawned)
            {
                CEntMan.RemoveComponent<SleepEmitSoundComponent>(ToClientUid(uid));
            }
        });

        await Server.WaitAssertion(() =>
        {
            foreach (var (test, uid) in spawned)
            {
                test.Start(uid);
            }

            Check("on the server", _capabilities, uid => uid);
        });

        await RunTicks(10);

        await Server.WaitAssertion(() => Check("on the server, later", _capabilities, uid => uid));
        await Client.WaitAssertion(() =>
        {
            spawned.RemoveAll(pair => pair.Item1.OwnerOnly);
            Check("on the client", _cCapabilities, ToClientUid);
        });
        await Server.WaitPost(() =>
        {
            foreach (var (test, uid) in spawned)
            {
                test.End?.Invoke(uid);
            }
        });
        await RunTicks(5);

        return;

        void Check(string where, MobCapabilitiesSystem system, Func<EntityUid, EntityUid> convert)
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var (test, uid) in spawned)
                {
                    Assert.That(system.GetConditions(convert(uid)), Is.EqualTo(test.Adds), $"{test.Name} {where}");
                }
            }
        }
    }

    [Test, Description("Each rule refuses its acts and no others, whatever the act ignores.")]
    public async Task EveryRuleCancels()
    {
        var everything = Enum.GetValues<MobCondition>().Aggregate((a, b) => a | b);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var test in GetCases().Where(c => c.Mob != Borg))
                {
                    var (uid, target) = Spawn(test);
                    foreach (var act in Acts)
                    {
                        var cancelled = (test.Cancels & act) != 0 && !(test.AllowsDisarm && act.HasFlag(MobCapability.Disarm));
                        var blocked = cancelled || (MobCapabilitiesSystem.GetBlocked(test.Adds) & act) != 0;

                        Assert.That(_capabilities.CanPerform(uid, act, target), Is.EqualTo(!blocked), $"{test.Name}: {act}");
                        Assert.That(_capabilities.CanPerform(uid, act, target, ignoring: everything), Is.EqualTo(!cancelled), $"{test.Name}: {act}, ignoring everything");
                    }

                    test.End?.Invoke(uid);
                }
            }
        });
    }

    [Test, Description("Nobody can hit something inside a container. From inside one, you can hit only the outermost, unless you pilot it.")]
    public async Task AttackThroughContainers()
    {
        await Server.WaitAssertion(() =>
        {
            var bystander = SpawnHere(TestMob);
            var hidden = SpawnHere(TestMob);
            var bag = SpawnHere(TestItem);
            var locker = SpawnHere(TestItem);
            Did(_container.Insert(hidden, _container.EnsureContainer<Container>(bag, "test")));
            Did(_container.Insert(bag, _container.EnsureContainer<Container>(locker, "test")));

            var pilot = SpawnHere(TestMob);
            var mech = Drive(pilot);
            Did(_container.Insert(pilot, _container.GetContainer(mech, "mech-pilot-slot")));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(CanHit(bystander, locker), "bystander, locker");
                Assert.That(CanHit(bystander, bag), Is.False, "bystander, bag");
                Assert.That(CanHit(bystander, hidden), Is.False, "bystander, hidden");
                Assert.That(CanHit(hidden, locker), "hidden, locker");
                Assert.That(CanHit(hidden, bag), Is.False, "hidden, bag");
                Assert.That(CanHit(hidden, bystander), Is.False, "hidden, bystander");
                Assert.That(CanHit(hidden, null), "hidden, nobody");

                Assert.That(CanHit(pilot, bystander), "pilot, bystander");
                Assert.That(CanHit(pilot, mech), Is.False, "pilot, mech");
                Assert.That(CanHit(pilot, hidden), Is.False, "pilot, hidden");
                Assert.That(CanHit(bystander, mech), "bystander, mech");
                Assert.That(CanHit(bystander, pilot), Is.False, "bystander, pilot");
            }
        });
        return;

        bool CanHit(EntityUid user, EntityUid? target)
        {
            return _capabilities.CanPerform(user, MobCapability.Attack, target);
        }
    }

    [Test, Description("A status effect that hasn't started yet says nothing.")]
    public async Task PendingEffectIsSilent()
    {
        EntityUid uid = default;
        await Server.WaitAssertion(() =>
        {
            uid = SpawnHere(TestMob);
            Did(_status.TrySetStatusEffectDuration(uid, Muted, delay: TimeSpan.FromSeconds(1)));
            Assert.That(_capabilities.CanPerform(uid, MobCapability.Speak));
        });

        await RunSeconds(1.5f);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_capabilities.CanPerform(uid, MobCapability.Speak, out var reason), Is.False);
            Assert.That(reason, Is.EqualTo(Loc.GetString("speech-muted")));
        });
    }

    [Test, Description("The stored CanMove follows each source that blocks movement, without anyone else refreshing it.")]
    public async Task CanMoveStaysCurrent()
    {
        await AddGravity();
        await AddAtmosphere();

        var cases = GetMovementCases();
        var names = cases.Select(c => c.Name).ToHashSet();
        names.Add("driver without hands"); // nobody loses their hands while driving
        cases.AddRange(GetCases().Where(c =>
            ((MobCapabilitiesSystem.GetBlocked(c.Adds) | c.Cancels) & MobCapability.Move) != 0 && !names.Contains(c.Name)));

        var spawned = new List<(Case Test, EntityUid Uid)>();
        await Server.WaitPost(() =>
        {
            foreach (var test in cases)
            {
                spawned.Add((test, SpawnHere(test.Mob)));
            }
        });
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var (test, uid) in spawned)
                {
                    test.Start(uid);
                    Check(test, uid, false);
                }
            }
        });

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var (test, uid) in spawned)
                {
                    Assert.That(test.End, Is.Not.Null, $"{test.Name} never ends.");
                    test.End?.Invoke(uid);
                }
            }
        });
        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var (test, uid) in spawned)
                {
                    Check(test, uid, true);
                }
            }
        });

        // The only source that exists just on the client.
        await Client.WaitAssertion(() =>
        {
            var uid = CSpawnAtPosition(TestMob, CEntMan.GetCoordinates(PlayerCoords));
            CEntMan.AddComponent<ReplaySpectatorComponent>(uid);
            Assert.That(_cCapabilities.CanMove(uid), Is.False);
            CEntMan.RemoveComponent<ReplaySpectatorComponent>(uid);
            Assert.That(_cCapabilities.CanMove(uid));
            CEntMan.DeleteEntity(uid);
        });

        void Check(Case test, EntityUid uid, bool ended)
        {
            var when = ended ? "ended" : "started";
            Assert.That(_capabilities.CanPerform(uid, MobCapability.Move), Is.EqualTo(ended), $"{test.Name} {when}: live");
            Assert.That(_capabilities.CanMove(uid), Is.EqualTo(ended), $"{test.Name} {when}: stored");
        }
    }

    [Test, Description("The client keeps the server's CanMove, although it applies the cuffs before the end of the pull.")]
    public async Task ClientKeepsServerCanMove()
    {
        await AddGravity();

        var mob = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            mob = SpawnHere(PulledMob);
            Cuff(mob);
            Did(_pulling.TryStartPull(SpawnHere(TestMob), mob));
        });
        await RunTicks(10);
        Assert.That(_capabilities.CanMove(mob), Is.False);
        Assert.That(_cCapabilities.CanMove(ToClientUid(mob)), Is.False);

        await Server.WaitPost(() =>
        {
            SEntMan.Dirty(mob, SComp<CuffableComponent>(mob));
            Did(_pulling.TryStopPull(mob, SComp<PullableComponent>(mob)));
        });
        await RunTicks(10);
        Assert.That(_capabilities.CanMove(mob));
        Assert.That(_cCapabilities.CanMove(ToClientUid(mob)));
    }

    [Test, Description("Temporary: the new system answers as the old one, except where a difference is intended.")]
    public async Task OldAndNewAgree()
    {
        await AddGravity();
        await AddAtmosphere();

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var test in GetCases())
                {
                    var (uid, target) = Spawn(test);
                    Compare(test, _blocker, _capabilities, uid, target);
                    test.End?.Invoke(uid);
                }
            }
        });

        // The only source that exists just on the client.
        await RunTicks(5);
        await Client.WaitAssertion(() =>
        {
            var test = new Case("replay spectator", Helpless, MobCapability.None, _ => null);
            var uid = CSpawnAtPosition(TestMob, CEntMan.GetCoordinates(PlayerCoords));
            CEntMan.AddComponent<ReplaySpectatorComponent>(uid);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(_cCapabilities.GetConditions(uid), Is.EqualTo(test.Adds));
                Compare(test, _cBlocker, _cCapabilities, uid, null);
            }

            CEntMan.DeleteEntity(uid);
        });
    }

    private static void Compare(Case test,
        ActionBlockerSystem before,
        MobCapabilitiesSystem now,
        EntityUid uid,
        EntityUid? target)
    {
        Same(MobCapability.Interact, before.CanInteract(uid, target), now.CanPerform(uid, MobCapability.Interact, target));
        return;

        void Same(MobCapability act, bool could, bool can)
        {
            var expected = (test.NewlyBlocked & act) == 0 && (could || (test.NewlyAllowed & act) != 0);
            Assert.That(can, Is.EqualTo(expected), $"{test.Name}: {act} was {could}");
        }
    }
}
