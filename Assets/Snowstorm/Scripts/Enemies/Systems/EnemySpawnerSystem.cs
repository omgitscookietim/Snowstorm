using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;

public partial struct EnemySpawnSystem : ISystem
{
    public void OnCreate(ref SystemState state)
    {
        state.RequireForUpdate<EnemySpawner>();
    }

    public void OnUpdate(ref SystemState state)
    {
        // Queue the creation of enemies.
        using var ecb = new EntityCommandBuffer(Allocator.Temp);

        foreach (var (spawner, entity) in
                 SystemAPI.Query<RefRO<EnemySpawner>>()
                     .WithEntityAccess())
        {
            EnemySpawner settings = spawner.ValueRO;

            // Calculate the dimensions of the spawn formation.
            int columns = (int)math.ceil(
                math.sqrt(settings.Count)
            );

            float halfWidth =
                (columns - 1) * settings.Spacing * 0.5f;

            // Create each enemy at its position in the formation.
            for (int i = 0; i < settings.Count; i++)
            {
                int column = i % columns;
                int row = i / columns;

                float3 offset = new float3(
                    column * settings.Spacing - halfWidth,
                    0f,
                    row * settings.Spacing - halfWidth
                );

                float3 position = settings.Origin + offset;

                Entity enemy = ecb.Instantiate(settings.Prefab);

                ecb.SetComponent(
                    enemy,
                    LocalTransform.FromPosition(position)
                );
            }

            // Remove the spawner so it only runs once.
            ecb.RemoveComponent<EnemySpawner>(entity);
        }

        // Execute the queued entity operations.
        ecb.Playback(state.EntityManager);
    }
}