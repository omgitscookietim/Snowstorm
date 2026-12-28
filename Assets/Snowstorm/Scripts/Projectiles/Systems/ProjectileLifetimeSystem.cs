using Unity.Collections;
using Unity.Entities;

[UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
[UpdateBefore(typeof(ProjectileSpawnSystem))]
public partial struct ProjectileLifetimeSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<ProjectileLifetime>();
    }

    public void OnUpdate(ref SystemState state)
    {
        float deltaTime = SystemAPI.Time.DeltaTime;

        using var ecb =
            new EntityCommandBuffer(Allocator.Temp);

        foreach (var (lifetime, entity) in
                 SystemAPI.Query<RefRW<ProjectileLifetime>>()
                     .WithEntityAccess())
        {
            // Reduce the projectile's remaining lifetime.
            lifetime.ValueRW.Remaining -= deltaTime;

            // If the projectile has expired, remove it.
            if (lifetime.ValueRO.Remaining <= 0f)
            {
                ecb.DestroyEntity(entity);
            }
        }

        ecb.Playback(state.EntityManager);
    }
}