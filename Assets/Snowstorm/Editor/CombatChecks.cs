using Snowstorm.Pursuit;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Physics;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;

namespace Snowstorm.Combat.Editor
{
    public static class CombatChecks
    {
        [MenuItem("Tools/Snowstorm/Check Combat")]
        public static void Check()
        {
            if (!CheckTiming()) { Debug.LogError("Combat timing or retargeting failed."); return; }
            if (!CheckReach()) { Debug.LogError("Combat range or knockback cancellation failed."); return; }
            if (!CheckDamage()) { Debug.LogError("Combat hit aggregation or protection failed."); return; }

            if (!EditorApplication.isPlaying)
            {
                Debug.Log("Combat checks passed. Run again during Play Mode to inspect the horde.");
                return;
            }
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated)
            {
                Debug.LogWarning("Waiting for the ECS world.");
                return;
            }

            var em = world.EntityManager;
            var vitals = em.CreateEntityQuery(ComponentType.ReadOnly<CombatVitals>());
            var all = em.CreateEntityQuery(ComponentType.ReadOnly<Pursuer>());
            var attackers = em.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<MeleeAttack>(), ComponentType.ReadOnly<EnemyTarget>(),
                    ComponentType.ReadOnly<PursuitMotion>(), ComponentType.ReadOnly<PhysicsVelocity>(),
                    ComponentType.ReadOnly<LocalTransform>() },
                None = new[] { ComponentType.ReadOnly<Parent>() }
            });
            try
            {
                int sessions = vitals.CalculateEntityCount();
                int total = all.CalculateEntityCount();
                int count = attackers.CalculateEntityCount();
                if (sessions != 1 || count == 0)
                {
                    Debug.LogWarning($"Combat | sessions {sessions} | pursuers {total} | melee matches {count}. " +
                        "Expect one Defense Session on Player and Melee Attack Authoring on the enemy prefab.");
                    return;
                }

                var hp = em.GetComponentData<CombatVitals>(vitals.GetSingletonEntity());
                using var targets = attackers.ToComponentDataArray<EnemyTarget>(Allocator.TempJob);
                int core = 0, player = 0;
                for (int i = 0; i < targets.Length; i++)
                {
                    if (!targets[i].HasTarget) continue;
                    if (targets[i].Type == EnemyTargetType.Player) player++;
                    else if (targets[i].Type == EnemyTargetType.Core) core++;
                }
                string status = $"Combat | melee matches {count}/{total} | pursuing Core {core}, player {player}, " +
                    $"other or none {count - core - player} | HP Core {hp.CoreHP}, player {hp.PlayerHP} | " +
                    $"winding up on Core {hp.CoreThreats}, player {hp.PlayerThreats}";
                if (total == count) Debug.Log(status);
                else Debug.LogWarning(status + " | Check every enemy prefab.");
            }
            finally
            {
                attackers.Dispose();
                all.Dispose();
                vitals.Dispose();
            }
        }

        private static bool CheckTiming()
        {
            var a = new MeleeAttack { Windup = 0.35f, Cooldown = 1f, Damage = 5 };
            const float dt = 0.05f;
            const EnemyTargetType core = EnemyTargetType.Core;
            const EnemyTargetType player = EnemyTargetType.Player;
            for (int i = 0; i < 7; i++)
                if (MeleeRules.Tick(ref a, core, true, dt) != 0) return false;

            // Change target on the original hit tick. The new swing must start from zero.
            if (MeleeRules.Tick(ref a, player, true, dt) != 0 || a.WindupLeft != a.Windup) return false;
            for (int i = 0; i < 6; i++)
                if (MeleeRules.Tick(ref a, player, true, dt) != 0) return false;
            if (MeleeRules.Tick(ref a, player, false, dt) != 0 || a.WindupLeft != 0f) return false;
            for (int i = 0; i < 7; i++)
                if (MeleeRules.Tick(ref a, core, true, dt) != 0) return false;
            if (MeleeRules.Tick(ref a, core, true, dt) != 5) return false;

            a.Windup = 0f;
            for (int i = 0; i < 19; i++)
                if (MeleeRules.Tick(ref a, player, true, dt) != 0) return false;
            return MeleeRules.Tick(ref a, player, true, dt) == 5 &&
                   MeleeRules.Tick(ref a, player, true, dt) == 0;
        }

        private static bool CheckReach()
        {
            var t = new EnemyTarget { HasTarget = true, PositionXZ = float2.zero };
            var m = new PursuitMotion();
            var p = new float3(1.75f, 0.5f, 0f);
            if (!MeleeRules.InReach(p, 0f, 0.5f, in m, in t, 1.75f)) return false;
            if (MeleeRules.InReach(p, 0f, 0.5f, in m, in t, 1.7f)) return false;
            if (MeleeRules.InReach(p, 8f, 0.5f, in m, in t, 1.75f)) return false;
            m.CoastRemaining = 0.1f;
            if (MeleeRules.InReach(p, 0f, 0.5f, in m, in t, 1.75f)) return false;
            m.CoastRemaining = 0f;
            m.Recovering = true;
            if (MeleeRules.InReach(p, 0f, 0.5f, in m, in t, 1.75f)) return false;
            m.Recovering = false;
            t.HasTarget = false;
            return !MeleeRules.InReach(p, 0f, 0.5f, in m, in t, 1.75f);
        }

        private static bool CheckDamage()
        {
            var hp = new CombatVitals { PlayerHP = 10, CoreHP = 50 };
            var core = new AttackReport { Target = EnemyTargetType.Core, Damage = 5 };
            var player = new AttackReport { Target = EnemyTargetType.Player, Damage = 5 };
            var reports = new NativeQueue<AttackReport>(Allocator.Temp);
            try
            {
                var resolve = new ResolveAttacksJob { Step = 1f / 60f, Reports = reports };
                reports.Enqueue(core);
                reports.Enqueue(player);
                reports.Enqueue(core);
                resolve.Execute(ref hp);
                if (hp.CoreHP != 40 || hp.PlayerHP != 5) return false;
                hp.ProtectionLeft = 2f;
                reports.Enqueue(player);
                reports.Enqueue(core);
                resolve.Execute(ref hp);
                if (hp.CoreHP != 35 || hp.PlayerHP != 5) return false;
                hp.PlayerHP = 0;
                hp.ProtectionLeft = 0f;
                reports.Enqueue(core);
                reports.Enqueue(player);
                resolve.Execute(ref hp);
                return hp.PlayerHP == 0 && hp.CoreHP == 30;
            }
            finally { reports.Dispose(); }
        }
    }
}
