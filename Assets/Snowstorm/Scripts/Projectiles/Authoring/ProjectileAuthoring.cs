using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public class ProjectileAuthoring : MonoBehaviour
{
    [SerializeField] private GameObject projectilePrefab;
    [SerializeField] private float lifetime = 5f;

    private class Baker : Baker<ProjectileAuthoring>
    {
        public override void Bake(ProjectileAuthoring authoring)
        {
            if (authoring.projectilePrefab == null)
                return;

            Entity entity = GetEntity(TransformUsageFlags.None);

            // Store the projectile template and its lifetime.
            AddComponent(entity, new ProjectileSettings
            {
                Prefab = GetEntity(
                    authoring.projectilePrefab,
                    TransformUsageFlags.Dynamic
                ),
                Lifetime = authoring.lifetime
            });
        }
    }
}

public struct ProjectileSettings : IComponentData
{
    public Entity Prefab;
    public float Lifetime;
}

public struct ProjectileSpawnRequest : IComponentData
{
    public float3 Position;
    public float3 Velocity;
}

public struct ProjectileLifetime : IComponentData
{
    public float Remaining;
}