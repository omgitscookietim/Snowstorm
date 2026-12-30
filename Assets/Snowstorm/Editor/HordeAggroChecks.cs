using System;
using Snowstorm.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;

namespace Snowstorm.Pursuit.Editor
{
    // The fixture runs the production targeting system in its own world.
    // No player bridge, motion, separation, combat, physics or scene objects participate.
    public static class HordeAggroChecks
    {
        private const string Menu = "Tools/Snowstorm/9.3/";
        private static readonly float3 CorePosition = new float3(50f, 0f, 20f);

        [MenuItem(Menu + "Run controlled cap test")]
        public static void Controlled()
        {
            using var world = new World("Snowstorm 9.3 isolated check");
            EntityManager em = world.EntityManager;
            var system = WorldExtensions.CreateSystem<EnemyTargetingSystem>(world);
            Entity settings = em.CreateEntity(typeof(HordeAggroSettings));
            Entity core = em.CreateEntity(typeof(CoreTarget));
            em.SetComponentData(core, new CoreTarget { Position = CorePosition });
            Entity a = em.CreateEntity(typeof(PursuitTarget));
            Entity b;
            var enemies = new Entity[20];
            // Create farthest first. A first-come allocator must fail this fixture.
            for (int i = 19; i >= 0; i--)
            {
                Entity e = em.CreateEntity(typeof(Pursuer), typeof(LocalTransform),
                    typeof(EnemyTarget), typeof(EnemyAggro));
                enemies[i] = e;
                em.SetComponentData(e, LocalTransform.FromPosition(new float3((i + 1) * 0.25f, 0f, 0f)));
                em.SetComponentData(e, new EnemyAggro { AcquireRadius = 6f, DisengageRadius = 10f });
            }

            double time = 0;
            void Tick(float step = 0.21f)
            {
                time += step;
                world.SetTime(new Unity.Core.TimeData(time, step));
                system.Update(world.Unmanaged);
                em.CompleteAllTrackedJobs();
            }

            void Limits(int percent, int maximum)
            {
                em.SetComponentData(settings, new HordeAggroSettings { Percent = percent, Maximum = maximum });
            }

            void Place(Entity player, float x)
            {
                em.SetComponentData(player, new PursuitTarget { Position = new float3(x, 0f, 0f) });
            }

            // Explicit expectations for each enemy, independent of the runtime cap formula.
            void Expect(string label, Func<int, Entity> winner)
            {
                for (int i = 0; i < enemies.Length; i++)
                {
                    Entity enemy = enemies[i];
                    if (enemy == Entity.Null) continue;
                    EnemyTarget target = em.GetComponentData<EnemyTarget>(enemy);
                    Entity expected = winner(i);
                    EnemyTargetType kind = expected == Entity.Null ? EnemyTargetType.Core : EnemyTargetType.Player;
                    float2 position = expected == Entity.Null ? CorePosition.xz :
                        em.GetComponentData<PursuitTarget>(expected).Position.xz;
                    if (!target.HasTarget || target.Type != kind || target.PlayerEntity != expected ||
                        !math.all(target.PositionXZ == position))
                        throw new InvalidOperationException($"9.3 FAIL | {label} | enemy {i} expected {kind} " +
                            $"{expected} at {position}, got {target.Type} {target.PlayerEntity} at {target.PositionXZ}, valid={target.HasTarget}.");
                }
            }

            Place(a, 0f);
            Limits(100, 20);
            Tick();
            Expect("20 eligible", i => a);
            Limits(25, 20);
            Tick(0.01f);
            Expect("percentage", i => i < 5 ? a : Entity.Null);
            Limits(25, 3);
            Tick(0.01f);
            Expect("absolute", i => i < 3 ? a : Entity.Null);
            Limits(25, 0);
            Tick();
            Expect("zero maximum", i => Entity.Null);
            Limits(0, 20);
            Tick();
            Expect("zero percent", i => Entity.Null);

            Limits(20, 20);
            Tick();
            Expect("four closest", i => i < 4 ? a : Entity.Null);
            Place(a, 5.25f);
            Tick(0.01f);
            Expect("positions refresh before next selection", i => i < 4 ? a : Entity.Null);
            Tick();
            Expect("closer enemies replace previous winners", i => i >= 16 ? a : Entity.Null);

            // All 20 are inside both acquire radii. Global winners are the two at each end.
            Place(a, 0f);
            b = em.CreateEntity(typeof(PursuitTarget));
            Place(b, 5.25f);
            Tick(0.01f);
            Expect("four shared across two players", i => i < 2 ? a : i >= 18 ? b : Entity.Null);
            Limits(20, 3);
            Tick();
            int tieWinner = enemies[1].Index < enemies[18].Index ? 1 : 18;
            Expect("tie at cutoff", i => i == 0 || (i == 1 && tieWinner == 1) ? a :
                i == 19 || (i == 18 && tieWinner == 18) ? b : Entity.Null);

            em.DestroyEntity(b);
            Limits(100, 20);
            Tick(0.01f);
            Expect("one player remains", i => a);
            Place(a, -5f); // All 20 are 5.25 to 10 metres away.
            Tick();
            Expect("existing chases retain to 10 m inclusive", i => a);
            Place(a, -11f);
            Tick();
            Expect("release", i => Entity.Null);
            Place(a, -5f);
            Tick();
            Expect("new chases acquire to 6 m inclusive", i => i < 4 ? a : Entity.Null);

            Place(a, 0f);
            Limits(25, 20);
            Tick();
            Expect("before death", i => i < 5 ? a : Entity.Null);
            // Mirror the relevant component removals in EnemyDeathSystem. Leave the body.
            void Retire(int index)
            {
                Entity enemy = enemies[index];
                em.RemoveComponent<Pursuer>(enemy);
                em.RemoveComponent<EnemyTarget>(enemy);
                em.RemoveComponent<EnemyAggro>(enemy);
                enemies[index] = Entity.Null;
            }
            Retire(19); // A Core pursuer dies. All five previous chasers still exist.
            Tick(0.01f);
            Expect("19 alive round down to four", i => i < 4 ? a : Entity.Null);
            Retire(0); // A chaser dies. The next closest enemy should fill the fourth slot.
            Tick(0.01f);
            Expect("18 alive and slot refilled", i => i >= 1 && i <= 4 ? a : Entity.Null);
            em.DestroyEntity(a);
            Tick(0.01f);
            Expect("no players", i => Entity.Null);
            em.DestroyEntity(core);
            Tick();
            for (int i = 1; i < enemies.Length; i++)
                if (enemies[i] != Entity.Null && em.GetComponentData<EnemyTarget>(enemies[i]).HasTarget)
                    throw new InvalidOperationException("9.3 FAIL | target remained after both objectives disappeared.");

            Debug.Log("9.3 PASS | same 20 eligible opponents: 20 -> 5 -> 3 -> 0. " +
                "Nearest replacement, two players sharing 4 (2 + 2), ties, radii, death and missing targets passed.");
        }

        [MenuItem(Menu + "Count live assignments")]
        public static void CountLive()
        {
            World world = World.DefaultGameObjectInjectionWorld;
            if (!EditorApplication.isPlaying || world == null || !world.IsCreated)
            {
                Debug.LogWarning("9.3 | Enter Play Mode and wait for the horde to appear.");
                return;
            }

            EntityManager em = world.EntityManager;
            using var configs = em.CreateEntityQuery(ComponentType.ReadOnly<HordeAggroSettings>());
            using var players = em.CreateEntityQuery(ComponentType.ReadOnly<PursuitTarget>());
            using var all = em.CreateEntityQuery(ComponentType.ReadOnly<Pursuer>());
            using var horde = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Pursuer>(), ComponentType.ReadOnly<EnemyTarget>(),
                    ComponentType.ReadOnly<EnemyAggro>(), ComponentType.ReadOnly<LocalTransform>() },
                None = new[] { ComponentType.ReadOnly<Parent>() }
            });
            int configCount = configs.CalculateEntityCount();
            if (configCount != 1)
            {
                Debug.LogError($"9.3 | Found {configCount} settings. Bake exactly one Horde Aggro Authoring in the SubScene.");
                return;
            }
            var settings = configs.GetSingleton<HordeAggroSettings>();
            using var ids = horde.ToEntityArray(Allocator.Temp);
            using var people = players.ToEntityArray(Allocator.Temp);
            using var positions = players.ToComponentDataArray<PursuitTarget>(Allocator.Temp);
            int alive = ids.Length;
            if (alive == 0 || alive != all.CalculateEntityCount())
            {
                Debug.LogWarning($"9.3 | Matched {alive} of {all.CalculateEntityCount()} pursuers. Check spawn and root components.");
                return;
            }
            int inside = 0, chasers = 0, coreCount = 0, invalid = 0;
            for (int i = 0; i < alive; i++)
            {
                Entity e = ids[i];
                var t = em.GetComponentData<EnemyTarget>(e);
                var aggro = em.GetComponentData<EnemyAggro>(e);
                float2 xz = em.GetComponentData<LocalTransform>(e).Position.xz;
                bool near = false, validPlayer = false;
                for (int j = 0; j < people.Length; j++)
                {
                    if (math.distancesq(xz, positions[j].Position.xz) <= aggro.AcquireRadius * aggro.AcquireRadius)
                        near = true;
                    if (t.PlayerEntity == people[j]) validPlayer = true;
                }
                if (near) inside++;
                if (!t.HasTarget) continue;
                if (t.Type == EnemyTargetType.Core) coreCount++;
                if (t.Type == EnemyTargetType.Player)
                {
                    chasers++;
                    if (!validPlayer) invalid++;
                }
            }

            int slots = settings.Slots(alive);
            string snapshot = $"9.3 | alive {alive} | players {people.Length} | inside acquire now {inside} | " +
                $"limits {settings.Percent}% / {settings.Maximum} | slots {slots} | chasing {chasers} | " +
                $"Core {coreCount} | no target {alive - coreCount - chasers} | missing player refs {invalid}";
            if (chasers > slots || invalid > 0 || chasers + coreCount != alive)
                Debug.LogWarning(snapshot + " | Retest after a fixed tick without deaths, spawns or respawns.");
            else
                Debug.Log(snapshot);
        }
    }
}
