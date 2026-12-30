using Player;
using Snowstorm.Pursuit;
using Unity.Entities;
using UnityEngine;

namespace Snowstorm.Combat
{
    // Keep this component on the main-scene Player root, outside the SubScene.
    [DefaultExecutionOrder(600)]
    [DisallowMultipleComponent]
    public sealed class DefenseSessionBridge : MonoBehaviour
    {
        [Header("Health")]
        [Min(1)] public int PlayerHealth = 100;
        [Min(1)] public int CoreHealth = 1000;
        [Min(0.1f)] public float RespawnDelay = 5f;
        [Min(0f)] public float RespawnProtection = 2f;

        [Header("Playground")]
        [Tooltip("Optional stationary marker. If empty, the player returns to the original start position.")]
        public Transform SpawnPoint;
        [Tooltip("Optional Body child to hide while dead. Keep the camera outside this child.")]
        public GameObject Body;
        [Tooltip("World Y of the top surface of PursuitGround. Enemy sphere radius is 0.5 m.")]
        public float FloorY;
        public bool ShowHUD = true;

        private PlayerDriver driver;
        private PlayerMotor motor;
        private PlayerWeapon weapon;
        private PlayerTargetBridge bridge;
        private CharacterController controller;
        private Vector3 start;
        private World owner;
        private Entity session;
        private CombatVitals hp;
        private bool down, lost, bodyWasVisible, hasData;
        private float remaining, savedScale;
        private GUIStyle label, heading;

        private void Awake()
        {
            start = transform.position;
            driver = GetComponent<PlayerDriver>();
            motor = GetComponent<PlayerMotor>();
            weapon = GetComponent<PlayerWeapon>();
            bridge = GetComponent<PlayerTargetBridge>();
            controller = GetComponent<CharacterController>();
            if (!driver || !motor || !weapon || !bridge || !controller)
            {
                Debug.LogError("Defense Session needs the Player root with Driver, Motor, Weapon, Target Bridge and Character Controller.", this);
                enabled = false;
                return;
            }

            if (Body && (Body == gameObject || !Body.transform.IsChildOf(transform)))
            {
                Debug.LogWarning("Body must be a visual child of the Player. Leaving it visible.", this);
                Body = null;
            }
        }

        private void Start() => EnsureSession();

        private bool EnsureSession()
        {
            if (!enabled) return false;
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return false;
            EntityManager em = world.EntityManager;
            if (owner == world && session != Entity.Null && em.Exists(session))
                return true;

            Release();
            var existing = em.CreateEntityQuery(ComponentType.ReadOnly<CombatVitals>());
            int count = existing.CalculateEntityCount();
            existing.Dispose();
            if (count != 0)
            {
                Debug.LogError("Only one Defense Session should be active. Check the Player root.", this);
                enabled = false;
                return false;
            }

            owner = world;
            session = em.CreateEntity(ComponentType.ReadWrite<CombatArena>(),
                ComponentType.ReadWrite<CombatVitals>());
            hp = new CombatVitals { PlayerHP = PlayerHealth, CoreHP = CoreHealth };
            em.SetComponentData(session, new CombatArena { RestingY = FloorY + 0.5f });
            em.SetComponentData(session, hp);
            hasData = true;
            return true;
        }

        private void LateUpdate()
        {
            if (lost || !EnsureSession()) return;
            EntityManager em = owner.EntityManager;
            // Read a single health snapshot after simulation. This can wait for the resolve job.
            hp = em.GetComponentData<CombatVitals>(session);
            if (hp.CoreHP <= 0)
            {
                // Core destruction wins over a simultaneous respawn or player death.
                if (!down) SuspendPlayer();
                savedScale = Time.timeScale;
                Time.timeScale = 0f;
                lost = true;
                Debug.Log("Core destroyed. Stop Play Mode to reset Playground.", this);
                return;
            }
            if (!down && hp.PlayerHP <= 0)
            {
                down = true;
                remaining = RespawnDelay;
                SuspendPlayer();
                return;
            }
            if (!down) return;

            // With input off, let any jump finish and horizontal movement settle.
            if (controller.enabled) motor.Move(Vector3.zero);
            remaining -= Time.deltaTime;
            if (remaining > 0f) return;

            controller.enabled = false;
            transform.position = SpawnPoint ? SpawnPoint.position : start;
            controller.enabled = true;

            hp.PlayerHP = PlayerHealth;
            hp.ProtectionLeft = RespawnProtection;
            hp.PlayerThreats = 0;
            hp.PlayerWarning = 0f;
            em.SetComponentData(session, hp);
            down = false;
            ResumePlayer();
        }

        private void SuspendPlayer()
        {
            // The existing bridge releases the player target. Enemies can keep attacking the Core.
            bridge.enabled = false;
            driver.enabled = false;
            weapon.enabled = false;
            bodyWasVisible = Body && Body.activeSelf;
            if (bodyWasVisible) Body.SetActive(false);
        }

        private void ResumePlayer()
        {
            if (Body && bodyWasVisible) Body.SetActive(true);
            if (bridge) bridge.enabled = true;
            if (driver) driver.enabled = true;
            if (weapon) weapon.enabled = true;
        }

        private void OnDisable() => Release();

        private void Release()
        {
            if (lost) Time.timeScale = savedScale;
            if ((down || lost) && gameObject.activeInHierarchy && Application.isPlaying)
                ResumePlayer();
            down = lost = hasData = false;
            if (owner != null && owner.IsCreated && session != Entity.Null)
            {
                var em = owner.EntityManager;
                if (em.Exists(session)) em.DestroyEntity(session);
            }
            owner = null;
            session = Entity.Null;
        }

        // A temporary, dependency-free HUD. It never queries ECS from OnGUI.
        private void OnGUI()
        {
            if (!hasData || (!ShowHUD && !lost && !down) || Event.current.type != EventType.Repaint)
                return;
            if (label == null)
            {
                label = new GUIStyle(GUI.skin.label) { fontSize = 14, fontStyle = FontStyle.Bold };
                label.normal.textColor = Color.white;
                heading = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = 24 };
            }

            Matrix4x4 old = GUI.matrix;
            float scale = Mathf.Clamp(Screen.height / 900f, 0.8f, 2f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            if (ShowHUD)
            {
                DrawBar(16f, "CORE", hp.CoreHP, CoreHealth, hp.CoreThreats, hp.CoreWarning,
                    new Color(0.21f, 0.85f, 0.70f));
                string name = hp.ProtectionLeft > 0f ? $"YOU   Shield {hp.ProtectionLeft:F1}s" : "YOU";
                DrawBar(91f, name, hp.PlayerHP, PlayerHealth, hp.PlayerThreats, hp.PlayerWarning,
                    new Color(0.28f, 0.67f, 1f));
            }
            if (down || lost)
            {
                float x = Screen.width / scale / 2f;
                float y = Screen.height / scale / 2f;
                Fill(new Rect(x - 225, y - 50, 450, 100), new Color(0.04f, 0.07f, 0.12f, 0.95f));
                GUI.Label(new Rect(x - 225, y - 41, 450, 44),
                    lost ? "CORE DESTROYED" : $"Respawning in {Mathf.CeilToInt(remaining)}s", heading);
                GUI.Label(new Rect(x - 180, y + 8, 360, 26),
                    lost ? "Stop Play Mode to restart this test." : "The horde is still attacking the Core.", label);
            }
            GUI.matrix = old;
        }

        private void DrawBar(float y, string title, int now, int max, int threats, float warning, Color color)
        {
            Fill(new Rect(16, y, 292, 71), new Color(0.03f, 0.06f, 0.10f, 0.9f));
            GUI.Label(new Rect(27, y + 3, 175, 23), title, label);
            GUI.Label(new Rect(205, y + 3, 100, 23), $"{now} / {max}", label);
            Fill(new Rect(28, y + 29, 268, 11), new Color(0.23f, 0.26f, 0.32f));
            Fill(new Rect(28, y + 29, 268 * Mathf.Clamp01((float)now / max), 11), color);
            if (threats == 0) return;
            GUI.Label(new Rect(27, y + 43, 172, 24), $"Winding up   {threats}", label);
            Fill(new Rect(191, y + 51, 105, 6), new Color(0.26f, 0.20f, 0.15f));
            Fill(new Rect(191, y + 51, 105 * warning, 6), new Color(1f, 0.63f, 0.18f));
        }

        private static void Fill(Rect rect, Color color)
        {
            if (rect.width <= 0f) return;
            Color saved = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = saved;
        }
    }
}
