using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace Snowstorm.Pursuit
{
    public struct HordeAggroSettings : IComponentData
    {
        public const int DefaultPercent = 20;
        public const int DefaultMaximum = 50;

        public const float DefaultMemory = 5f;
        public const float DefaultProximity = 35f;

        public float DamageMemorySeconds;
        public float ProximityBonus;
        public int Percent;
        public int Maximum;

        public static HordeAggroSettings Defaults => new HordeAggroSettings
        {
            Percent = DefaultPercent,
            Maximum = DefaultMaximum,
            DamageMemorySeconds = DefaultMemory,
            ProximityBonus = DefaultProximity
        };

        public int Slots(int living)
        {
            // Round down so even a small wave respects both limits. Zero is a real cap.
            int byPercent = (int)((long)math.max(0, living) * math.clamp(Percent, 0, 100) / 100L);
            return math.min(byPercent, math.max(0, Maximum));
        }
    }

    // Add once to a settings object in the loaded SubScene.
    [DisallowMultipleComponent]
    public sealed class HordeAggroAuthoring : MonoBehaviour
    {
        [Tooltip("Percentage of all living pursuers that may chase players. Rounded down.")]
        [Range(0, 100)] public int Percent = HordeAggroSettings.DefaultPercent;

        [Tooltip("Maximum pursuers across all players combined. Zero disables player aggro.")]
        [Min(0)] public int Maximum = HordeAggroSettings.DefaultMaximum;

        [Header("Damage aggro")]
        [Tooltip("Seconds after the last hit until its priority fades to zero. Zero disables damage aggro.")]
        [Min(0f)] public float DamageMemorySeconds = HordeAggroSettings.DefaultMemory;

        [Tooltip("Priority in damage points for an eligible nearby player. Grazing hits can still use open slots.")]
        [Min(0f)] public float ProximityBonus = HordeAggroSettings.DefaultProximity;

        private sealed class HordeAggroBaker : Baker<HordeAggroAuthoring>
        {
            public override void Bake(HordeAggroAuthoring authoring)
            {
                AddComponent(GetEntity(TransformUsageFlags.None), new HordeAggroSettings
                {
                    Percent = math.clamp(authoring.Percent, 0, 100),
                    Maximum = math.max(0, authoring.Maximum),
                    DamageMemorySeconds = math.max(0f, authoring.DamageMemorySeconds),
                    ProximityBonus = math.max(0f, authoring.ProximityBonus)
                });
            }
        }
    }
}
