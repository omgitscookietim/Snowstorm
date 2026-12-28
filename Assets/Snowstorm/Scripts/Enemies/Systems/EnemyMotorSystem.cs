using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace Snowstorm.Pursuit
{
    // Each enemy keeps its own steering request and recovery history between fixed steps.
    public struct PursuitMotion : IComponentData
    {
        public float2 DesiredXZ;
        public float2 LastMotorXZ;
        public float CoastRemaining;
        public bool Recovering;
        public bool Initialized;
        public float PeakDeflection;
    }

    [BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(EnemyPursuitSystem))]
    [UpdateAfter(typeof(SwarmSeparationSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct EnemyMotorSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<PursuitMotion>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var motor = new EnemyMotorJob { Step = SystemAPI.Time.DeltaTime };
            state.Dependency = motor.ScheduleParallel(state.Dependency);
        }
    }

    [BurstCompile]
    [WithNone(typeof(Parent))]
    public partial struct EnemyMotorJob : IJobEntity
    {
        public float Step;

        public void Execute(in Pursuer pursuer, ref PursuitMotion motion, ref PhysicsVelocity velocity)
        {
            if (Step <= 0f)
                return;

            // Physics has already applied the impact. Compare with our previous output
            // so a change of target or a sharp turn cannot trigger a false hit.
            float2 current = velocity.Linear.xz;
            float changeSq = math.lengthsq(current - motion.LastMotorXZ);
            if (motion.Initialized && changeSq >= pursuer.ImpactThreshold * pursuer.ImpactThreshold)
            {
                // A fresh shove during recovery can start another coast.
                motion.CoastRemaining = pursuer.CoastSeconds;
                motion.Recovering = true;
                motion.PeakDeflection = math.max(motion.PeakDeflection, math.sqrt(changeSq));
            }

            // During the coast the enemy gets carried along. If the timer ends partway
            // through this tick, only use the remaining time for steering.
            float coast = math.min(motion.CoastRemaining, Step);
            motion.CoastRemaining -= coast;
            float steeringTime = Step - coast;
            if (steeringTime > 0f)
            {
                float acceleration = motion.Recovering
                    ? pursuer.RecoveryAcceleration
                    : pursuer.Acceleration;

                // Bound the change in velocity. A fast enemy can keep travelling
                // faster than its running speed until it regains control.
                float2 delta = motion.DesiredXZ - current;
                float distanceSq = math.lengthsq(delta);
                float maxChange = acceleration * steeringTime;
                if (distanceSq <= maxChange * maxChange)
                {
                    current = motion.DesiredXZ;
                    motion.Recovering = false;
                }
                else
                {
                    current += delta * (maxChange * math.rsqrt(distanceSq));

                    // A moving crowd can change the request every tick. Restore normal
                    // control once the body is back within running speed.
                    if (motion.Recovering && math.lengthsq(current) <= pursuer.Speed * pursuer.Speed)
                        motion.Recovering = false;
                }
            }

            // The next tick will compare the solver's output against this exact value.
            motion.LastMotorXZ = current;
            motion.Initialized = true;
            velocity.Linear = new float3(current.x, velocity.Linear.y, current.y);
        }
    }
}
