using Snowstorm.Pursuit;
using Snowstorm.Combat;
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
        private EntityQuery hordeSettings;

        public void OnCreate(ref SystemState state)
        {
            hordeSettings = SystemAPI.QueryBuilder().WithAll<HordeAggroSettings>().Build();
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
            int settingsCount = hordeSettings.CalculateEntityCount();
            float memory = settingsCount == 1 ? hordeSettings.GetSingleton<HordeAggroSettings>().DamageMemorySeconds
                : settingsCount == 0 ? HordeAggroSettings.DefaultMemory : 0f;
            var impacts = new SplashContactsJob
            {
                Gravity = gravity,
                Now = SystemAPI.Time.ElapsedTime, Memory = memory,
                Owners = SystemAPI.GetComponentLookup<ProjectileOwner>(true),
                Players = SystemAPI.GetComponentLookup<PursuitTarget>(true),
                Aggro = SystemAPI.GetComponentLookup<EnemyAggro>(true),
                Credits = SystemAPI.GetBufferLookup<DamageCredit>(false),
                Health = SystemAPI.GetComponentLookup<EnemyHealth>(false),
                Damage = SystemAPI.GetComponentLookup<SplashDamage>(true),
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
        public double Now;
        public float Memory;
        [ReadOnly] public ComponentLookup<ProjectileOwner> Owners;
        [ReadOnly] public ComponentLookup<PursuitTarget> Players;
        [ReadOnly] public ComponentLookup<EnemyAggro> Aggro;
        public BufferLookup<DamageCredit> Credits;
        public ComponentLookup<EnemyHealth> Health;
        [ReadOnly] public ComponentLookup<SplashDamage> Damage;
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

            // An old projectile still does physical damage if its owner has died.
            // It cannot pull an enemy onto a different player or a respawned life.
            Entity attacker = Owners.HasComponent(shot) ? Owners[shot].Player : Entity.Null;
            bool owned = attacker != Entity.Null && Players.HasComponent(attacker);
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

                // Apply damage after launch so a lethal hit retains its physical impulse.
                if (Damage.HasComponent(shot) && Health.HasComponent(enemy))
                {
                    EnemyHealth hp = Health[enemy];
                    if (hp.Current > 0f)
                    {
                        SplashDamage damage = Damage[shot];
                        float t = math.saturate(math.length(offset.xz) / math.max(settings.Radius, 0.0001f));
                        float before = hp.Current;
                        hp.Current = math.max(0f, before - math.lerp(damage.Center, damage.Edge, t));
                        Health[enemy] = hp;
                        if (owned && Aggro.HasComponent(enemy) && Credits.HasBuffer(enemy))
                        {
                            DamageAggro.RecordLoss(Credits[enemy], attacker, before, hp.Current,
                                Aggro[enemy].CoreCommitted, Now, Memory);
                        }
                    }
                }
            }
            seen.Dispose();
            hits.Dispose();
        }
    }
}
