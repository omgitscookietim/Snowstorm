using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;

namespace Snowstorm.Pursuit.Editor
{
    public static class SwarmChecks
    {
        // The original pursuer is a sphere with a 0.5 m radius.
        private const float CloseGap = 0.95f;

        [MenuItem("Tools/Snowstorm/Check Swarm")]
        public static void Check()
        {
            if (!CheckMath() || !CheckMotor())
            {
                Debug.LogError("Swarm steering or motor check failed. Verify that the new scripts are from the same revision.");
                return;
            }
            if (!EditorApplication.isPlaying)
            {
                Debug.Log("Swarm and motor math passed. Run Check Swarm again during Play Mode for a crowd snapshot.");
                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                Debug.LogWarning("Wait for the ECS world to load, then run Check Swarm again.");
                return;
            }

            // Take one consistent, manually requested snapshot. Ignore this frame for timing.
            EntityManager em = world.EntityManager;
            em.CompleteAllTrackedJobs();
            var settings = em.CreateEntityQuery(ComponentType.ReadOnly<SwarmSeparationSettings>());
            var targets = em.CreateEntityQuery(ComponentType.ReadOnly<PursuitTarget>());
            var all = em.CreateEntityQuery(ComponentType.ReadOnly<Pursuer>());
            var physics = em.CreateEntityQuery(ComponentType.ReadOnly<PhysicsWorldSingleton>());
            var enemies = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Pursuer>(), ComponentType.ReadOnly<LocalTransform>(),
                    ComponentType.ReadOnly<PhysicsVelocity>(), ComponentType.ReadOnly<PursuitMotion>() },
                None = new[] { ComponentType.ReadOnly<Parent>() }
            });

            try
            {
                Inspect(em, settings, targets, all, physics, enemies);
            }
            finally
            {
                enemies.Dispose();
                physics.Dispose();
                all.Dispose();
                targets.Dispose();
                settings.Dispose();
            }
        }

        private static void Inspect(EntityManager em, EntityQuery settings, EntityQuery targets,
            EntityQuery all, EntityQuery physics, EntityQuery enemies)
        {
            int configCount = settings.CalculateEntityCount();
            int targetCount = targets.CalculateEntityCount();
            int total = all.CalculateEntityCount();
            int count = enemies.CalculateEntityCount();
            if (configCount != 1 || targetCount != 1 || count == 0 || physics.CalculateEntityCount() != 1)
            {
                Debug.LogWarning($"Swarm | settings {configCount} | targets {targetCount} | pursuers {total} | " +
                    $"steering matches {count} | physics worlds {physics.CalculateEntityCount()}. " +
                    "Expect one settings component, one player target and one physics world. " +
                    "Wait for spawning and check the SubScene.");
                return;
            }

            var config = em.GetComponentData<SwarmSeparationSettings>(settings.GetSingletonEntity());
            var simulation = em.GetComponentData<PhysicsWorldSingleton>(physics.GetSingletonEntity());
            if (!TryFindGround(simulation, out var floor))
            {
                Debug.LogWarning($"Swarm | pursuers {total} | steering matches {count}. " +
                    "Expected one static layer 2 floor in the ECS physics world. Check PursuitGround.");
                return;
            }

            using var poses = enemies.ToComponentDataArray<LocalTransform>(Allocator.TempJob);
            using var speeds = enemies.ToComponentDataArray<PhysicsVelocity>(Allocator.TempJob);
            using var motions = enemies.ToComponentDataArray<PursuitMotion>(Allocator.TempJob);
            using var cells = new NativeParallelMultiHashMap<int2, int>(count, Allocator.TempJob);
            using var resting = new NativeList<int>(count, Allocator.TempJob);
            int deflected = 0, coasting = 0, recovering = 0;
            float peak = 0f;
            int nearFloor = 0, below = 0, outside = 0, close = 0, invalid = 0;
            for (int i = 0; i < count; i++)
            {
                PursuitMotion motion = motions[i];
                if (motion.PeakDeflection > 0f) deflected++;
                if (motion.CoastRemaining > 0f) coasting++;
                else if (motion.Recovering) recovering++;
                peak = math.max(peak, motion.PeakDeflection);
                float3 p = poses[i].Position;
                float3 v = speeds[i].Linear;
                if (!math.all(math.isfinite(p)) || !math.all(math.isfinite(v)))
                {
                    invalid++;
                    continue;
                }

                bool offEdge = math.any(p.xz < floor.Min.xz) || math.any(p.xz > floor.Max.xz);
                if (offEdge) outside++;
                if (p.y < floor.Max.y - 0.5f) below++;

                // Approximate resting height, not a solver contact or a rendering count.
                if (offEdge || math.abs(p.y - floor.Max.y - 0.5f) > 0.1f || math.abs(v.y) > 0.5f)
                    continue;

                resting.Add(i);
                nearFloor++;
                cells.Add(SwarmMember.Cell(p, CloseGap), i);
            }

            // Count each crowded enemy once, even if it has several close neighbours.
            for (int i = 0; i < nearFloor; i++)
            {
                if (HasCloseNeighbour(resting[i], poses, cells))
                    close++;
            }

            string mode = config.UseSeparation ? "ON" : "OFF";
            string summary = $"Swarm {mode} | pursuers {total} | steering matches {count} | " +
                $"deflected since spawn {deflected} | largest horizontal change {peak:F2} m/s | " +
                $"coasting now {coasting} | recovering now {recovering} | " +
                $"near floor {nearFloor} | below {below} | outside XZ {outside} | invalid {invalid} | " +
                $"near floor with neighbour under 0.95 m {close}/{nearFloor} | " +
                $"floor X [{floor.Min.x:F1}, {floor.Max.x:F1}] Z [{floor.Min.z:F1}, {floor.Max.z:F1}]";
            if (total != count || invalid > 0 || below > 0 || outside > 0)
                Debug.LogWarning(summary);
            else
                Debug.Log(summary);
        }

        private static bool TryFindGround(PhysicsWorldSingleton simulation, out Aabb floor)
        {
            floor = default;
            int matches = 0;
            var bodies = simulation.StaticBodies;
            for (int i = 0; i < bodies.Length; i++)
            {
                var body = bodies[i];
                if (!body.Collider.IsCreated)
                    continue;
                if ((body.Collider.Value.GetCollisionFilter().BelongsTo & (1u << 2)) == 0)
                    continue;
                floor = body.CalculateAabb();
                matches++;
            }
            return matches == 1;
        }

        private static bool HasCloseNeighbour(int i, NativeArray<LocalTransform> poses,
            NativeParallelMultiHashMap<int2, int> cells)
        {
            float3 p = poses[i].Position;
            int2 home = SwarmMember.Cell(p, CloseGap);
            for (int z = -1; z <= 1; z++)
            {
                for (int x = -1; x <= 1; x++)
                {
                    if (!cells.TryGetFirstValue(home + new int2(x, z), out int j, out var it))
                        continue;
                    do
                    {
                        if (j != i && math.lengthsq(p.xz - poses[j].Position.xz) < CloseGap * CloseGap)
                            return true;
                    }
                    while (cells.TryGetNextValue(out j, ref it));
                }
            }
            return false;
        }

        // Exercise the actual job on the main thread without touching the scene.
private static bool CheckMath()
{
    using var grid = new NativeParallelMultiHashMap<int2, SwarmMember>(
        2, Allocator.Temp);

    var job = new SeparateSwarmJob
    {
        Grid = grid,
        Range = 1.28f,
        PushStrength = 10f,
        Step = 1f / 60f
    };

    var target = new EnemyTarget
    {
        Type = EnemyTargetType.Core,
        PositionXZ = new float2(8f, 0f),
        HasTarget = true
    };

    var settings = new Pursuer
    {
        Speed = 4f,
        StopDistance = 1.25f
    };

    var pose = LocalTransform.FromPosition(
        new float3(-0.1f, 0f, 0f));

    var self = new Entity { Index = 1 };

    var motion = new PursuitMotion
    {
        DesiredXZ = new float2(4f, 0f)
    };

    // If no neighbours are nearby, preserve the original pursuit speed.
    grid.Add(new int2(-1, 0), new SwarmMember
    {
        Id = 1,
        Position = pose.Position
    });

    job.Execute(self, in settings, in pose, in target, ref motion);

    if (!math.all(motion.DesiredXZ == new float2(4f, 0f)))
        return false;

    // If a neighbour blocks the path, slow the enemy down.
    grid.Add(new int2(0, 0), new SwarmMember
    {
        Id = 2,
        Position = new float3(0.9f, 0f, 0f)
    });

    job.Execute(self, in settings, in pose, in target, ref motion);

    if (!(motion.DesiredXZ.x < 4f &&
          math.length(motion.DesiredXZ) <= 4.001f))
        return false;

    // If a neighbour pushes from behind, respect the stopping radius.
    target.PositionXZ = pose.Position.xz - new float2(1.25f, 0f);
    motion.DesiredXZ = float2.zero;

    job.Execute(self, in settings, in pose, in target, ref motion);

    if (!math.all(math.abs(motion.DesiredXZ) < 0.001f))
        return false;

    // If two enemies overlap exactly, push them in opposite directions.
    grid.Clear();

    grid.Add(new int2(-1, 0), new SwarmMember
    {
        Id = 1,
        Position = pose.Position
    });

    grid.Add(new int2(-1, 0), new SwarmMember
    {
        Id = 2,
        Position = pose.Position
    });

    target.PositionXZ = new float2(8f, 0f);
    motion.DesiredXZ = float2.zero;

    var other = new PursuitMotion();

    job.Execute(self, in settings, in pose, in target, ref motion);

    job.Execute(
        new Entity { Index = 2 },
        in settings,
        in pose,
        in target,
        ref other);

    float speed = math.length(motion.DesiredXZ);

    return speed > 0f &&
           speed <= 4.001f &&
           math.length(motion.DesiredXZ + other.DesiredXZ) < 0.001f;
}

        private static bool CheckMotor()
        {
            var settings = new Pursuer
            {
                Speed = 4f, Acceleration = 60f, CoastSeconds = 0.15f,
                RecoveryAcceleration = 24f, ImpactThreshold = 2f
            };
            var job = new EnemyMotorJob { Step = 1f / 60f };
            var motion = new PursuitMotion { DesiredXZ = new float2(4f, 0f) };
            var velocity = new PhysicsVelocity { Linear = new float3(0f, -3f, 0f) };
            for (int i = 0; i < 6; i++)
                job.Execute(in settings, ref motion, ref velocity);
            if (motion.Recovering || velocity.Linear.x != 4f)
                return false;

            // An abrupt change of intent alone must never register as an impact.
            motion.DesiredXZ = new float2(-4f, 0f);
            job.Execute(in settings, ref motion, ref velocity);
            if (motion.PeakDeflection != 0f || math.abs(velocity.Linear.x - 3f) > 0.001f)
                return false;

            // Simulate a solver change between ticks. The motor must preserve it exactly once.
            velocity.Linear = new float3(15f, 7f, 0f);
            velocity.Angular = new float3(1f, 2f, 3f);
            for (int i = 0; i < 9; i++)
                job.Execute(in settings, ref motion, ref velocity);
            if (!motion.Recovering || math.abs(velocity.Linear.x - 15f) > 0.001f)
                return false;
            job.Execute(in settings, ref motion, ref velocity);
            if (math.abs(velocity.Linear.x - 14.6f) > 0.001f)
                return false;

            // A second real shove must restart the coast, even during recovery.
            velocity.Linear = new float3(10f, 7f, 6f);
            job.Execute(in settings, ref motion, ref velocity);
            if (motion.CoastRemaining < 0.13f || velocity.Linear.z != 6f)
                return false;

            for (int i = 0; i < 100; i++)
                job.Execute(in settings, ref motion, ref velocity);
            return !motion.Recovering && math.abs(motion.PeakDeflection - 12f) < 0.001f &&
                math.all(velocity.Linear == new float3(-4f, 7f, 0f)) &&
                math.all(velocity.Angular == new float3(1f, 2f, 3f));
        }
    }
}
