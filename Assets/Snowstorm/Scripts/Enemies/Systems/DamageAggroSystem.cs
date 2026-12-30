using Unity.Entities;
using Unity.Mathematics;

namespace Snowstorm.Pursuit
{
    // The firing player creates this on the request. The spawn system copies it to the shot.
    // Entity includes the version, so a new player life cannot inherit an old shot.
    public struct ProjectileOwner : IComponentData
    {
        public Entity Player;
    }

    // One running total per attacker. One player fits inline without an external allocation.
    [InternalBufferCapacity(1)]
    public struct DamageCredit : IBufferElementData
    {
        public Entity Player;
        public float Amount;
        public double LastHit;

        public float Remaining(double now, float memory)
        {
            if (memory <= 0f) return 0f;
            return Amount * math.saturate(1f - (float)(now - LastHit) / memory);
        }
    }

    // Additional baker on the existing enemy authoring type. No new prefab component.
    public sealed class DamageCreditBaker : Baker<PursuerAuthoring>
    {
        public override void Bake(PursuerAuthoring authoring)
        {
            AddBuffer<DamageCredit>(GetEntity(TransformUsageFlags.Dynamic));
        }
    }

    public static class DamageAggro
    {
        // Feed actual before/after HP into this method after any player-owned damage.
        // Only the damage system writes credit. Only the horde allocator selects targets.
        public static void RecordLoss(DynamicBuffer<DamageCredit> credits, Entity attacker,
            float before, float after, bool committed, double now, float memory)
        {
            if (committed || attacker == Entity.Null || memory <= 0f || after <= 0f || after >= before)
                return;

            float amount = before - after;
            int match = -1;
            // Compact expired entries in one pass. Idle enemies need no timer job.
            int kept = 0;
            for (int i = 0; i < credits.Length; i++)
            {
                DamageCredit old = credits[i];
                float remaining = old.Remaining(now, memory);
                if (remaining <= 0f) continue;
                if (old.Player == attacker)
                {
                    match = kept;
                    amount += remaining;
                }
                if (kept != i) credits[kept] = old;
                kept++;
            }
            if (kept != credits.Length) credits.ResizeUninitialized(kept);
            var next = new DamageCredit { Player = attacker, Amount = amount, LastHit = now };
            if (match >= 0) credits[match] = next;
            else credits.Add(next);
        }

        public static float Score(DynamicBuffer<DamageCredit> credits, Entity player, double now, float memory)
        {
            for (int i = 0; i < credits.Length; i++)
                if (credits[i].Player == player)
                    return credits[i].Remaining(now, memory);
            return 0f;
        }
    }
}
