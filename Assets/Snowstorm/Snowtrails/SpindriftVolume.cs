using UnityEngine;
using UnityEngine.Rendering;

namespace Snowstorm.Snow
{
    [RequireComponent(typeof(Camera)), DisallowMultipleComponent, DefaultExecutionOrder(500)]
    public sealed class SpindriftVolume : MonoBehaviour
    {
        [Header("Snow layer (metres)")]
        public float groundY;
        [Range(.2f, 5f)] public float height = 1.5f;
        [Range(5, 100)] public float reach = 40;
        [Header("Appearance")]
        public Color tint = new Color(.85f,.90f,.95f,1);
        [Range(0, 2)] public float density = .32f;
        [Range(0, 1)] public float coverage = .53f;
        [Range(3, 35)] public float cloudScale = 13;
        [Range(.4f, 6)] public float eddyScale = 2.2f;
        [Range(0, 1)] public float turbulence = .36f;
        [Header("Motion")]
        public bool followSnowPowder = true;
        [Tooltip("World X and Z metres per second when Follow Snow Powder is off.")]
        public Vector2 manualWind = new Vector2(2.83f, .99f);
        [Range(0, 2)] public float evolution = .35f;
        [Header("Rendering")]
        [Range(4, 24)] public int samples = 8;
        public bool debugDensity;
        Camera view;
        Material mat;
        Mesh triangle;
        Texture3D field;
        Vector2 offset;
        float phase;

        void OnEnable()
        {
            view = GetComponent<Camera>();
            var shader = Resources.Load<Shader>("SnowstormC3Volume");
            if (!shader || !shader.isSupported || !SystemInfo.supports3DTextures || view.orthographic)
            {
                Debug.LogError("Spindrift needs a perspective camera, supported C3 shader and 3D textures.", this);
                enabled = false;
                return;
            }
            mat = new Material(shader);
            triangle = new Mesh { name = "Spindrift screen triangle" };
            triangle.vertices = new[] { new Vector3(-1,-1,0), new Vector3(3,-1,0), new Vector3(-1,3,0) };
            triangle.triangles = new[] { 0,1,2 };
            const int n = 32;
            field = new Texture3D(n,n,n,UnityEngine.Experimental.Rendering.GraphicsFormat.R8G8B8A8_UNorm, UnityEngine.Experimental.Rendering.TextureCreationFlags.None) {
                name = "Spindrift noise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            var data = new Color32[n*n*n];
            var random = new System.Random(1203);
            for (int i=0; i<data.Length; ++i)
                data[i] = new Color32((byte)random.Next(256),(byte)random.Next(256),(byte)random.Next(256),255);
            field.SetPixels32(data);
            field.Apply(false,true);
            mat.SetTexture("_Field",field);
        }

        void LateUpdate()
        {
            if (!view.isActiveAndEnabled) return;
            Vector4 w = Shader.GetGlobalVector("_SnowstormWind");
            offset += (followSnowPowder ? new Vector2(w.x,w.y) : manualWind) * Time.deltaTime;
            phase += evolution * Time.deltaTime;
            mat.SetVector("_Layer",new Vector4(groundY,height,reach,density));
            mat.SetVector("_Shape",new Vector4(cloudScale,eddyScale,coverage,turbulence));
            mat.SetVector("_Flow",new Vector4(offset.x,offset.y,phase,debugDensity ? 1 : 0));
            mat.SetColor("_SnowTint",tint);
            mat.SetFloat("_Steps",samples);
            var draw = new RenderParams(mat) {
                camera = view, layer = gameObject.layer, receiveShadows = false,
                shadowCastingMode = ShadowCastingMode.Off,
                worldBounds = new Bounds(view.transform.position,Vector3.one * (view.farClipPlane * 2f)) };
            Graphics.RenderMesh(draw,triangle,0,Matrix4x4.identity);
        }

        void OnDisable()
        {
            if (mat) Destroy(mat);
            if (triangle) Destroy(triangle);
            if (field) Destroy(field);
        }
    }
}
