using Unity.Entities;
using UnityEngine;

namespace Snowstorm.Pursuit
{
    public struct SwarmSeparationSettings : IComponentData
    {
        public bool UseSeparation;
        public float Range;
        public float PushStrength;
    }

    // Add once to the spawner in the SubScene. The spawner removes its own
    // EnemySpawner data after spawning, leaving these settings in the world.
    [DisallowMultipleComponent]
    public sealed class SwarmSeparationAuthoring : MonoBehaviour
    {
        [Tooltip("Turn off for an original pursuit run with the same enemies.")]
        public bool UseSeparation = true;

        [Tooltip("Centre distance in metres where enemies start making room. The original spheres are 1 m wide.")]
        [Min(0.1f)] public float Range = 1.28f;

        [Tooltip("Extra horizontal speed per metre inside the range. High values can cause shaking.")]
        [UnityEngine.Range(1f, 20f)] public float PushStrength = 10f;

        private sealed class SwarmBaker : Baker<SwarmSeparationAuthoring>
        {
            public override void Bake(SwarmSeparationAuthoring authoring)
            {
                Entity entity = GetEntity(TransformUsageFlags.None);
                AddComponent(entity, new SwarmSeparationSettings
                {
                    UseSeparation = authoring.UseSeparation,
                    Range = Mathf.Max(0.1f, authoring.Range),
                    PushStrength = Mathf.Clamp(authoring.PushStrength, 1f, 20f)
                });
            }
        }
    }
}
