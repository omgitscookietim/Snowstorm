using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Snowstorm.Pursuit
{
    // Store the position that enemies should pursue.
    public struct PursuitTarget : IComponentData
    {
        public float3 Position;
    }

    // Run after PlayerDriver has updated the player's position.
    [DefaultExecutionOrder(500)]

    // Prevent multiple instances of this script from being attached to the same GameObject.
    [DisallowMultipleComponent]
    public sealed class PlayerTargetBridge : MonoBehaviour
    {
        // Store a reference to the ECS world that owns our target entity.
        private World owner;

        // Store a reference to the entity responsible for holding the player's position.
        private Entity target;

        private void Update()
        {
            // Retrieve the default ECS world.
            World world = World.DefaultGameObjectInjectionWorld;

            // If the current ECS world is different from the world we previously stored...
            if (world != owner)
            {
                // Clean up the target entity from the old world.
                ReleaseTarget();

                // Store a reference to the new world.
                owner = world;
            }

            // If the ECS world does not exist or has not been initialized, stop processing this frame.
            if (owner == null || !owner.IsCreated)
                return;

            // Retrieve the EntityManager, which allows us to create, modify, and destroy ECS entities.
            EntityManager manager = owner.EntityManager;

            // If our target entity has not been created or no longer exists...
            if (target == Entity.Null || !manager.Exists(target))
            {
                // Create a new entity containing the PursuitTarget component.
                target = manager.CreateEntity(
                    ComponentType.ReadWrite<PursuitTarget>());
            }

            // Retrieve the player's current world-space position.
            Vector3 p = transform.position;

            // Update the target entity with the player's position. Convert Unity's Vector3 into a float3 for ECS.
            //
            // This allows every enemy to read the same target position without individually accessing the player.
            manager.SetComponentData(target, new PursuitTarget
            {
                Position = new float3(p.x, p.y, p.z)
            });
        }

        private void OnDisable()
        {
            // Remove the target entity when this script or its GameObject is disabled.
            ReleaseTarget();
        }

        private void ReleaseTarget()
        {
            // Verify that the ECS world still exists and that we have a target entity to remove.
            if (owner != null && owner.IsCreated && target != Entity.Null)
            {
                // Retrieve the EntityManager from the owning world.
                EntityManager manager = owner.EntityManager;

                // If the target entity still exists, destroy it to prevent leftover target data.
                if (manager.Exists(target))
                    manager.DestroyEntity(target);
            }

            // Clear our stored entity reference.
            target = Entity.Null;

            // Clear our stored ECS world reference.
            owner = null;
        }
    }
}