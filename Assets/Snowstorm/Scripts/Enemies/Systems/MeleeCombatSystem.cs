using Snowstorm.Pursuit;
using Snowstorm.Splash;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Physics.Systems;
using Unity.Transforms;

namespace Snowstorm.Combat
{
    // One instance for this single-player run. Only the resolve job subtracts HP.
    public struct CombatVitals : IComponentData
    {
        public int PlayerHP;
        public int CoreHP;
        public float ProtectionLeft;
        public int PlayerThreats;
        public int CoreThreats;
        public float PlayerWarning;
        public float CoreWarning;
    }

    // The bridge creates this once. The flat Playground uses 1 m diameter enemy spheres.
    public struct CombatArena : IComponentData
    {
        public float RestingY;
    }

    public struct AttackReport
    {
        public EnemyTargetType Target;
        public int Damage;
        public float Progress;
    }

    public static class MeleeRules
    {
        public static bool InReach(float3 position, float verticalSpeed, float restingY,
            in PursuitMotion motion, in EnemyTarget target, float reach)
        {
            if (!target.HasTarget || motion.CoastRemaining > 0f || motion.Recovering)
                return false;
            // If a splash just launched the enemy, cancel even on the first airborne tick.
            if (math.abs(position.y - restingY) > 0.18f || math.abs(verticalSpeed) > 1f)
                return false;
            return math.distancesq(position.xz, target.PositionXZ) <= reach * reach;
        }

        public static int Tick(ref MeleeAttack attack, EnemyTargetType selected, bool canStrike, float dt)
        {
            attack.CooldownLeft = math.max(0f, attack.CooldownLeft - dt);
            if (!canStrike || attack.CooldownLeft > 0.00001f)
            {
                attack.WindupLeft = 0f;
                return 0;
            }

            if (attack.WindupLeft > 0f && attack.LockedTarget == selected)
            {
                // The original target is still in reach. Finish the current swing.
                attack.WindupLeft = math.max(0f, attack.WindupLeft - dt);
            }
            else
            {
                // If the enemy changed targets, the new target gets a full warning.
                attack.LockedTarget = selected;
                attack.WindupLeft = attack.Windup;
            }

            if (attack.WindupLeft > 0.00001f)
                return 0;

            attack.WindupLeft = 0f;
            attack.CooldownLeft = attack.Cooldown;
            return attack.Damage;
        }

        public static int TickSelected(ref MeleeAttack attack, ref EnemyAggro aggro,
            in EnemyTarget target, bool canStrike, float dt)
        {
            // A change between two player entities also deserves a fresh windup.
            if (attack.WindupLeft > 0f && target.Type == EnemyTargetType.Player &&
                aggro.SwingPlayer != target.PlayerEntity)
                attack.WindupLeft = 0f;
            aggro.SwingPlayer = target.PlayerEntity;

            int damage = Tick(ref attack, target.Type, canStrike, dt);
            // Only a genuine windup or an instant hit commits the enemy. Walking toward
            // the Core is still interruptible. A cancelled swing does not erase commitment.
            if (target.HasTarget && target.Type == EnemyTargetType.Core && canStrike &&
                (attack.WindupLeft > 0f || damage > 0))
                aggro.CoreCommitted = true;
            return damage;
        }

        public static void Apply(ref CombatVitals hp, in AttackReport report)
        {
            if (report.Target == EnemyTargetType.Player)
            {
                if (hp.ProtectionLeft > 0f || hp.PlayerHP <= 0)
                    return;
                if (report.Damage > 0)
                    hp.PlayerHP = math.max(0, hp.PlayerHP - report.Damage);
                else
                {
                    hp.PlayerThreats++;
                    hp.PlayerWarning = math.max(hp.PlayerWarning, report.Progress);
                }
            }
            else if (report.Target == EnemyTargetType.Core)
            {
                if (report.Damage > 0)
                    hp.CoreHP = math.max(0, hp.CoreHP - report.Damage);
                else
                {
                    hp.CoreThreats++;
                    hp.CoreWarning = math.max(hp.CoreWarning, report.Progress);
                }
            }
        }
    }

    // Keep scheduling in managed code. Both simulation jobs use Burst.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(PhysicsSystemGroup))]
    [UpdateAfter(typeof(SplashImpactSystem))]
    public partial struct MeleeCombatSystem : ISystem
    {
        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<CombatArena>();
            state.RequireForUpdate<CombatVitals>();
        }

        public void OnUpdate(ref SystemState state)
        {
            if (!SystemAPI.TryGetSingleton<CombatArena>(out var arena))
                return;
            float step = SystemAPI.Time.DeltaTime;
            if (step <= 0f)
                return;

            var reports = new NativeQueue<AttackReport>(Allocator.TempJob);
            var attacks = new CheckAttacksJob
            {
                Arena = arena,
                Health = SystemAPI.GetComponentLookup<EnemyHealth>(true),
                Players = SystemAPI.GetComponentLookup<PursuitTarget>(true),
                Step = step,
                Reports = reports.AsParallelWriter()
            };
            var checkedAttacks = attacks.ScheduleParallel(state.Dependency);
            var resolve = new ResolveAttacksJob { Reports = reports, Step = step };
            var resolved = resolve.Schedule(checkedAttacks);
            state.Dependency = reports.Dispose(resolved);
        }
    }

    [BurstCompile]
    [WithNone(typeof(Parent))]
    public partial struct CheckAttacksJob : IJobEntity
    {
        public CombatArena Arena;
        [ReadOnly] public ComponentLookup<EnemyHealth> Health;
        [ReadOnly] public ComponentLookup<PursuitTarget> Players;
        public float Step;
        public NativeQueue<AttackReport>.ParallelWriter Reports;

        public void Execute(Entity entity, in LocalTransform pose, in PhysicsVelocity velocity,
            in PursuitMotion motion, in EnemyTarget target, ref MeleeAttack attack, ref EnemyAggro aggro)
        {
            if (Health.HasComponent(entity) && Health[entity].Current <= 0f)
                return;

            // Honor the target chosen by the horde allocator, even if someone else is closer.
            bool allowed = target.Type == EnemyTargetType.Core ||
                (target.Type == EnemyTargetType.Player && target.PlayerEntity != Entity.Null &&
                 Players.HasComponent(target.PlayerEntity) &&
                 math.abs(Players[target.PlayerEntity].Position.y - pose.Position.y) <= 1.35f);
            bool canStrike = allowed && MeleeRules.InReach(pose.Position, velocity.Linear.y,
                Arena.RestingY, in motion, in target, attack.Reach);
            int damage = MeleeRules.TickSelected(ref attack, ref aggro, in target, canStrike, Step);
            if (damage == 0 && attack.WindupLeft <= 0f)
                return;

            Reports.Enqueue(new AttackReport
            {
                Target = target.Type,
                Damage = damage,
                Progress = attack.WindupLeft > 0f ? math.saturate(1f - attack.WindupLeft / attack.Windup) : 0f
            });
        }
    }

    [BurstCompile]
    public partial struct ResolveAttacksJob : IJobEntity
    {
        public NativeQueue<AttackReport> Reports;
        public float Step;

        public void Execute(ref CombatVitals hp)
        {
            hp.PlayerThreats = hp.CoreThreats = 0;
            hp.PlayerWarning = hp.CoreWarning = 0f;
            while (Reports.TryDequeue(out var report))
                MeleeRules.Apply(ref hp, in report);
            hp.ProtectionLeft = math.max(0f, hp.ProtectionLeft - Step);
        }
    }
}
