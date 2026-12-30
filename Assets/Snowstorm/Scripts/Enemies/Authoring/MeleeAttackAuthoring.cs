using Snowstorm.Pursuit;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Snowstorm.Combat
{
    // One instance per enemy. Each attacker owns its timers.
    public struct MeleeAttack : IComponentData
    {
        public float Reach;
        public float Windup;
        public float Cooldown;
        public int Damage;
        public float WindupLeft;
        public float CooldownLeft;
        public EnemyTargetType LockedTarget;
    }

    [DisallowMultipleComponent]
    public sealed class MeleeAttackAuthoring : MonoBehaviour
    {
        [Tooltip("Centre-to-centre distance in the XZ plane. Keep this above the pursuit stop distance.")]
        [Min(0.1f)] public float Reach = 1.75f;
        [Tooltip("Seconds to prepare a strike. Zero hits immediately on entering reach.")]
        [Min(0f)] public float Windup = 0.35f;
        [Tooltip("Seconds from a successful hit until the next attack can begin.")]
        [Min(0.05f)] public float Cooldown = 1f;
        [Min(1)] public int Damage = 5;

        private sealed class AttackBaker : Baker<MeleeAttackAuthoring>
        {
            public override void Bake(MeleeAttackAuthoring authoring)
            {
                AddComponent(GetEntity(TransformUsageFlags.Dynamic), new MeleeAttack
                {
                    Reach = math.max(0.1f, authoring.Reach),
                    Windup = math.max(0f, authoring.Windup),
                    Cooldown = math.max(0.05f, authoring.Cooldown),
                    Damage = math.max(1, authoring.Damage)
                });
            }
        }
    }
}