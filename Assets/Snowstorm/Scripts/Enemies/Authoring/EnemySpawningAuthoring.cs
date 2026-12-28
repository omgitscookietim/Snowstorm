using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

public class EnemySpawnerAuthoring : MonoBehaviour
{
    [SerializeField] private GameObject enemyPrefab;
    [SerializeField] private int enemyCount = 100;
    [SerializeField] private float spacing = 2f;

    private class Baker : Baker<EnemySpawnerAuthoring>
    {
        public override void Bake(EnemySpawnerAuthoring authoring)
        {
            if (authoring.enemyPrefab == null)
                return;

            // Get the entity representing the spawner.
            Entity entity = GetEntity(TransformUsageFlags.None);

            // Store the information needed to spawn enemies.
            AddComponent(entity, new EnemySpawner
            {
                Prefab = GetEntity(
                    authoring.enemyPrefab,
                    TransformUsageFlags.Dynamic
                ),
                Count = math.max(0, authoring.enemyCount),
                Spacing = math.max(0.1f, authoring.spacing),
                Origin = authoring.transform.position
            });
        }
    }
}

public struct EnemySpawner : IComponentData
{
    public Entity Prefab;
    public int Count;
    public float Spacing;
    public float3 Origin;
}