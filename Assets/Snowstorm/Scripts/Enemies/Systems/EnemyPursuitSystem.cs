using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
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

        public void Execute(in Pursuer pursuer, in LocalTransform pose, ref PhysicsVelocity velocity)
        {
            // If the player disappears, stop chasing but keep falling normally.
            float2 planar = float2.zero;
            if (HasTarget)
            {
                // Ignore jump height. Enemy and player can stand at different elevations.
                float2 offset = TargetXZ - pose.Position.xz;
                planar = DesiredVelocity(offset, pursuer.Speed, pursuer.StopDistance, Step);
            }

            // Physics integrates position, gravity and contacts. Steering only owns X and Z.
            velocity.Linear = new float3(planar.x, velocity.Linear.y, planar.y);
        }

        public static float2 DesiredVelocity(float2 offset, float speed, float stopDistance, float dt)
        {
            float distance = math.length(offset);
            if (dt <= 0f || distance <= stopDistance || distance <= 0.00001f)
                return float2.zero;

            // If this tick would carry the enemy through its stopping point, shorten the step.
            float approachSpeed = math.min(speed, (distance - stopDistance) / dt);
            return offset * (approachSpeed / distance);
        }
    }
}
