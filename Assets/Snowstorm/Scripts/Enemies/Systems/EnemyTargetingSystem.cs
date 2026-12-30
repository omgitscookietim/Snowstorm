using System;
using Snowstorm.Core;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace Snowstorm.Pursuit
{
    public enum EnemyTargetType : byte
    {
        Core,
        Player
    }

    public struct EnemyTarget : IComponentData
    {
        public EnemyTargetType Type;
        public float2 PositionXZ;
        public bool HasTarget;
        // A versioned entity keeps two players at the same position distinguishable.
        public Entity PlayerEntity;
        // A ranged pull must enter acquire range before it earns the longer release radius.
        public bool ProximityActive;
        public float DamageAtSelection;

        public static EnemyTarget ForPlayer(Entity player, float2 position) => new EnemyTarget
        {
            Type = EnemyTargetType.Player, HasTarget = true,
            PlayerEntity = player, PositionXZ = position
        };
    }

    public struct EnemyAggro : IComponentData
    {
        public float AcquireRadius;
        public float DisengageRadius;
        // Kept for existing bakers. One horde timer now drives the shared decision.
        public float EvaluationTimer;
        // Set at the first real Core swing. Knockback only cancels the swing timer.
        public bool CoreCommitted;
        public Entity SwingPlayer;
    }

    // Schedule in managed code as in the other horde systems. The jobs run with Burst.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(EnemyPursuitSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct EnemyTargetingSystem : ISystem
    {
        private const float Interval = 0.2f;
        private EntityQuery enemies;
        private EntityQuery configuration;
        private float remaining;
        private int previousCount;
        private int previousPlayers;
        private int previousSlots;
        private int previousSettingsCount;

        public void OnCreate(ref SystemState state)
        {
            // EnemyDeathSystem strips these components at the end of the death tick.
            // A flying gray corpse still exists but cannot inflate the next budget.
            enemies = SystemAPI.QueryBuilder()
                .WithAll<Pursuer, LocalTransform>()
                .WithAllRW<EnemyTarget, EnemyAggro>()
                .WithNone<Parent>()
                .Build();
            configuration = SystemAPI.QueryBuilder().WithAll<HordeAggroSettings>().Build();
            previousSettingsCount = -1;
        }

        public void OnUpdate(ref SystemState state)
        {
            int count = enemies.CalculateEntityCount();
            if (count == 0)
            {
                remaining = 0f;
                return;
            }

            int settingsCount = configuration.CalculateEntityCount();
            if (settingsCount != previousSettingsCount)
            {
                previousSettingsCount = settingsCount;
                if (settingsCount == 0)
                    UnityEngine.Debug.LogWarning("Snowstorm 9.4B.2 | Missing Horde Aggro Authoring. Using 20% and 50.");
                else if (settingsCount > 1)
                    UnityEngine.Debug.LogError("Snowstorm 9.4B.2 | Multiple Horde Aggro settings. Using Core only until exactly one remains.");
            }
            HordeAggroSettings limits = settingsCount == 1
                ? configuration.GetSingleton<HordeAggroSettings>() : HordeAggroSettings.Defaults;
            int slots = settingsCount > 1 ? 0 : limits.Slots(count);
            bool hasCore = SystemAPI.TryGetSingleton<CoreTarget>(out var core);
            var fallback = new EnemyTarget
            {
                Type = EnemyTargetType.Core, HasTarget = hasCore, PositionXZ = core.Position.xz
            };

            // Take a tiny snapshot of active players. Never create a budget per player.
            var players = new NativeList<AggroPlayer>(4, Allocator.TempJob);
            foreach (var (point, entity) in SystemAPI.Query<RefRO<PursuitTarget>>().WithEntityAccess())
                players.Add(new AggroPlayer { Entity = entity, XZ = point.ValueRO.Position.xz });

            remaining -= SystemAPI.Time.DeltaTime;
            bool evaluate = remaining <= 0.00001f || count != previousCount ||
                players.Length != previousPlayers || slots != previousSlots;
            previousCount = count;
            previousPlayers = players.Length;
            previousSlots = slots;
            if (evaluate)
                remaining = Interval;

            var points = players.AsArray();
            if (!evaluate || slots == 0 || players.Length == 0)
            {
                // Between decisions, keep following the chosen entity at physics frequency.
                var refresh = new RefreshAggroTargetsJob
                {
                    Players = points, Core = fallback, CanChase = slots > 0
                };
                var refreshed = refresh.ScheduleParallel(enemies, state.Dependency);
                state.Dependency = players.Dispose(refreshed);
                return;
            }

            // Each enemy submits at most one bid. The same query sizes and fills the list.
            var candidates = new NativeList<AggroCandidate>(count, Allocator.TempJob);
            var gather = new CollectAggroCandidatesJob
            {
                Players = points, Core = fallback, Candidates = candidates.AsParallelWriter(),
                Credits = SystemAPI.GetBufferLookup<DamageCredit>(true),
                Now = SystemAPI.Time.ElapsedTime, Memory = limits.DamageMemorySeconds,
                ProximityBonus = math.max(0f, limits.ProximityBonus)
            };
            var gathered = gather.ScheduleParallel(enemies, state.Dependency);
            var allocate = new AssignAggroSlotsJob
            {
                Candidates = candidates, Slots = slots,
                Targets = SystemAPI.GetComponentLookup<EnemyTarget>(false)
            };
            var assigned = allocate.Schedule(gathered);
            state.Dependency = candidates.Dispose(players.Dispose(assigned));
        }
    }

    internal struct AggroPlayer
    {
        public Entity Entity;
        public float2 XZ;
    }

    internal struct AggroCandidate : IComparable<AggroCandidate>
    {
        public Entity Enemy;
        public AggroPlayer Player;
        public float DistanceSq;
        public float Priority;
        public float RecentDamage;
        public bool Nearby;

        public int CompareTo(AggroCandidate other)
        {
            if (Priority > other.Priority) return -1;
            if (Priority < other.Priority) return 1;
            if (DistanceSq < other.DistanceSq) return -1;
            if (DistanceSq > other.DistanceSq) return 1;
            // Parallel insertion order varies. Break exact ties consistently within this world.
            if (Enemy.Index != other.Enemy.Index) return Enemy.Index.CompareTo(other.Enemy.Index);
            return Player.Entity.Index.CompareTo(other.Player.Entity.Index);
        }
    }

    [BurstCompile]
    internal partial struct CollectAggroCandidatesJob : IJobEntity
    {
        [ReadOnly] public NativeArray<AggroPlayer> Players;
        public EnemyTarget Core;
        public NativeList<AggroCandidate>.ParallelWriter Candidates;

        [ReadOnly] public BufferLookup<DamageCredit> Credits;
        public double Now;
        public float Memory;
        public float ProximityBonus;

        public void Execute(Entity entity, in LocalTransform pose, ref EnemyAggro aggro,
            ref EnemyTarget target)
        {
            Entity previous = target.HasTarget && target.Type == EnemyTargetType.Player &&
                target.ProximityActive ? target.PlayerEntity : Entity.Null;
            target = Core;
            if (!Core.HasTarget) aggro.CoreCommitted = false;
            if (aggro.CoreCommitted) return;

            // Optional for legacy fixtures and non-damageable pursuers.
            bool hasCredit = Memory > 0f && Credits.HasBuffer(entity);
            DynamicBuffer<DamageCredit> history = hasCredit ? Credits[entity] : default;
            AggroCandidate best = default;
            bool found = false;
            for (int i = 0; i < Players.Length; i++)
            {
                AggroPlayer player = Players[i];
                float radius = player.Entity == previous ? aggro.DisengageRadius : aggro.AcquireRadius;
                float d = math.distancesq(pose.Position.xz, player.XZ);
                bool nearby = d <= radius * radius;
                float damage = hasCredit ? DamageAggro.Score(history, player.Entity, Now, Memory) : 0f;
                if (!nearby && damage <= 0f) continue;

                // The same priority chooses this enemy's player and competes for one shared slot.
                // When nobody has fired, all nearby bids tie on priority and 9.3 distance wins.
                float priority = damage + (nearby ? ProximityBonus : 0f);
                var candidate = new AggroCandidate
                {
                    Enemy = entity, Player = player, DistanceSq = d,
                    Priority = priority, RecentDamage = damage, Nearby = nearby
                };
                if (!found || candidate.CompareTo(best) < 0)
                {
                    best = candidate;
                    found = true;
                }
            }
            if (found) Candidates.AddNoResize(best);
        }
    }

    [BurstCompile]
    internal struct AssignAggroSlotsJob : IJob
    {
        public NativeList<AggroCandidate> Candidates;
        public int Slots;
        public ComponentLookup<EnemyTarget> Targets;

        public void Execute()
        {
            // If everyone fits, skip the sort. Otherwise fill one globally ranked list.
            if (Candidates.Length > Slots)
                Candidates.Sort();
            int winners = math.min(Slots, Candidates.Length);
            for (int i = 0; i < winners; i++)
            {
                AggroCandidate winner = Candidates[i];
                EnemyTarget target = EnemyTarget.ForPlayer(winner.Player.Entity, winner.Player.XZ);
                target.ProximityActive = winner.Nearby;
                target.DamageAtSelection = winner.RecentDamage;
                Targets[winner.Enemy] = target;
            }
        }
    }

    [BurstCompile]
    internal partial struct RefreshAggroTargetsJob : IJobEntity
    {
        [ReadOnly] public NativeArray<AggroPlayer> Players;
        public EnemyTarget Core;
        public bool CanChase;

        public void Execute(ref EnemyTarget target, ref EnemyAggro aggro)
        {
            if (!Core.HasTarget) aggro.CoreCommitted = false;
            if (!aggro.CoreCommitted && CanChase && target.HasTarget && target.Type == EnemyTargetType.Player)
            {
                for (int i = 0; i < Players.Length; i++)
                {
                    if (Players[i].Entity != target.PlayerEntity) continue;
                    target.PositionXZ = Players[i].XZ;
                    return;
                }
            }
            // If this player vanished, drop the stale handle immediately.
            target = Core;
        }
    }
}
