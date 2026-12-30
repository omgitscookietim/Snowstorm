using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace Snowstorm.Pursuit
{
    [BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(EnemyTargetingSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct EnemyPursuitSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<Pursuer>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var job = new PursuitJob
            {
                Step = SystemAPI.Time.DeltaTime
            };

            state.Dependency = job.ScheduleParallel(state.Dependency);
        }
    }

    [BurstCompile]
    [WithNone(typeof(Parent))]
    public partial struct PursuitJob : IJobEntity
    {
        public float Step;

        public void Execute(
            in Pursuer pursuer,
            in LocalTransform pose,
            in EnemyTarget target,
            ref PursuitMotion motion)
        {
            float2 planar = float2.zero;

            // If the enemy has a valid target, move toward it.
            if (target.HasTarget)
            {
                float2 offset =
                    target.PositionXZ - pose.Position.xz;

                planar = DesiredVelocity(
                    offset,
                    pursuer.Speed,
                    pursuer.StopDistance,
                    Step,
                    pursuer.Acceleration);
            }

            // Request movement without overwriting physical momentum.
            motion.DesiredXZ = planar;
        }

        public static float2 DesiredVelocity(
            float2 offset,
            float speed,
            float stopDistance,
            float dt,
            float acceleration = 60f)
        {
            float distance = math.length(offset);

            if (dt <= 0f ||
                distance <= stopDistance ||
                distance <= 0.00001f)
                return float2.zero;

            // Slow down early enough to brake near the selected target.
            float gap = distance - stopDistance;
            float brakeSpeed = math.sqrt(2f * acceleration * gap);

            float approachSpeed = math.min(
                speed,
                math.min(brakeSpeed, gap / dt));

            return offset * (approachSpeed / distance);
        }
    }
}