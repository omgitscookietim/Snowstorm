using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Player
{
    public class PlayerWeapon : MonoBehaviour
    {
        [SerializeField] private InputActionReference fireAction;
        [SerializeField] private Camera aimCamera;
        [SerializeField] private Transform firePoint;
        [SerializeField] private float aimDistance = 100f;
        [SerializeField] private float projectileSpeed = 30f;

        private void OnEnable()
        {
            fireAction.action.Enable();
        }

        private void OnDisable()
        {
            fireAction.action.Disable();
        }

        private void LateUpdate()
        {
            // If the player presses the fire button...
            if (fireAction.action.WasPressedThisFrame())
            {
                Fire();
            }
        }

        private void Fire()
        {
            // Find the point the player is aiming toward.
            Vector3 aimPoint = GetAimPoint();

            // Calculate the direction from the weapon to that point.
            Vector3 fireDirection =
                (aimPoint - firePoint.position).normalized;

            // Find the active ECS world.
            World world = World.DefaultGameObjectInjectionWorld;

            // If the ECS world isn't available, don't fire.
            if (world == null || !world.IsCreated)
                return;

            EntityManager entityManager = world.EntityManager;

            // Create a message requesting a projectile.
            Entity request = entityManager.CreateEntity(
                typeof(ProjectileSpawnRequest)
            );

            // Tell ECS where and how fast to launch it.
            entityManager.SetComponentData(request,
                new ProjectileSpawnRequest
                {
                    Position = firePoint.position,
                    Velocity = fireDirection * projectileSpeed
                }
            );
        }

        private Vector3 GetAimPoint()
        {
            // Create a ray through the center of the camera.
            Ray aimRay = aimCamera.ViewportPointToRay(
                new Vector3(0.5f, 0.5f, 0f)
            );

            // Find a point along the camera's aiming direction.
            return aimRay.GetPoint(aimDistance);
        }
    }
}