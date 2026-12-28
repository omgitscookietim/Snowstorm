using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Extensions;
using Unity.Physics.Systems;

namespace Snowstorm.Splash
{
    public struct ArmedSplash : IComponentData
    {
        public byte Spent;
    }

    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(global::ProjectileSpawnSystem))]
    [UpdateBefore(typeof(PhysicsSystemGroup))]
    public partial struct SplashLaunchSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            // Only run on ticks where a new splash projectile actually needs setup.
            var fresh = SystemAPI.QueryBuilder()
                .WithAll<SplashSettings, ProjectileLifetime, PhysicsVelocity>()
                .WithAll<PhysicsCollider>().WithNone<ArmedSplash>().Build();
            state.RequireForUpdate(fresh);
        }

        public void OnUpdate(ref SystemState state)
        {
            using var ecb = new EntityCommandBuffer(Allocator.Temp);
            foreach (var (settings, velocity, collider, entity) in
                SystemAPI.Query<RefRO<SplashSettings>, RefRW<PhysicsVelocity>, RefRW<PhysicsCollider>>()
                    .WithAll<ProjectileLifetime>().WithNone<ArmedSplash>().WithEntityAccess())
            {
                // Only the fired ball should report contacts. Preserve its existing filter.
                PhysicsCollider shape = collider.ValueRO;
                if (!shape.IsValid)
                    continue;
                if (!shape.IsUnique)
                    shape.MakeUnique(entity, ecb);
                shape.Value.Value.SetCollisionResponse(CollisionResponsePolicy.CollideRaiseCollisionEvents);
                collider.ValueRW = shape;

                // Elevate the shot once. Unity Physics takes over the entire flight.
                PhysicsVelocity launch = velocity.ValueRO;
                launch.Linear = SplashMath.Loft(launch.Linear, settings.ValueRO.LoftDegrees);
                velocity.ValueRW = launch;
                ecb.AddComponent(entity, new ArmedSplash());
            }
            ecb.Playback(state.EntityManager);
        }
    }

    public static class SplashMath
    {
        public static float3 Loft(float3 initial, float degrees)
        {
            float horizontal = math.length(initial.xz);
            if (horizontal < 0.0001f || degrees <= 0f)
                return initial;
            float elevation = math.atan2(initial.y, horizontal) + math.radians(degrees);
            elevation = math.min(elevation, math.radians(89.9f));
            float2 planar = initial.xz * (math.cos(elevation) / horizontal);
            return new float3(planar.x, math.sin(elevation), planar.y) * math.length(initial);
        }

        // The higher central column and the wider middle ring form the splash.
        public static bool LaunchEnemy(in SplashSettings settings, float3 offset, float gravity,
            ref float3 linear, out float airTime)
        {
            airTime = 0f;
            float r = settings.Radius;
            float d2 = math.lengthsq(offset);
            if (r <= 0f || d2 >= r * r || gravity <= 0f)
                return false;

            float t = math.sqrt(d2) / r;
            float weight = 1f - math.smoothstep(0.1f, 1f, t);
            if (weight < 0.01f || (settings.Height <= 0f && settings.Spread <= 0f))
                return false;

            // A descending ball can leave the struck enemy moving into the ground.
            // Redirect that motion into a launch, preserving any stronger upward travel.
            float lift = math.sqrt(2f * gravity * settings.Height) * weight;
            float2 outward = math.normalizesafe(offset.xz);
            float fan = math.min(1f, 2.2f * t) * weight;
            float2 planar = linear.xz;
            if (settings.Spread > 0f)
                planar = planar * (1f - 0.85f * weight) + outward * (settings.Spread * fan);

            float up = lift > 0f ? math.max(linear.y, lift) : linear.y;
            linear = new float3(planar.x, up, planar.y);
            // Estimate the flight to the same height on the flat Playground.
            airTime = 2f * math.max(0f, up) / gravity;
            return true;
        }
    }
}
