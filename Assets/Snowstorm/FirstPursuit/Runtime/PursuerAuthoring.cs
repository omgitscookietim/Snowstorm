using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Snowstorm.Pursuit
{
    // These two numbers are the per-enemy data that survives baking.
    public struct Pursuer : IComponentData
    {
        public float Speed;
        public float StopDistance;
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    public sealed class PursuerAuthoring : MonoBehaviour
    {
        [Tooltip("Maximum horizontal pursuit speed, in metres per second.")]
        [Min(0f)] public float Speed = 4f;

        [Tooltip("Horizontal centre-to-centre distance at which pursuit stops.")]
        [Min(0f)] public float StopDistance = 1.25f;

        // Unity's own bakers handle the Rigidbody, collider, mesh and material.
        // This baker only adds the two pursuit settings.
        private sealed class PursuerBaker : Baker<PursuerAuthoring>
        {
            public override void Bake(PursuerAuthoring authoring)
            {
                Entity enemy = GetEntity(TransformUsageFlags.Dynamic);
                AddComponent(enemy, new Pursuer
                {
                    Speed = math.max(0f, authoring.Speed),
                    StopDistance = math.max(0f, authoring.StopDistance)
                });
            }
        }
    }
}
