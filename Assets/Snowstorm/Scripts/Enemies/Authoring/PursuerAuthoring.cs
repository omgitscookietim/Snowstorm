using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Snowstorm.Pursuit
{
    public struct Pursuer : IComponentData
    {
        public float Speed;
        public float StopDistance;
        public float Acceleration;
        public float ImpactThreshold;
        public float CoastSeconds;
        public float RecoveryAcceleration;
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    public sealed class PursuerAuthoring : MonoBehaviour
    {
        [Tooltip("Maximum intentional horizontal speed in m/s. Hits can exceed it.")]
        [Min(0f)] public float Speed = 4f;

        [Tooltip("Horizontal centre-to-centre distance at which pursuit stops.")]
        [Min(0f)] public float StopDistance = 1.25f;

        [Header("Steering and impacts")]

        [Tooltip("Normal steering acceleration in m/s squared.")]
        [Min(0.1f)] public float Acceleration = 60f;

        [Tooltip("Horizontal velocity change required to trigger coasting.")]
        [Min(0.1f)] public float ImpactThreshold = 2f;

        [Tooltip("Seconds of free motion after a strong horizontal deflection.")]
        [Min(0f)] public float CoastSeconds = 0.15f;

        [Tooltip("How quickly the enemy regains control after coasting.")]
        [Min(0.1f)] public float RecoveryAcceleration = 24f;

        [Header("Aggro")]

        [Tooltip("Distance at which the enemy can acquire player aggro.")]
        [Min(0f)] public float AggroAcquireRadius = 6f;

        [Tooltip("Distance at which the enemy loses player aggro.")]
        [Min(0f)] public float AggroDisengageRadius = 10f;

        private sealed class PursuerBaker : Baker<PursuerAuthoring>
        {
            public override void Bake(PursuerAuthoring authoring)
            {
                Entity enemy = GetEntity(TransformUsageFlags.Dynamic);

                AddComponent(enemy, new Pursuer
                {
                    Speed = math.max(0f, authoring.Speed),
                    StopDistance = math.max(0f, authoring.StopDistance),
                    Acceleration = math.max(0.1f, authoring.Acceleration),
                    ImpactThreshold = math.max(0.1f, authoring.ImpactThreshold),
                    CoastSeconds = math.max(0f, authoring.CoastSeconds),
                    RecoveryAcceleration = math.max(0.1f, authoring.RecoveryAcceleration)
                });

                AddComponent(enemy, new PursuitMotion());

                // Every enemy starts with the Core as its objective.
                AddComponent(enemy, new EnemyTarget
                {
                    Type = EnemyTargetType.Core
                });

                // Give the enemy its individual aggro settings.
                float acquireRadius = math.max(
                    0f, authoring.AggroAcquireRadius);

                AddComponent(enemy, new EnemyAggro
                {
                    AcquireRadius = acquireRadius,
                    DisengageRadius = math.max(
                        acquireRadius,
                        authoring.AggroDisengageRadius),
                    EvaluationTimer = 0f
                });
            }
        }
    }
}