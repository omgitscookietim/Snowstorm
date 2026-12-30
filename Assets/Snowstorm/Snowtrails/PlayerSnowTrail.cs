using System;
using UnityEngine;

namespace Snowstorm.Snow
{
    // PlayerDriver moves in Update. DefenseSession disables it while the player is dead.
    [DefaultExecutionOrder(800)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerSnowTrail : MonoBehaviour
    {
        [Header("Contact")]
        [Tooltip("Drag PlayerDriver here. Auto-detected on this GameObject if left empty.")]
        [SerializeField] private Behaviour movementSource;
        [Tooltip("Break the stroke across a respawn, warp or unusually long hitch.")]
        [Min(0.1f)] public float MaxSegmentMetres = 2f;
        [Tooltip("Optional on a flat map. Ignore contact with elevated platforms.")]
        public bool CheckFloorHeight;
        public float FloorY;
        [Min(0.01f)] public float FloorTolerance = 0.20f;

        [Header("Snow in metres")]
        [Range(0.25f, 2f)] public float TrailWidth = 0.76f;
        [Range(0f, 0.16f)] public float Depth = 0.055f;
        [Range(0f, 0.08f)] public float RimHeight = 0.022f;
        [Range(0.5f, 90f)] public float RecoverySeconds = 10f;

        [Header("Local texture")]
        [Tooltip("Changing span or resolution clears the trail history.")]
        [Range(12f, 160f)] public float SpanMetres = 64f;
        public enum MapSize { Low = 512, Standard = 1024, High = 2048 }
        public MapSize Resolution = MapSize.Standard;
        [Range(10, 60)] public int UpdatesPerSecond = 30;
        [Tooltip("Show blue compression and warm rims on the ground during Play Mode.")]
        public bool DebugMask;

        private static PlayerSnowTrail owner;
        private static readonly int FieldId = Shader.PropertyToID("_SS_TrailField");
        private static readonly int MapId = Shader.PropertyToID("_SS_TrailMap");
        private static readonly int ProfileId = Shader.PropertyToID("_SS_TrailProfile");
        private CharacterController controller;
        private ComputeShader writer;
        private SnowTrailMap map;
        private SnowTrailPath path;
        private float elapsed, phase, span;
        private bool first;

        private void FindDriver()
        {
            if (movementSource) return;
            foreach (MonoBehaviour item in GetComponents<MonoBehaviour>())
                if (item && item.GetType().Name == "PlayerDriver") { movementSource = item; break; }
        }

        private void Reset() => FindDriver();

        private void OnEnable()
        {
            if (owner && owner != this)
            {
                Debug.LogWarning("Only one PlayerSnowTrail can publish the local snow map.", this);
                enabled = false;
                return;
            }
            owner = this;
            controller = GetComponent<CharacterController>();
            FindDriver();
            if (!movementSource)
                Debug.LogWarning("Assign PlayerDriver to Movement Source to suppress trails while dead.", this);
            writer = Resources.Load<ComputeShader>(SnowTrailMap.ResourceName);
            if (!writer || !SnowTrailMap.Supported)
            {
                Debug.LogError(
                    "Snow trails disabled. Compute asset loaded=" +
                    (writer != null) + " | " + SnowTrailMap.Report,
                    this);
                enabled = false;
                return;
            }
            Rebuild();
        }

        private void Rebuild()
        {
            ReleaseMap();
            try
            {
                span = Mathf.Max(1f, SpanMetres);
                map = new SnowTrailMap(writer, (int)Resolution, span);
                first = true;
                phase = elapsed = 0f;
                if (TrailWidth < 6f * map.MetresPerPixel)
                    Debug.LogWarning("The trail spans fewer than six texels. Reduce Span Metres or raise Resolution.", this);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                enabled = false;
            }
        }

        private void LateUpdate()
        {
            if (map == null || !map.Ready || (int)Resolution != map.Size || !Mathf.Approximately(span, SpanMetres))
            {
                Rebuild();
                if (map == null) return;
            }

            bool contact = controller.enabled && controller.isGrounded &&
                (!movementSource || movementSource.isActiveAndEnabled);
            if (contact && CheckFloorHeight)
                contact = Mathf.Abs(controller.bounds.min.y - FloorY) <= FloorTolerance;
            if (!contact) path.Break();

            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            elapsed += dt;
            phase += dt;
            float interval = 1f / Mathf.Max(1, UpdatesPerSecond);
            if (!first && phase + 0.000001f < interval) return;
            phase = Mathf.Max(0f, phase - interval) % interval;
            first = false;

            Vector3 centre = transform.TransformPoint(controller.center);
            Vector2 point = new Vector2(centre.x, centre.z);
            Vector2 start = contact ? path.StartFor(point, MaxSegmentMetres) : point;
            map.Step(point, start, point, contact ? TrailWidth * 0.5f : 0f, elapsed, RecoverySeconds);
            elapsed = 0f;

            Vector2 corner = map.Corner;
            Shader.SetGlobalTexture(FieldId, map.Texture);
            Shader.SetGlobalVector(MapId, new Vector4(corner.x, corner.y, 1f / span, map.MetresPerPixel));
            Shader.SetGlobalVector(ProfileId, new Vector4(Depth, RimHeight, 1f, DebugMask ? 1f : 0f));
        }

        // Call before an explicit short teleport that keeps the controller enabled.
        public void BreakTrail() => path.Break();

        [ContextMenu("Clear snow history")]
        public void ClearHistory()
        {
            path.Break();
            if (map != null && map.Ready) map.Clear();
            first = true;
        }

        private void ReleaseMap()
        {
            Shader.SetGlobalVector(ProfileId, Vector4.zero);
            Shader.SetGlobalTexture(FieldId, Texture2D.blackTexture);
            map?.Dispose();
            map = null;
            path.Break();
        }

        private void OnDisable()
        {
            if (owner != this) return;
            ReleaseMap();
            owner = null;
        }
    }
}
