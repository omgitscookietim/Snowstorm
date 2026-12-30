using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Snowstorm.Snow.Editor
{
    public static class SnowTrailChecks
    {
        private const int Size = 128;
        private const float Pixel = 1f / 16f;
        private const float Radius = Pixel * 6f;
        private static Vector2 P(int x, int z) => new Vector2((x + 0.5f) * Pixel, (z + 0.5f) * Pixel);

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Snow V.1.2B FAIL | " + message);
        }

        // This is the only GPU readback in the package. Run it manually on an isolated small map.
        private static Color[] Read(SnowTrailMap map)
        {
            // Remember which texture Unity was previously rendering into.
            RenderTexture previous = RenderTexture.active;

            // Create a temporary texture for reading the snow simulation.
            RenderTexture staging = RenderTexture.GetTemporary(
                Size, Size, 0,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Linear);

            var cpu = new Texture2D(
                Size, Size,
                TextureFormat.RGBA32,
                false, true);

            try
            {
                // Copy the GPU snow data into the temporary texture.
                Graphics.Blit(map.Texture, staging);
                RenderTexture.active = staging;

                // Read the texture back into CPU memory.
                cpu.ReadPixels(new Rect(0, 0, Size, Size), 0, 0, false);

                return cpu.GetPixels();
            }
            finally
            {
                // Restore Unity's previous rendering state and release memory.
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(staging);
                UnityEngine.Object.DestroyImmediate(cpu);
            }
        }

        private static Color Sample(SnowTrailMap map, Color[] pixels, Vector2 p)
        {
            Vector2 uv = (p - map.Corner) / map.MetresPerPixel;
            int x = Mathf.FloorToInt(uv.x);
            int z = Mathf.FloorToInt(uv.y);
            Check(x >= 0 && z >= 0 && x < Size && z < Size, "Test probe outside map.");
            return pixels[z * Size + x];
        }

        [MenuItem("Tools/Snowstorm/Check Snow Trails")]
        public static void Run()
        {
            Debug.Log(SnowTrailMap.Report);
            var surface = Shader.Find("Snowstorm/SnowGroundTrails");
            Check(surface != null && surface.isSupported && !ShaderUtil.ShaderHasError(surface),
                "Check SnowGroundTrails.shader and the active URP pipeline.");
            ComputeShader writer = Resources.Load<ComputeShader>(SnowTrailMap.ResourceName);
            Check(writer != null && writer.HasKernel("StepSnow") && writer.HasKernel("ClearSnow"),
                "Missing compute asset or kernel. Keep the Resources folder.");
            Check(SnowTrailMap.Supported, SnowTrailMap.Report);

            using var map = new SnowTrailMap(writer, Size, 8f);
            var path = new SnowTrailPath();
            Vector2 a = P(-24, 6), b = P(8, 6);
            Check(path.StartFor(a, 3f) == a, "First contact should be a point.");
            Vector2 from = path.StartFor(b, 3f);
            Check(from == a, "Lost continuous contact.");
            map.Step(Vector2.zero, from, b, Radius, 0f, 10f);
            Color[] pixels = Read(map);
            for (int x = -24; x <= 8; x++)
                Check(Sample(map, pixels, P(x, 6)).r > 0.99f, "Gap in swept stroke.");
            Check(Sample(map, pixels, P(-8, 12)).g > 0.90f &&
                  Sample(map, pixels, P(-8, 0)).g > 0.90f, "Missing powder rim.");
            Check(Sample(map, pixels, P(-8, 18)).r < 0.01f, "Stroke too wide.");

            Vector2 moved = new Vector2(0.75f, -0.75f);
            map.Step(moved, b, b, 0f, 5f, 10f);
            pixels = Read(map);
            Check(Mathf.Abs(Sample(map, pixels, P(-8, 6)).r - 0.5f) < 0.005f,
                "Wrong world-space shift or recovery rate.");
            Check(Sample(map, pixels, P(-8, -6)).r == 0f, "Airborne stamp or camera-relative drift.");
            map.Step(moved, b, b, 0f, 5f, 10f);
            foreach (Color pixel in Read(map))
                Check(pixel.r == 0f && pixel.g == 0f, "Snow did not recover fully.");

            // The landing is close enough to join without an explicit contact break.
            map.Clear();
            Vector2 takeoff = P(-12, -24), landing = P(12, -24);
            path.Break();
            map.Step(Vector2.zero, path.StartFor(takeoff, 2f), takeoff, Radius, 0f, 10f);
            path.Break();
            map.Step(Vector2.zero, path.StartFor(landing, 2f), landing, Radius, 0f, 10f);
            pixels = Read(map);
            Check(Sample(map, pixels, takeoff).r > 0.99f && Sample(map, pixels, landing).r > 0.99f &&
                  Sample(map, pixels, P(0, -24)).r == 0f, "A line crossed the simulated jump.");
            Vector2 warp = P(-44, 11);
            Check(path.StartFor(warp, 2f) == warp, "Teleport was joined to the last point.");
            map.Step(new Vector2(10f, -9f), warp, warp, 0f, 0f, 10f);
            foreach (Color pixel in Read(map))
                Check(pixel.r == 0f && pixel.g == 0f, "Old history wrapped across a large shift.");
            Debug.Log("Snow V.1.2B PASS | GPU sweep, rims, world anchoring, recovery, contact breaks and teleport reset.");
        }
    }
}
