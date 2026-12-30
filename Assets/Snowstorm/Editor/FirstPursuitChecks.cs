using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;

namespace Snowstorm.Pursuit.Editor
{
    // Run these manually. None of the diagnostic queries run during normal gameplay.
    public static class FirstPursuitChecks
    {
        [MenuItem("Tools/Snowstorm/Check First Pursuit")]
        public static void Check()
        {
            if (!CheckSteering())
            {
                Debug.LogError("Pursuit math failed. Check PursuitJob.Execute and DesiredVelocity.");
                return;
            }

            if (!EditorApplication.isPlaying)
            {
                Debug.Log("Pursuit math passed. Run this check again in Play Mode to inspect the baked scene.");
                return;
            }

            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                Debug.LogWarning("Waiting for the default ECS world.");
                return;
            }

            EntityManager em = world.EntityManager;
            var targets = em.CreateEntityQuery(ComponentType.ReadOnly<PursuitTarget>());
            var enemies = em.CreateEntityQuery(ComponentType.ReadOnly<Pursuer>());
            var bodies = em.CreateEntityQuery(ComponentType.ReadOnly<PhysicsCollider>());
            try
            {
                Inspect(em, targets, enemies, bodies);
            }
            finally
            {
                bodies.Dispose();
                enemies.Dispose();
                targets.Dispose();
            }
        }

        private static void Inspect(EntityManager em, EntityQuery targets, EntityQuery enemies, EntityQuery bodies)
        {
            int targetCount = targets.CalculateEntityCount();
            int enemyCount = enemies.CalculateEntityCount();
            if (targetCount != 1 || enemyCount != 1)
            {
                Debug.LogWarning($"Expected one active target and one pursuer. Found {targetCount} target(s), " +
                    $"{enemyCount} pursuer(s). Check PlayerTargetBridge and SubScene Auto Load, then retry.");
                return;
            }

            Entity enemy = enemies.GetSingletonEntity();
            if (!em.HasComponent<LocalTransform>(enemy) || em.HasComponent<Parent>(enemy) ||
                !em.HasComponent<PhysicsVelocity>(enemy) || !em.HasComponent<PhysicsCollider>(enemy) ||
                !em.HasComponent<PhysicsMass>(enemy) || em.GetComponentData<PhysicsMass>(enemy).InverseMass <= 0f)
            {
                Debug.LogError("The pursuer needs a root-level, dynamic baked Rigidbody and a Sphere Collider.");
                return;
            }

            PhysicsCollider sphere = em.GetComponentData<PhysicsCollider>(enemy);
            if (!sphere.IsValid)
            {
                Debug.LogError("Pursuer has no valid collider. Inspect its Sphere Collider and rebake.");
                return;
            }

            CollisionFilter filter = sphere.Value.Value.GetCollisionFilter();
            bool hitsCopies = CollisionFilter.IsCollisionEnabled(filter, filter);
            bool hitsFloor = false;
            using var entities = bodies.ToEntityArray(Allocator.Temp);
            for (int i = 0; i < entities.Length; i++)
            {
                Entity body = entities[i];
                if (em.HasComponent<PhysicsVelocity>(body))
                    continue;
                PhysicsCollider shape = em.GetComponentData<PhysicsCollider>(body);
                if (!shape.IsValid)
                    continue;
                CollisionFilter other = shape.Value.Value.GetCollisionFilter();
                if ((other.BelongsTo & (1u << 2)) != 0 && CollisionFilter.IsCollisionEnabled(filter, other))
                    hitsFloor = true;
            }

            float3 player = em.GetComponentData<PursuitTarget>(targets.GetSingletonEntity()).Position;
            float3 position = em.GetComponentData<LocalTransform>(enemy).Position;
            float3 speed = em.GetComponentData<PhysicsVelocity>(enemy).Linear;
            bool hasMesh = em.HasComponent<MaterialMeshInfo>(enemy);
            string summary = $"First pursuit | target 1 | dynamic enemy 1 | mesh data {hasMesh} | " +
                $"floor pair allowed {hitsFloor} | enemy pair allowed {hitsCopies} | " +
                $"XZ gap {math.distance(player.xz, position.xz):F2} m | " +
                $"XZ speed {math.length(speed.xz):F2} m/s | centre Y {position.y:F2} m";
            if (!hitsFloor || hitsCopies || !hasMesh)
                Debug.LogWarning(summary);
            else
                Debug.Log(summary);
        }

        private static bool CheckSteering()
        {
            var settings = new Pursuer
            {
                Speed = 4f,
                StopDistance = 1.25f,
                Acceleration = 60f
            };

            var pose = LocalTransform.Identity;
            var motion = new PursuitMotion();

            var job = new PursuitJob
            {
                Step = 0.02f
            };

            var target = new EnemyTarget
            {
                Type = EnemyTargetType.Core,
                HasTarget = true,
                PositionXZ = new float2(3f, 4f)
            };

            // If the target is far away, pursue it at full speed.
            job.Execute(in settings, in pose, in target, ref motion);

            if (math.distance(motion.DesiredXZ, new float2(2.4f, 3.2f)) > 0.0001f)
                return false;

            // If the enemy is approaching its stopping radius, slow down.
            target.PositionXZ = new float2(1.27f, 0f);

            job.Execute(in settings, in pose, in target, ref motion);

            if (math.distance(motion.DesiredXZ, new float2(1f, 0f)) > 0.0001f)
                return false;

            // If the enemy is already within its stopping radius, stop pursuing.
            target.PositionXZ = float2.zero;

            job.Execute(in settings, in pose, in target, ref motion);

            if (!math.all(motion.DesiredXZ == float2.zero))
                return false;

            // If the enemy loses its target, clear its previous movement request.
            target.HasTarget = false;
            target.PositionXZ = new float2(10f, 0f);
            motion.DesiredXZ = new float2(4f, 0f);

            job.Execute(in settings, in pose, in target, ref motion);

            return math.all(motion.DesiredXZ == float2.zero);
        }
    }
}
