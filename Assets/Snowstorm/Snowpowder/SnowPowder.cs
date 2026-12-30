using UnityEngine;
using UnityEngine.Rendering;

namespace Snowstorm.Snow
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class SnowPowder : MonoBehaviour
    {
        [Header("Appearance")]
        [SerializeField] private Material particleMaterial;
        [SerializeField] private Color powderColor = new Color(.78f,.86f,.96f,.22f);
        [SerializeField] private Color flakeColor = new Color(.82f,.9f,1f,.65f);
        [Header("Wind")]
        [SerializeField] private Vector2 windDirection = new Vector2(1,.35f);
        [Min(0)] [SerializeField] private float windSpeed = 3f;
        [SerializeField] private float groundY = 0f;
        [Header("Emission")]
        [Min(0)] [SerializeField] private float runningRate = 0f;
        [Min(0)] [SerializeField] private int landingCount = 8;
        [Min(0)] [SerializeField] private float driftRate = 12f;
        [Min(0)] [SerializeField] private float snowfallRate = 65f;
        [Min(1)] [SerializeField] private float weatherRadius = 22f;
        private CharacterController controller;
        private ParticleSystem powder, drift, flakes;
        [Header("Spindrift blanket")]
        [Range(0, .3f)] [SerializeField] private float blanketStrength = .09f;
        [Range(0, 1)] [SerializeField] private float airborneOpacity = .12f;
        private Material runtimeMaterial, driftMaterial;
        private Texture2D driftTexture;
        private Texture2D texture;
        private bool wasGrounded;
        private float airborneTime, runBudget, driftBudget, flakeBudget;
        private Vector3 lastPosition;

        private void OnEnable()
        {
            controller = GetComponent<CharacterController>();
            Shader shader = Shader.Find("Snowstorm/SoftSnowParticle");
            if (!particleMaterial && !shader)
            {
                Debug.LogError("Snow powder shader missing.", this);
                enabled = false;
                return;
            }
            runtimeMaterial = particleMaterial ? new Material(particleMaterial) : new Material(shader);
            texture = MakeTexture();
            runtimeMaterial.SetTexture("_BaseMap", texture);
            powder = CreateSystem("Player powder", 350);
            drift = CreateSystem("Ground spindrift", 450);
            flakes = CreateSystem("Ambient snowfall", 900);
            driftTexture = MakeDriftTexture();
            driftMaterial = new Material(runtimeMaterial);
            driftMaterial.SetTexture("_BaseMap", driftTexture);
            drift.GetComponent<ParticleSystemRenderer>().sharedMaterial = driftMaterial;
            var dm = drift.main; dm.startSize3D = true;
            var noise = drift.noise;
            noise.enabled = true;
            noise.separateAxes = true;

            noise.strengthX = .15f;
            noise.strengthY = .045f;
            noise.strengthZ = .15f;

            noise.frequency = .22f;
            noise.scrollSpeed = .18f;
            noise.damping = true;
            lastPosition = transform.position;
            wasGrounded = controller.isGrounded;
        }

        private static Texture2D MakeTexture()
        {
            const int size = 64;
            var tex = new Texture2D(size,size,TextureFormat.RGBA32,false,true);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var pixels = new Color[size*size];
            for (int y=0;y<size;y++) for(int x=0;x<size;x++)
            {
                Vector2 p = new Vector2((x+.5f)/size*2-1,(y+.5f)/size*2-1);
                float a = Mathf.Clamp01(1-p.sqrMagnitude);
                a = a*a*a;
                pixels[y*size+x] = new Color(1,1,1,a);
            }
            tex.SetPixels(pixels); tex.Apply(false,true); return tex;
        }

        private static Texture2D MakeDriftTexture()
        {
            const int w = 128, h = 64;
            var tex = new Texture2D(w,h,TextureFormat.RGBA32,false,true);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var pixels = new Color[w*h];
            for(int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                float u=(x+.5f)/w, v=(y+.5f)/h;
                float edge = Mathf.Pow(Mathf.Sin(u*Mathf.PI)*Mathf.Sin(v*Mathf.PI), 1.5f);
                float n = .65f*Mathf.PerlinNoise(u*4+13,v*3+7)+.35f*Mathf.PerlinNoise(u*11+4,v*8+19);
                pixels[y*w+x]=new Color(1,1,1,edge*Mathf.SmoothStep(0,1,n));
            }
            tex.SetPixels(pixels); tex.Apply(false,true); return tex;
        }

        private ParticleSystem CreateSystem(string label, int max)
        {
            var go = new GameObject(label);
            go.transform.SetParent(transform,false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.startSpeed = 0;
            main.gravityModifier = 0;
            var emission = ps.emission; emission.enabled = false;
            var shape = ps.shape; shape.enabled = false;
            var color = ps.colorOverLifetime; color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.12f),new GradientAlphaKey(.65f,.65f),new GradientAlphaKey(0,1)});
            color.color = new ParticleSystem.MinMaxGradient(gradient);
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = runtimeMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ps.Play(); return ps;
        }

        private static int Budget(ref float budget,float rate,float dt)
        {
            budget += rate*dt;
            int count = Mathf.FloorToInt(budget); budget -= count; return count;
        }

        private static void Emit(ParticleSystem ps, Vector3 pos, Vector3 velocity, float size, float life, Color color)
        {
            var p = new ParticleSystem.EmitParams { position=pos,velocity=velocity,startSize=size,startLifetime=life,startColor=color,rotation=Random.Range(0f,360f) };
            ps.Emit(p,1);
        }

        private void LateUpdate()
        {
            if (!powder) return;
            float dt = Mathf.Min(Time.deltaTime,.1f);
            if (dt<=0) return;
            Vector3 pos = transform.position;
            Vector3 delta = pos-lastPosition; lastPosition=pos;
            bool grounded = controller.enabled && controller.isGrounded;
            bool teleported = delta.magnitude>5f;
            if (teleported) { powder.Clear(); drift.Clear(); flakes.Clear(); airborneTime=0; runBudget=0; }
            Vector3 wind = new Vector3(windDirection.x,0,windDirection.y).normalized*windSpeed;
            Shader.SetGlobalVector("_SnowstormWind", new Vector4(wind.x,wind.z,blanketStrength,0));
            float speed = new Vector2(delta.x,delta.z).magnitude/Mathf.Max(Time.deltaTime,.0001f);
            Vector3 foot = transform.TransformPoint(controller.center)-Vector3.up*(controller.height*.5f*transform.lossyScale.y);
            if (grounded && !teleported)
            {
                int count = Budget(ref runBudget,runningRate*Mathf.Clamp01((speed-.3f)/6f),dt);
                if (!wasGrounded && airborneTime>.18f) count+=landingCount;
                for(int i=0;i<count;i++)
                {
                    Vector2 jitter=Random.insideUnitCircle*.32f;
                    Emit(powder,foot+new Vector3(jitter.x,.12f,jitter.y),wind*.45f+new Vector3(jitter.x,Random.Range(.12f,.65f),jitter.y),Random.Range(.25f,.65f),Random.Range(.45f,1.1f),powderColor);
                }
                airborneTime=0;
            }
            else if (!teleported && controller.enabled) airborneTime+=dt;
            else airborneTime=0;
            wasGrounded=grounded;
            for(int i=0,n=Budget(ref driftBudget,driftRate,dt);i<n;i++)
            {
                Vector2 offset=Random.insideUnitCircle*weatherRadius;
                var p = new ParticleSystem.EmitParams {
                    position = new Vector3(
                        pos.x + offset.x,
                        groundY + Random.Range(.3f, .75f),
                        pos.z + offset.y
                    ),

                    velocity = wind * Random.Range(.7f, 1.3f)
                               + Vector3.up * Random.Range(.005f, .045f),

                    startSize3D = new Vector3(
                        Random.Range(7f, 12f),
                        Random.Range(.35f, 1.25f),
                        1f
                    ),

                    startLifetime = Random.Range(2.5f, 8f),

                    startColor = new Color(
                        powderColor.r,
                        powderColor.g,
                        powderColor.b,
                        airborneOpacity * Random.Range(.35f, 1.15f)
                    ),

                    rotation = Random.Range(-3f, 3f)
                };
                WorldSnowDrift.Emit(drift, p, wind);
            }
            // Slowly vary the amount of airborne snow.
            float gustNoise = Mathf.PerlinNoise(
                Time.time * .18f,
                42.7f
            );

            float gustMultiplier = Mathf.Lerp(
                .25f,
                1.75f,
                gustNoise
            );

            float currentDriftRate = driftRate * gustMultiplier;

            for (int i = 0, n = Budget(
                     ref driftBudget, currentDriftRate, dt); i < n; i++)
            {
                Vector2 offset=Random.insideUnitCircle*weatherRadius;
                Emit(flakes,new Vector3(pos.x+offset.x,groundY+Random.Range(2f,9f),pos.z+offset.y),wind*.65f+Vector3.down*Random.Range(.7f,1.5f),Random.Range(.035f,.09f),Random.Range(2f,5f),flakeColor);
            }
        }

        private void OnDisable()
        {
            if(powder) { powder.Stop(); Destroy(powder.gameObject); }
            if(drift) { drift.Stop(); Destroy(drift.gameObject); }
            if(flakes) { flakes.Stop(); Destroy(flakes.gameObject); }
            if(runtimeMaterial) Destroy(runtimeMaterial);
            if(texture) Destroy(texture);
            if(driftTexture) Destroy(driftTexture);
            if(driftMaterial) Destroy(driftMaterial);
            Shader.SetGlobalVector("_SnowstormWind", Vector4.zero);
            powder=drift=flakes=null;
            runBudget=driftBudget=flakeBudget=airborneTime=0;
        }
    }
}
