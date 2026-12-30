using System;
using Snowstorm.Combat;
using Snowstorm.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;

namespace Snowstorm.Pursuit.Editor
{
    public static class DamageAggroChecks
    {
        private const string Menu = "Tools/Snowstorm/9.4B.2/";

        private static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("9.4B.2 FAIL | " + message);
        }

        private static void CheckOwnership()
        {
            using var world = new World("Snowstorm 9.4B.2 shot ownership");
            EntityManager em = world.EntityManager;
            var spawn = WorldExtensions.CreateSystem<global::ProjectileSpawnSystem>(world);
            Entity prefab = em.CreateEntity(typeof(Unity.Entities.Prefab), typeof(LocalTransform), typeof(PhysicsVelocity));
            em.SetComponentData(prefab, LocalTransform.Identity);
            Entity config = em.CreateEntity(typeof(global::ProjectileSettings));
            em.SetComponentData(config, new global::ProjectileSettings { Prefab = prefab });
            Entity a = em.CreateEntity(typeof(PursuitTarget));
            Entity b = em.CreateEntity(typeof(PursuitTarget));
            Entity requestA = em.CreateEntity(typeof(global::ProjectileSpawnRequest), typeof(ProjectileOwner));
            Entity requestB = em.CreateEntity(typeof(global::ProjectileSpawnRequest), typeof(ProjectileOwner));
            em.SetComponentData(requestA, new ProjectileOwner { Player = a });
            em.SetComponentData(requestB, new ProjectileOwner { Player = b });
            em.CreateEntity(typeof(global::ProjectileSpawnRequest));
            world.SetTime(new Unity.Core.TimeData(0.02, 0.02f));
            spawn.Update(world.Unmanaged);
            em.CompleteAllTrackedJobs();
            using var projectiles = em.CreateEntityQuery(ComponentType.ReadOnly<global::ProjectileLifetime>());
            using var shots = projectiles.ToEntityArray(Allocator.Temp);
            int fromA = 0, fromB = 0, unowned = 0;
            for (int i = 0; i < shots.Length; i++)
            {
                if (!em.HasComponent<ProjectileOwner>(shots[i])) { unowned++; continue; }
                Entity owner = em.GetComponentData<ProjectileOwner>(shots[i]).Player;
                if (owner == a) fromA++;
                if (owner == b) fromB++;
            }
            Require(shots.Length == 3 && fromA == 1 && fromB == 1 && unowned == 1,
                "spawn must preserve both shooters and leave unowned shots unowned");
        }

        // Use real targeting and melee jobs. Inject HP losses and knockback state directly
        // so the results never depend on aim, collision timing, steering or swarm density.
        [MenuItem(Menu + "Run damage aggro test")]
        public static void Controlled()
        {
            CheckOwnership();
            using var world = new World("Snowstorm 9.4B.2 isolated check");
            EntityManager em = world.EntityManager;
            var targeting = WorldExtensions.CreateSystem<EnemyTargetingSystem>(world);
            var melee = WorldExtensions.CreateSystem<MeleeCombatSystem>(world);
            Entity config = em.CreateEntity(typeof(HordeAggroSettings));
            var settings = HordeAggroSettings.Defaults;
            settings.Percent = 30;
            settings.Maximum = 2;
            settings.ProximityBonus = 35f;
            settings.DamageMemorySeconds = 5f;
            em.SetComponentData(config, settings);
            Entity core = em.CreateEntity(typeof(CoreTarget));
            em.SetComponentData(core, new CoreTarget { Position = new float3(20f, 0f, 0f) });
            Entity session = em.CreateEntity(typeof(CombatVitals), typeof(CombatArena));
            em.SetComponentData(session, new CombatVitals { PlayerHP = 100, CoreHP = 1000 });

            Entity PlayerAt(float x)
            {
                Entity player = em.CreateEntity(typeof(PursuitTarget));
                em.SetComponentData(player, new PursuitTarget { Position = new float3(x, 0f, 0f) });
                return player;
            }

            Entity a = PlayerAt(0f);
            Entity b = PlayerAt(40f);
            var enemies = new Entity[10];
            void Place(int i, float x)
            {
                em.SetComponentData(enemies[i], LocalTransform.FromPosition(new float3(x, 0f, 0f)));
            }
            for (int i = 0; i < enemies.Length; i++)
            {
                Entity e = em.CreateEntity(typeof(Pursuer), typeof(LocalTransform), typeof(EnemyTarget), typeof(EnemyAggro));
                enemies[i] = e;
                em.AddBuffer<DamageCredit>(e);
                em.SetComponentData(e, new EnemyAggro { AcquireRadius = 6f, DisengageRadius = 10f });
                Place(i, i < 2 ? i + 1 : 12 + i);
            }

            double now = 0;
            void Tick(float dt = 0.21f, bool combat = false)
            {
                now += dt;
                world.SetTime(new Unity.Core.TimeData(now, dt));
                targeting.Update(world.Unmanaged);
                if (combat) melee.Update(world.Unmanaged);
                em.CompleteAllTrackedJobs();
            }
            void Hit(int i, Entity source, float before, float after)
            {
                Entity e = enemies[i];
                bool locked = em.GetComponentData<EnemyAggro>(e).CoreCommitted;
                DamageAggro.RecordLoss(em.GetBuffer<DamageCredit>(e), source, before, after,
                    locked, now, settings.DamageMemorySeconds);
            }
            void Expect(string label, Func<int, Entity> selected)
            {
                for (int i = 0; i < enemies.Length; i++)
                {
                    Entity expected = selected(i);
                    var t = em.GetComponentData<EnemyTarget>(enemies[i]);
                    var kind = expected == Entity.Null ? EnemyTargetType.Core : EnemyTargetType.Player;
                    Require(t.HasTarget && t.Type == kind && t.PlayerEntity == expected,
                        $"{label}, enemy {i}, expected {kind} {expected}, found {t.Type} {t.PlayerEntity}");
                }
            }

            Tick();
            Expect("proximity only", i => i < 2 ? a : Entity.Null);
            Hit(2, b, 100, 80);
            Tick();
            Expect("one graze against a full pool", i => i < 2 ? a : Entity.Null);
            Hit(2, b, 80, 55);
            Hit(2, a, 55, 43);
            Tick();
            Expect("sustained damage beats proximity and a weaker attacker",
                i => i == 0 ? a : i == 2 ? b : Entity.Null);
            Tick(5.2f);
            Expect("priority expires", i => i < 2 ? a : Entity.Null);

            Place(0, 11f);
            Place(1, 12f);
            Place(2, 8f);
            Tick();
            Expect("outside acquire", i => Entity.Null);
            Hit(2, a, 43, 38);
            Hit(3, Entity.Null, 100, 60);
            Hit(4, a, 100, 100);
            Hit(5, b, 100, 0);
            Tick();
            Expect("one ranged hit with a free slot", i => i == 2 ? a : Entity.Null);
            Require(em.GetBuffer<DamageCredit>(enemies[3]).Length == 0 &&
                em.GetBuffer<DamageCredit>(enemies[4]).Length == 0 &&
                em.GetBuffer<DamageCredit>(enemies[5]).Length == 0, "unowned, zero or lethal loss recorded");
            Tick(5.2f);
            Expect("ranged pull never entered acquire radius", i => Entity.Null);

            // Ten simultaneous nonlethal losses. All are beyond proximity and share two slots.
            for (int i = 0; i < 10; i++)
                Hit(i, i % 2 == 0 ? a : b, 100, 80 - i);
            Tick();
            Expect("absolute cap", i => i == 9 ? b : i == 8 ? a : Entity.Null);
            settings.Maximum = 10;
            settings.Percent = 20;
            em.SetComponentData(config, settings);
            Tick();
            Expect("percentage cap", i => i == 9 ? b : i == 8 ? a : Entity.Null);
            settings.Maximum = 0;
            em.SetComponentData(config, settings);
            Tick();
            Expect("zero slots despite damage", i => Entity.Null);
            settings.Maximum = 2;
            em.SetComponentData(config, settings);
            em.DestroyEntity(b);
            b = PlayerAt(40f);
            Tick();
            Expect("new life does not inherit damage", i => i == 8 || i == 6 ? a : Entity.Null);
            Tick(5.2f);
            Expect("return to Core", i => Entity.Null);

            // Only enemy 8 can attack. Its position equals the Core's position.
            Entity guard = enemies[8];
            em.AddComponentData(guard, new PhysicsVelocity());
            em.AddComponentData(guard, new PursuitMotion());
            em.AddComponentData(guard, new MeleeAttack { Reach = 1.75f, Windup = 0.35f, Cooldown = 1f, Damage = 5 });
            bool Locked() => em.GetComponentData<EnemyAggro>(guard).CoreCommitted;
            float Windup() => em.GetComponentData<MeleeAttack>(guard).WindupLeft;
            Tick(0.05f, true);
            Require(Locked() && Windup() > 0f, "first Core windup did not commit");
            Hit(8, a, 72, 50);
            em.SetComponentData(a, new PursuitTarget { Position = new float3(20f, 0f, 0f) });
            Tick(0.21f, true);
            Require(Locked() && Windup() > 0f && Windup() < 0.35f &&
                em.GetComponentData<EnemyTarget>(guard).Type == EnemyTargetType.Core,
                "ordinary damage or proximity stole a swing");
            Hit(8, a, 50, 10);
            Place(8, 25f);
            em.SetComponentData(guard, new PursuitMotion { CoastRemaining = 1f, Recovering = true });
            Tick(0.21f, true);
            Require(Locked() && Windup() == 0f && em.GetComponentData<CombatVitals>(session).CoreHP == 1000,
                "knockback must interrupt without landing the hit");
            // Move the player beside the airborne enemy. The Core must still own it.
            em.SetComponentData(a, new PursuitTarget { Position = new float3(25f, 0f, 0f) });
            Tick(0.21f, true);
            var returnTarget = em.GetComponentData<EnemyTarget>(guard);
            Require(returnTarget.HasTarget && returnTarget.Type == EnemyTargetType.Core &&
                returnTarget.PositionXZ.x == 20f, "knocked enemy failed to target Core");
            em.SetComponentData(guard, new PursuitMotion());
            Place(8, 20f);
            Tick(0.21f, true);
            Require(Windup() == 0.35f, "return must start a fresh swing");
            Tick(0.21f, true);
            Tick(0.21f, true);
            Require(Locked() && em.GetComponentData<CombatVitals>(session).CoreHP == 995,
                "resumed Core strike or cooldown commitment failed");
            em.DestroyEntity(core);
            Tick();
            Require(!Locked() && em.GetComponentData<EnemyTarget>(guard).PlayerEntity == a,
                "commitment must release when Core is absent");
            Debug.Log("9.4B.2 PASS | ranged pulls, decay, shared cap, shooter identity, respawn, Core swing and recovery.");
        }

        [MenuItem(Menu + "Count live damage aggro")]
        public static void Count()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (!EditorApplication.isPlaying || world == null || !world.IsCreated)
            {
                Debug.LogWarning("Enter Play Mode and wait for the horde to spawn.");
                return;
            }
            EntityManager em = world.EntityManager;
            using var configs = em.CreateEntityQuery(ComponentType.ReadOnly<HordeAggroSettings>());
            using var horde = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Pursuer>(), ComponentType.ReadOnly<EnemyTarget>(),
                    ComponentType.ReadOnly<EnemyAggro>(), ComponentType.ReadOnly<LocalTransform>() },
                None = new[] { ComponentType.ReadOnly<Parent>() }
            });
            using var players = em.CreateEntityQuery(ComponentType.ReadOnly<PursuitTarget>());
            if (configs.CalculateEntityCount() != 1 || horde.CalculateEntityCount() == 0)
            {
                Debug.LogWarning("9.4B.2 | Need one Horde Aggro settings entity and at least one living enemy.");
                return;
            }
            var settings = configs.GetSingleton<HordeAggroSettings>();
            using var ids = horde.ToEntityArray(Allocator.Temp);
            using var active = players.ToEntityArray(Allocator.Temp);
            int chase = 0, ranged = 0, eligibleByDamage = 0, core = 0, locked = 0, violations = 0, missing = 0;
            double now = world.Time.ElapsedTime;
            for (int i = 0; i < ids.Length; i++)
            {
                Entity e = ids[i];
                EnemyTarget t = em.GetComponentData<EnemyTarget>(e);
                bool committed = em.GetComponentData<EnemyAggro>(e).CoreCommitted;
                if (committed) locked++;
                if (t.HasTarget && t.Type == EnemyTargetType.Core) core++;
                if (t.HasTarget && t.Type == EnemyTargetType.Player)
                {
                    chase++;
                    if (committed) violations++;
                    if (!t.ProximityActive && t.DamageAtSelection > 0f) ranged++;
                }
                if (!em.HasComponent(e, ComponentType.ReadOnly<DamageCredit>()))
                {
                    missing++;
                    continue;
                }
                if (committed) continue;
                var history = em.GetBuffer<DamageCredit>(e, true);
                for (int p = 0; p < active.Length; p++)
                {
                    if (DamageAggro.Score(history, active[p], now, settings.DamageMemorySeconds) <= 0f) continue;
                    eligibleByDamage++;
                    break;
                }
            }
            int slots = settings.Slots(ids.Length);
            string status = $"9.4B.2 | living {ids.Length} | damage eligible {eligibleByDamage} | chasing {chase}/{slots} " +
                $"| ranged only {ranged} | Core {core} | committed {locked} | commitment violations {violations} " +
                $"| missing buffers {missing} | memory {settings.DamageMemorySeconds:F1}s | proximity bonus {settings.ProximityBonus:F1}";
            if (violations > 0 || missing > 0 || chase > slots) Debug.LogWarning(status);
            else Debug.Log(status);
        }
    }
}
