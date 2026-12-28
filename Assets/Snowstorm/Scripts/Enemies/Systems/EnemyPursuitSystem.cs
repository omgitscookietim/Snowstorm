using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace Snowstorm.Pursuit
{
    [BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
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
            // Copy the target once per physics tick. Enemies can then work independently.
            bool hasTarget = SystemAPI.TryGetSingleton<PursuitTarget>(out var target);
            var job = new PursuitJob
            {
                HasTarget = hasTarget,
                TargetXZ = target.Position.xz,
                Step = SystemAPI.Time.DeltaTime
            };
            state.Dependency = job.ScheduleParallel(state.Dependency);
        }
    }

    [BurstCompile]
    [WithNone(typeof(Parent))]
    public partial struct PursuitJob : IJobEntity
    {
        public bool HasTarget;
        public float2 TargetXZ;
        public float Step;

        public void Execute(in Pursuer pursuer, in LocalTransform pose, ref PursuitMotion motion)
        {
            // If the player disappears, ask the motor to slow down.
            float2 planar = float2.zero;
            if (HasTarget)
            {
                // Ignore jump height. Enemy and player can stand at different elevations.
                float2 offset = TargetXZ - pose.Position.xz;
                planar = DesiredVelocity(offset, pursuer.Speed, pursuer.StopDistance, Step, pursuer.Acceleration);
            }

            // Leave incoming momentum intact. Separation can still refine this request.
            motion.DesiredXZ = planar;
        }

        public static float2 DesiredVelocity(float2 offset, float speed, float stopDistance, float dt,
            float acceleration = 60f)
        {
            float distance = math.length(offset);
            if (dt <= 0f || distance <= stopDistance || distance <= 0.00001f)
                return float2.zero;

            // Slow down early enough to brake near the player, even with acceleration limits.
            float gap = distance - stopDistance;
            float brakeSpeed = math.sqrt(2f * acceleration * gap);
            float approachSpeed = math.min(speed, math.min(brakeSpeed, gap / dt));
            return offset * (approachSpeed / distance);
        }
    }
}
