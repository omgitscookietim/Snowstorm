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

        [Tooltip("A change in horizontal speed or direction this large between motor ticks starts a coast. Units are m/s.")]
        [Min(0.1f)] public float ImpactThreshold = 2f;

        [Tooltip("Seconds of free motion after a strong horizontal deflection.")]
        [Min(0f)] public float CoastSeconds = 0.15f;

        [Tooltip("How quickly the enemy regains control after coasting, in m/s squared.")]
        [Min(0.1f)] public float RecoveryAcceleration = 24f;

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
            }
        }
    }
}
