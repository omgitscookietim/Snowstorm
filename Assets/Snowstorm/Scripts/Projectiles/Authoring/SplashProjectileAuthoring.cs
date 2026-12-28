using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Snowstorm.Splash
{
    public struct SplashSettings : IComponentData
    {
        public float LoftDegrees;
        public float Radius;
        public float Height;
        public float Spread;
    }

    // Add to the root of a heavy projectile prefab. The original shot can stay unchanged.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    public sealed class SplashProjectileAuthoring : MonoBehaviour
    {
        [Tooltip("Extra elevation in degrees above the muzzle's current aim. Speed comes from PlayerWeapon.")]
        [Range(0f, 45f)] public float LoftDegrees = 18f;

        [Tooltip("Distance in metres from the ball centre at impact to the edge of the splash.")]
        [Min(0.1f)] public float Radius = 6.5f;

        [Tooltip("Approximate centre launch height in metres under normal gravity.")]
        [Min(0f)] public float Height = 5f;

        [Tooltip("Outward speed scale in m/s. The middle of the splash spreads the most.")]
        [Min(0f)] public float Spread = 7f;

        private sealed class SplashBaker : Baker<SplashProjectileAuthoring>
        {
            public override void Bake(SplashProjectileAuthoring authoring)
            {
                AddComponent(GetEntity(TransformUsageFlags.Dynamic), new SplashSettings
                {
                    LoftDegrees = math.clamp(authoring.LoftDegrees, 0f, 45f),
                    Radius = math.max(0.1f, authoring.Radius),
                    Height = math.max(0f, authoring.Height),
                    Spread = math.max(0f, authoring.Spread)
                });
            }
        }
    }
}
