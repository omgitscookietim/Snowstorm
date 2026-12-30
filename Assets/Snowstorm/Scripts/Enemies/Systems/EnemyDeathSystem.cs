using Snowstorm.Pursuit;
using Snowstorm.Splash;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;

namespace Snowstorm.Combat
{
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(SplashImpactSystem))]
    [UpdateAfter(typeof(MeleeCombatSystem))]
    [UpdateBefore(typeof(EndFixedStepSimulationEntityCommandBufferSystem))]
    public partial struct EnemyDeathSystem : ISystem
    {
        public void OnUpdate(ref SystemState state)
        {
            var end = SystemAPI.GetSingleton<EndFixedStepSimulationEntityCommandBufferSystem.Singleton>();
            var commands = end.CreateCommandBuffer(state.WorldUnmanaged).AsParallelWriter();
            var expire = new ExpireCorpsesJob { Step = SystemAPI.Time.DeltaTime, Commands = commands };
            state.Dependency = expire.ScheduleParallel(state.Dependency);
            var die = new EnemyDeathJob { Commands = end.CreateCommandBuffer(state.WorldUnmanaged).AsParallelWriter() };
            state.Dependency = die.ScheduleParallel(state.Dependency);
        }
    }

    [BurstCompile]
    public partial struct EnemyDeathJob : IJobEntity
    {
        public EntityCommandBuffer.ParallelWriter Commands;
        public void Execute(Entity entity, [ChunkIndexInQuery] int key, in EnemyHealth hp)
        {
            if (hp.Current > 0f) return;
            // Remove gameplay, but leave the body and its current velocity alone.
            Commands.RemoveComponent<Pursuer>(key, entity);
            Commands.RemoveComponent<PursuitMotion>(key, entity);
            Commands.RemoveComponent<EnemyTarget>(key, entity);
            Commands.RemoveComponent<EnemyAggro>(key, entity);
            Commands.RemoveComponent<MeleeAttack>(key, entity);
            Commands.RemoveComponent<EnemyHealth>(key, entity);
            Commands.AddComponent(key, entity, new CorpseLifetime { Remaining = hp.CorpseSeconds });
            Commands.AddComponent(key, entity, new URPMaterialPropertyBaseColor { Value = new float4(0.35f, 0.35f, 0.35f, 1f) });
        }
    }

    [BurstCompile]
    public partial struct ExpireCorpsesJob : IJobEntity
    {
        public float Step;
        public EntityCommandBuffer.ParallelWriter Commands;
        public void Execute(Entity entity, [ChunkIndexInQuery] int key, ref CorpseLifetime corpse)
        {
            corpse.Remaining -= Step;
            if (corpse.Remaining <= 0f) Commands.DestroyEntity(key, entity);
        }
    }
}
