using System;
using UnityEngine;

namespace Snowstorm.Snow
{
    // GPU storage is independent of the player. This version accepts one swept disc per update.
    // A later tiled horde writer can keep the same two channels and world-to-texture mapping.
    public sealed class SnowTrailMap : IDisposable
    {
        public const string ResourceName = "SnowstormTrailStep";
        public const int Levels = 2048;

        private readonly ComputeShader compute;
        private readonly int clearKernel, stepKernel, groups;
        private RenderTexture current, spare;
        private Vector2Int origin;
        private bool located;
        private double recoveryRemainder;

        public RenderTexture Texture => current;
        public int Size { get; }
        public float MetresPerPixel { get; }
        public Vector2 Corner => new Vector2(origin.x * MetresPerPixel, origin.y * MetresPerPixel);
        public bool Ready => current && spare && current.IsCreated() && spare.IsCreated();

        // Check whether the GPU supports reading and writing this texture format.
        private static bool Writable(RenderTextureFormat format) =>
            SystemInfo.SupportsRenderTextureFormat(format) &&
            SystemInfo.SupportsRandomWriteOnRenderTextureFormat(format);

// Prefer the smaller texture format when available.
        public static RenderTextureFormat Format =>
            Writable(RenderTextureFormat.RGHalf)
                ? RenderTextureFormat.RGHalf
                : RenderTextureFormat.ARGBHalf;

        public static bool Supported =>
            SystemInfo.supportsComputeShaders && Writable(Format);

// Report individual GPU capabilities for troubleshooting.
        public static string Report =>
            $"Snow | {SystemInfo.graphicsDeviceName} / {SystemInfo.graphicsDeviceType} " +
            $"| compute {SystemInfo.supportsComputeShaders} " +
            $"| RGHalf writable {Writable(RenderTextureFormat.RGHalf)} " +
            $"| ARGBHalf writable {Writable(RenderTextureFormat.ARGBHalf)} " +
            $"| async readback {SystemInfo.supportsAsyncGPUReadback} " +
            $"| selected {(Supported ? Format.ToString() : "none")}";

        public SnowTrailMap(ComputeShader shader, int size, float span)
        {
            if (!shader || !Supported) throw new NotSupportedException("Snow trails require compute and writable RGHalf.");
            if (size < 8 || size > SystemInfo.maxTextureSize || span <= 0f)
                throw new ArgumentOutOfRangeException(nameof(size));
            compute = shader;
            Size = size;
            MetresPerPixel = span / size;
            groups = (size + 7) / 8;
            clearKernel = shader.FindKernel(
                Format == RenderTextureFormat.RGHalf ? "ClearSnow" : "ClearWide");

            stepKernel = shader.FindKernel(
                Format == RenderTextureFormat.RGHalf ? "StepSnow" : "StepWide");
            try
            {
                current = Allocate("Snow trails A");
                spare = Allocate("Snow trails B");
                Clear();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private RenderTexture Allocate(string label)
        {
            var rt = new RenderTexture(Size, Size, 0, Format, RenderTextureReadWrite.Linear)
            {
                name = label, enableRandomWrite = true, useMipMap = false, autoGenerateMips = false,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            if (rt.Create()) return rt;
            Release(rt);
            throw new InvalidOperationException("Failed to create " + label);
        }

        public void Clear()
        {
            compute.SetInt("_Size", Size);
            compute.SetTexture(clearKernel, "_NextSnow", current);
            compute.Dispatch(clearKernel, groups, groups, 1);
            compute.SetTexture(clearKernel, "_NextSnow", spare);
            compute.Dispatch(clearKernel, groups, groups, 1);
            recoveryRemainder = 0;
            located = false;
        }

        // All coordinates are horizontal world metres. Radius zero updates existing tracks only.
        public void Step(Vector2 centre, Vector2 start, Vector2 end, float radius,
            float elapsed, float recoverySeconds)
        {
            Vector2Int next = new Vector2Int(Mathf.FloorToInt(centre.x / MetresPerPixel) - Size / 2,
                Mathf.FloorToInt(centre.y / MetresPerPixel) - Size / 2);
            Vector2Int shift = located ? next - origin : Vector2Int.zero;
            origin = next;
            located = true;
            Vector2 min = Corner;
            Vector2 a = (start - min) / MetresPerPixel;
            Vector2 b = (end - min) / MetresPerPixel;

            // Carry fractional steps across updates. Half-float rounding cannot stall slow recovery.
            recoveryRemainder += Levels * (double)Mathf.Max(0f, elapsed) / Mathf.Max(0.01f, recoverySeconds);
            double whole = Math.Floor(recoveryRemainder);
            recoveryRemainder -= whole;
            compute.SetInt("_Size", Size);
            compute.SetFloat("_Melt", (float)Math.Min(1.0, whole / Levels));
            compute.SetVector("_Shift", new Vector4(shift.x, shift.y, 0f, 0f));
            compute.SetVector("_Path", new Vector4(a.x, a.y, b.x, b.y));
            compute.SetFloat("_RadiusPixels", Mathf.Max(0f, radius) / MetresPerPixel);
            compute.SetTexture(stepKernel, "_PreviousSnow", current);
            compute.SetTexture(stepKernel, "_NextSnow", spare);
            compute.Dispatch(stepKernel, groups, groups, 1);
            RenderTexture swap = current;
            current = spare;
            spare = swap;
        }

        private static void Release(RenderTexture rt)
        {
            if (!rt) return;
            rt.Release();
            if (Application.isPlaying) UnityEngine.Object.Destroy(rt);
            else UnityEngine.Object.DestroyImmediate(rt);
        }

        public void Dispose()
        {
            Release(current);
            Release(spare);
            current = spare = null;
        }
    }

    // Contact is observed every frame, even when the GPU updates at a lower rate.
    public struct SnowTrailPath
    {
        private bool linked;
        private Vector2 lastStamp;

        public void Break() => linked = false;

        public Vector2 StartFor(Vector2 point, float maxSegment)
        {
            Vector2 start = linked && (point - lastStamp).sqrMagnitude <= maxSegment * maxSegment
                ? lastStamp : point;
            lastStamp = point;
            linked = true;
            return start;
        }
    }
}
