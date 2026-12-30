using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace Snowstorm.Pursuit
{
    // TODO: Investigate Burst runtime exception introduced in Experiment 9.2.
    // Keep orchestration managed for now. Swarm jobs remain Burst compiled.
    //[BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(EnemyPursuitSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct SwarmSeparationSystem : ISystem
    {
        private EntityQuery enemies;

        public void OnCreate(ref SystemState state)
        {
            // Count and schedule against the same set of root-level pursuers.
            enemies = SystemAPI.QueryBuilder()
                .WithAll<Pursuer, LocalTransform, PhysicsVelocity, EnemyTarget>()
                .WithAllRW<PursuitMotion>()
                .WithNone<Parent>()
                .Build();
            state.RequireForUpdate(enemies);
            state.RequireForUpdate<SwarmSeparationSettings>();
        }

        // // TODO: Investigate Burst runtime exception introduced in Experiment 9.2.
        // // Keep orchestration managed for now. Swarm jobs remain Burst compiled.
        //[BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            // If separation is off or the target is missing, keep the original pursuit result.
            if (!SystemAPI.TryGetSingleton<SwarmSeparationSettings>(out var settings) ||
                !settings.UseSeparation || settings.Range <= 0f)
                return;

            float step = SystemAPI.Time.DeltaTime;
            int count = enemies.CalculateEntityCount();
            if (step <= 0f || count == 0)
                return;

            // Each enemy contributes one position. Finish writing before anyone reads the grid.
            var grid = new NativeParallelMultiHashMap<int2, SwarmMember>(count, Allocator.TempJob);
            var gather = new BuildSwarmGridJob
            {
                Grid = grid.AsParallelWriter(),
                Range = settings.Range
            };
            var built = gather.ScheduleParallel(enemies, state.Dependency);

            var steer = new SeparateSwarmJob
            {
                Grid = grid,
                Range = settings.Range,
                PushStrength = settings.PushStrength,
                Step = step
            };
            var finished = steer.ScheduleParallel(enemies, built);
            state.Dependency = grid.Dispose(finished);
        }
    }

    public struct SwarmMember
    {
        public int Id;
        public float3 Position;

        // Floor keeps positions just left of zero in cell -1.
        public static int2 Cell(float3 position, float range)
        {
            return (int2)math.floor(position.xz / range);
        }
    }

    [BurstCompile]
    public partial struct BuildSwarmGridJob : IJobEntity
    {
        public NativeParallelMultiHashMap<int2, SwarmMember>.ParallelWriter Grid;
        public float Range;

        public void Execute(Entity entity, in LocalTransform pose)
        {
            Grid.Add(SwarmMember.Cell(pose.Position, Range),
                new SwarmMember { Id = entity.Index, Position = pose.Position });
        }
    }

    [BurstCompile]
    public partial struct SeparateSwarmJob : IJobEntity
    {
        [ReadOnly] public NativeParallelMultiHashMap<int2, SwarmMember> Grid;
        public float Range;
        public float PushStrength;
        public float Step;

        // If a spawn piles up, sample at most 12 entries from EACH of the nine cells.
        // These are the first entries encountered, so very dense crowds are approximate.
        private const int SamplesPerCell = 12;

        public void Execute(
            Entity entity,
            in Pursuer pursuer,
            in LocalTransform pose,
            in EnemyTarget target,
            ref PursuitMotion motion)
        {
            // If the enemy has no valid objective, keep the pursuit result.
            if (!target.HasTarget)
                return;

            float3 position = pose.Position;
            int2 home = SwarmMember.Cell(position, Range);

            float2 offset = target.PositionXZ - position.xz;

            float distance = math.length(offset);

            float2 toward = distance > 0.00001f
                ? offset / distance
                : OverlapDirection(entity.Index, -1);

            float2 push = float2.zero;
            float brake = 0f;
            for (int z = -1; z <= 1; z++)
            {
                for (int x = -1; x <= 1; x++)
                {
                    int2 cell = home + new int2(x, z);
                    if (!Grid.TryGetFirstValue(cell, out var other, out var iterator))
                        continue;

                    int sampled = 0;
                    do
                    {
                        sampled++;
                        if (other.Id == entity.Index || math.abs(position.y - other.Position.y) >= Range)
                            continue;

                        float2 delta = position.xz - other.Position.xz;
                        float gapSquared = math.lengthsq(delta);
                        if (gapSquared >= Range * Range)
                            continue;

                        // If two enemies share the same centre, give them opposite directions.
                        float gap = math.sqrt(gapSquared);
                        float2 away = gap > 0.00001f ? delta / gap : OverlapDirection(entity.Index, other.Id);
                        float compression = Range - gap;
                        push += away * (compression * PushStrength);

                        // If someone blocks the path, ease off the chase. Neighbours behind
                        // and directly to the side still push, but don't apply the brakes.
                        float inFront = math.saturate((-math.dot(toward, away) - 0.25f) * 2f);
                        float close = math.saturate(compression / (Range * 0.14f));
                        brake = math.max(brake, inFront * close);
                    }
                    while (sampled < SamplesPerCell && Grid.TryGetNextValue(out other, ref iterator));
                }
            }

            float2 result = motion.DesiredXZ * (1f - brake) + push;

            // If the crowd pushes the front row inward, respect the player's stopping
            // radius in the request. Momentum can still carry an enemy inside it.
            float inwardLimit = math.max(-pursuer.Speed, (distance - pursuer.StopDistance) / Step);
            result -= toward * math.max(0f, math.dot(result, toward) - inwardLimit);

            // Cap only the requested speed. A physical hit can send an enemy much faster.
            float speedSquared = math.lengthsq(result);
            if (speedSquared > pursuer.Speed * pursuer.Speed)
                result *= pursuer.Speed * math.rsqrt(speedSquared);

            motion.DesiredXZ = result;
        }

        private static float2 OverlapDirection(int a, int b)
        {
            int2 pair = new int2(math.min(a, b), math.max(a, b));
            float angle = (math.hash(pair) & 65535u) * (2f * math.PI / 65536f);
            float2 direction = new float2(math.cos(angle), math.sin(angle));
            return a < b ? direction : -direction;
        }
    }
}
