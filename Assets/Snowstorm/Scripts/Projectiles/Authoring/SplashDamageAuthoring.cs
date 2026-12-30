using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Snowstorm.Combat
{
    public struct SplashDamage : IComponentData
    {
        public float Center;
        public float Edge;
    }

    [DisallowMultipleComponent]
    public sealed class SplashDamageAuthoring : MonoBehaviour
    {
        [Min(0f)] public float CenterDamage = 165f;
        [Min(0f)] public float EdgeDamage = 20f;

        private sealed class DamageBaker : Baker<SplashDamageAuthoring>
        {
            public override void Bake(SplashDamageAuthoring authoring)
            {
                float center = math.max(0f, authoring.CenterDamage);
                AddComponent(GetEntity(TransformUsageFlags.Dynamic), new SplashDamage
                {
                    Center = center, Edge = math.clamp(authoring.EdgeDamage, 0f, center)
                });
            }
        }
    }
}