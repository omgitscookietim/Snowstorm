using Snowstorm.Pursuit;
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

        private PlayerTargetBridge bridge;

        private void Awake()
        {
            bridge = GetComponentInParent<PlayerTargetBridge>();
            if (bridge == null)
                Debug.LogError("PlayerWeapon needs the firing player's PlayerTargetBridge for damage aggro.", this);
        }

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
            if (fireAction.action.WasPressedThisFrame())
                Fire();
        }

        private void Fire()
        {
            Vector3 aimPoint = GetAimPoint();
            Vector3 fireDirection = (aimPoint - firePoint.position).normalized;
            World world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return;

            // Capture this life before the request is queued. Never guess the owner at impact.
            Entity shooter = bridge != null ? bridge.TargetIn(world) : Entity.Null;
            EntityManager entityManager = world.EntityManager;
            Entity request = entityManager.CreateEntity(typeof(ProjectileSpawnRequest), typeof(ProjectileOwner));
            entityManager.SetComponentData(request, new ProjectileOwner { Player = shooter });
            entityManager.SetComponentData(request, new ProjectileSpawnRequest
            {
                Position = firePoint.position,
                Velocity = fireDirection * projectileSpeed
            });
        }

        private Vector3 GetAimPoint()
        {
            Ray aimRay = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            return aimRay.GetPoint(aimDistance);
        }
    }
}
