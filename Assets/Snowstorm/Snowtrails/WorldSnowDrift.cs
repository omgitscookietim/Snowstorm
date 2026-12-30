// Snowstorm V.1.2C.2 | Place beside SnowPowder.cs, in the same assembly.
// Replace only drift.Emit(p,1); with WorldSnowDrift.Emit(drift, p, wind);
// Automatically attached to the runtime drift child. No scene setup required.
using UnityEngine;

namespace Snowstorm.Snow
{
    [DisallowMultipleComponent]
    public sealed class WorldSnowDrift : MonoBehaviour
    {
        // Two planes diverge by 30 degrees. Their shared long axis follows wind.
        private const float HalfAngle = 2.5f;
        private Mesh sheets;
        private float heading;

        public static void Emit(ParticleSystem system, ParticleSystem.EmitParams p, Vector3 wind)
        {
            if (!system.TryGetComponent<WorldSnowDrift>(out var owner))
                owner = system.gameObject.AddComponent<WorldSnowDrift>();

            if (!owner.sheets) owner.Configure(system);

            // Retain the last heading in calm air. Positive Unity yaw turns +X toward -Z.
            if (wind.x * wind.x + wind.z * wind.z > 0.000001f)
                owner.heading = Mathf.Atan2(-wind.z, wind.x) * Mathf.Rad2Deg;

            // Use the emitter's existing random roll as horizontal variation instead.
            float jitter = p.rotation;
            var size = p.startSize3D;
            p.startSize3D = new Vector3(size.x, size.y, size.x);
            p.rotation3D = new Vector3(0f, owner.heading + jitter, 0f);
            system.Emit(p, 1);
        }

        private void Configure(ParticleSystem system)
        {
            var main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSize3D = true;
            main.startRotation3D = true;

            var vertices = new Vector3[8];
            var uv = new Vector2[8];
            var colors = new Color[8];
            for (int i = 0; i < 2; i++)
            {
                int k = 4 * i;
                Vector3 side = Quaternion.Euler(0, i == 0 ? -HalfAngle : HalfAngle, 0)
                    * (Vector3.right * 0.5f);
                Vector3 up = Vector3.up * 0.5f;
                vertices[k] = -side - up;
                vertices[k+1] = side - up;
                vertices[k+2] = side + up;
                vertices[k+3] = -side + up;
                uv[k] = Vector2.zero;
                uv[k+1] = Vector2.right;
                uv[k+2] = Vector2.one;
                uv[k+3] = Vector2.up;
                for (int j = k; j < k + 4; j++) colors[j] = Color.white;
            }
            sheets = new Mesh { name = "Snowstorm wind sheets" };
            sheets.vertices = vertices;
            sheets.uv = uv;
            sheets.colors = colors;
            sheets.triangles = new[] { 0,1,2,0,2,3,4,5,6,4,6,7 };
            sheets.RecalculateNormals();
            sheets.RecalculateBounds();
            var target = system.GetComponent<ParticleSystemRenderer>();
            target.renderMode = ParticleSystemRenderMode.Mesh;
            target.mesh = sheets;
            target.alignment = ParticleSystemRenderSpace.World;
        }

        private void OnDestroy()
        {
            if (sheets) Destroy(sheets);
        }
    }
}
