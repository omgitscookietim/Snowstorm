Shader "Snowstorm/SpindriftVolumeC3"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-50" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            ColorMask RGB
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            TEXTURE3D(_Field);
            SAMPLER(sampler_Field);
            CBUFFER_START(UnityPerMaterial)
                float4 _Layer, _Shape, _Flow, _SnowTint;
                float _Steps;
            CBUFFER_END
            float4 Vert(float3 p : POSITION) : SV_POSITION { return float4(p.xy,0.5,1); }
            float3 NoiseAt(float3 p)
            {
                float3 f = frac(p);
                float3 uvw = (floor(p) + f*f*(3.0-2.0*f) + 0.5) / 32.0;
                return SAMPLE_TEXTURE3D_LOD(_Field,sampler_Field,uvw,0).rgb;
            }
            half4 Frag(float4 screen : SV_POSITION) : SV_Target
            {
                float2 uv = GetNormalizedScreenSpaceUV(screen);
                float depth = SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                    depth = lerp(UNITY_NEAR_CLIP_VALUE,1.0,depth);
                #endif
                float3 eye = GetCameraPositionWS();
                float3 delta = ComputeWorldSpacePosition(uv,depth,UNITY_MATRIX_I_VP) - eye;
                float dist = max(length(delta),0.0001);
                float3 ray = delta/dist;
                float dy = abs(ray.y)<0.00001 ? (ray.y<0 ? -0.00001 : 0.00001) : ray.y;
                float t0 = (_Layer.x-eye.y)/dy;
                float t1 = (_Layer.x+_Layer.y-eye.y)/dy;
                float startT = max(0.0,min(t0,t1));
                float endT = min(min(dist,_Layer.z),max(t0,t1));
                if (endT<=startT) return half4(0,0,0,_Flow.w);
                int steps = clamp((int)_Steps,4,24);
                float stride = (endT-startT)/steps;
                float jitter = frac(52.982 * frac(dot(floor(screen.xy),float2(.06711056,.00583715))));
                float tau = 0;
                [loop] for(int s=0;s<steps;s++)
                {
                    float t = startT + (s + .25 + .5*jitter)*stride;
                    float3 pos = eye + ray*t;
                    float h = saturate((pos.y-_Layer.x)/_Layer.y);
                    float2 xz = pos.xz-_Flow.xy;
                    float3 broad = NoiseAt(float3(xz/_Shape.x,h*.55+_Flow.z*.12));
                    float3 eddy = NoiseAt(float3(xz/_Shape.y+(broad.gb-.5)*1.6,h*1.7-_Flow.z));
                    float fine = NoiseAt(float3(xz*2.5/_Shape.y+eddy.gb,h*3+_Flow.z)).r;
                    float mass = broad.r*.75+broad.g*.25 + _Shape.w*((eddy.r-.5)+.4*(fine-.5));
                    float roof = clamp(.14+.75*broad.b+_Shape.w*(eddy.g-.5),.08,1.0);
                    float d = smoothstep(.36,.72,mass+_Shape.z-.5)*(1-smoothstep(.04,roof,h));
                    d *= 1-smoothstep(.68*_Layer.z,_Layer.z,t);
                    tau += d * stride;
                }
                float a = 1-exp(-tau*_Layer.w);
                if (_Flow.w>.5) return half4(a,a,a,1);
                return half4(_SnowTint.rgb,a*_SnowTint.a);
            }
            ENDHLSL
        }
    }
}
