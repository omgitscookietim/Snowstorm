using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Snowstorm.Pursuit
{
    public struct PursuitTarget : IComponentData
    {
        public float3 Position;
    }

    // Run after the default-order PlayerDriver has moved the CharacterController.
    [DefaultExecutionOrder(500)]
    [DisallowMultipleComponent]
    public sealed class PlayerTargetBridge : MonoBehaviour
    {
        private World owner;
        private Entity target;

        // Read the firing player's current life, never the closest player to the impact.
        public Entity TargetIn(World world)
        {
            return isActiveAndEnabled && owner == world && owner != null && owner.IsCreated &&
                target != Entity.Null && owner.EntityManager.Exists(target) ? target : Entity.Null;
        }

        private void Update()
        {
            // The default world can appear after the scene or be recreated in Play Mode.
            World world = World.DefaultGameObjectInjectionWorld;
            if (world != owner)
            {
                ReleaseTarget();
                owner = world;
            }

            if (owner == null || !owner.IsCreated)
                return;

            EntityManager manager = owner.EntityManager;
            if (target == Entity.Null || !manager.Exists(target))
                target = manager.CreateEntity(ComponentType.ReadWrite<PursuitTarget>());

            // Publish the player position once, regardless of the enemy count.
            Vector3 p = transform.position;
            manager.SetComponentData(target, new PursuitTarget
            {
                Position = new float3(p.x, p.y, p.z)
            });
        }

        private void OnDisable()
        {
            ReleaseTarget();
        }

        private void ReleaseTarget()
        {
            if (owner != null && owner.IsCreated && target != Entity.Null)
            {
                EntityManager manager = owner.EntityManager;
                if (manager.Exists(target))
                    manager.DestroyEntity(target);
            }

            target = Entity.Null;
            owner = null;
        }
    }
}
