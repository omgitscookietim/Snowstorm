using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Snowstorm.Combat
{
    public struct EnemyHealth : IComponentData
    {
        public float Current;
        public float Maximum;
        public float CorpseSeconds;
    }

    public struct CorpseLifetime : IComponentData
    {
        public float Remaining;
    }

    [DisallowMultipleComponent]
    public sealed class EnemyHealthAuthoring : MonoBehaviour
    {
        [Min(1f)] public float MaxHealth = 100f;
        [Min(0.1f)] public float CorpseSeconds = 5f;

        private sealed class HealthBaker : Baker<EnemyHealthAuthoring>
        {
            public override void Bake(EnemyHealthAuthoring authoring)
            {
                float hp = math.max(1f, authoring.MaxHealth);
                AddComponent(GetEntity(TransformUsageFlags.Dynamic), new EnemyHealth
                {
                    Current = hp, Maximum = hp,
                    CorpseSeconds = math.max(0.1f, authoring.CorpseSeconds)
                });
            }
        }
    }
}