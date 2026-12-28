using Snowstorm.Pursuit;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace Snowstorm.Splash
{
    [BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(PhysicsSystemGroup))]
    public partial struct SplashImpactSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<ArmedSplash>();
            state.RequireForUpdate<PhysicsWorldSingleton>();
            state.RequireForUpdate<SimulationSingleton>();
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            float gravity = SystemAPI.TryGetSingleton<PhysicsStep>(out var step)
                ? -step.Gravity.y : -PhysicsStep.Default.Gravity.y;

            var end = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
            var simulation = SystemAPI.GetSingleton<SimulationSingleton>();
            var impacts = new SplashContactsJob
            {
                Gravity = gravity,
                World = SystemAPI.GetSingleton<PhysicsWorldSingleton>(),
                Settings = SystemAPI.GetComponentLookup<SplashSettings>(true),
                Poses = SystemAPI.GetComponentLookup<LocalTransform>(true),
                Armed = SystemAPI.GetComponentLookup<ArmedSplash>(false),
                Pursuers = SystemAPI.GetComponentLookup<Pursuer>(true),
                Motors = SystemAPI.GetComponentLookup<PursuitMotion>(false),
                Velocities = SystemAPI.GetComponentLookup<PhysicsVelocity>(false),
                Commands = end.CreateCommandBuffer(state.WorldUnmanaged)
            };
            // A single event stream serializes simultaneous shots that affect the same enemy.
            state.Dependency = impacts.Schedule(simulation, state.Dependency);
        }
    }

    [BurstCompile]
    public struct SplashContactsJob : ICollisionEventsJob
    {
        public float Gravity;
        [ReadOnly] public PhysicsWorldSingleton World;
        [ReadOnly] public ComponentLookup<SplashSettings> Settings;
        [ReadOnly] public ComponentLookup<LocalTransform> Poses;
        public ComponentLookup<ArmedSplash> Armed;
        [ReadOnly] public ComponentLookup<Pursuer> Pursuers;
        public ComponentLookup<PursuitMotion> Motors;
        public ComponentLookup<PhysicsVelocity> Velocities;
        public EntityCommandBuffer Commands;

        public void Execute(CollisionEvent contact)
        {
            TryBurst(contact.EntityA);
            TryBurst(contact.EntityB);
        }

        private void TryBurst(Entity shot)
        {
            if (!Armed.HasComponent(shot) || Armed[shot].Spent != 0)
                return;

            // Several enemies may touch one ball in a single tick. Consume it exactly once.
            Armed[shot] = new ArmedSplash { Spent = 1 };
            Commands.DestroyEntity(shot);
            SplashSettings settings = Settings[shot];
            float3 centre = Poses[shot].Position;

            // Query only around an actual impact. The precise falloff uses current ECS poses.
            var hits = new NativeList<DistanceHit>(Allocator.Temp);
            if (!World.OverlapSphere(centre, settings.Radius, ref hits, CollisionFilter.Default))
            {
                hits.Dispose();
                return;
            }

            var seen = new NativeHashSet<Entity>(hits.Length, Allocator.Temp);
            for (int i = 0; i < hits.Length; i++)
            {
                Entity enemy = hits[i].Entity;
                if (!Pursuers.HasComponent(enemy) || !Motors.HasComponent(enemy) || !Velocities.HasComponent(enemy) ||
                    !Poses.HasComponent(enemy) || !seen.Add(enemy))
                    continue;

                PhysicsVelocity velocity = Velocities[enemy];
                float3 offset = Poses[enemy].Position - centre;
                if (!SplashMath.LaunchEnemy(in settings, offset, Gravity, ref velocity.Linear, out float flight))
                    continue;

                // Hand the launch to the existing motor. Record the new XZ speed so its
                // next tick cannot replace a long airborne coast with the short hit timer.
                PursuitMotion motor = Motors[enemy];
                float change = math.distance(velocity.Linear.xz, motor.LastMotorXZ);
                Pursuer pursuer = Pursuers[enemy];
                if (change >= pursuer.ImpactThreshold)
                {
                    motor.PeakDeflection = math.max(motor.PeakDeflection, change);
                    flight = math.max(flight, pursuer.CoastSeconds);
                }
                motor.LastMotorXZ = velocity.Linear.xz;
                motor.Initialized = true;
                motor.Recovering = true;
                motor.CoastRemaining = math.max(motor.CoastRemaining, flight);
                Motors[enemy] = motor;
                Velocities[enemy] = velocity;
            }
            seen.Dispose();
            hits.Dispose();
        }
    }
}
