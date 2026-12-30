using Snowstorm.Pursuit;
using Unity.Collections;
using Unity.Entities;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

// Replace the existing file where it lives. Keep just one ProjectileSpawnSystem.
[UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
[UpdateBefore(typeof(PhysicsSystemGroup))]
public partial struct ProjectileSpawnSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<ProjectileSettings>();
        state.RequireForUpdate<ProjectileSpawnRequest>();
    }

    public void OnUpdate(ref SystemState state)
    {
        ProjectileSettings settings = SystemAPI.GetSingleton<ProjectileSettings>();

        // Keep the baked sphere's uniform scale and rotation when placing each shot.
        LocalTransform pose = state.EntityManager.GetComponentData<LocalTransform>(settings.Prefab);
        using var ecb = new EntityCommandBuffer(Allocator.Temp);

        foreach (var (request, entity) in
                 SystemAPI.Query<RefRO<ProjectileSpawnRequest>>().WithEntityAccess())
        {
            Entity projectile = ecb.Instantiate(settings.Prefab);
            pose.Position = request.ValueRO.Position;
            ecb.SetComponent(projectile, pose);
            ecb.SetComponent(projectile, new PhysicsVelocity
            {
                Linear = request.ValueRO.Velocity,
                Angular = default
            });
            ecb.AddComponent(projectile, new ProjectileLifetime { Remaining = settings.Lifetime });
            // Preserve the source captured at fire time, even when several players shoot together.
            // Legacy or environmental requests with no player still spawn and deal damage.
            if (SystemAPI.HasComponent<ProjectileOwner>(entity))
                ecb.AddComponent(projectile, SystemAPI.GetComponent<ProjectileOwner>(entity));
            ecb.DestroyEntity(entity);
        }

        ecb.Playback(state.EntityManager);
    }
}