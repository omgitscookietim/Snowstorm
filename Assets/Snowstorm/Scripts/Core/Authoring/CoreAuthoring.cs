using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Snowstorm.Core
{
    public struct CoreTarget : IComponentData
    {
        public float3 Position;
    }

    [DisallowMultipleComponent]
    public sealed class CoreAuthoring : MonoBehaviour
    {
        private sealed class CoreBaker : Baker<CoreAuthoring>
        {
            public override void Bake(CoreAuthoring authoring)
            {
                Entity entity = GetEntity(
                    TransformUsageFlags.Renderable
                );

                // Store the Core's position for enemy targeting.
                AddComponent(entity, new CoreTarget
                {
                    Position = authoring.transform.position
                });
            }
        }
    }
}