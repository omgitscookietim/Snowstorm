Shader "Snowstorm/SnowGroundTrails"
{
    Properties
    {
        [Header(Snow Colors)]
        _BaseColor("Snow Color", Color) = (0.84, 0.88, 0.94, 1)
        _ShadeColor("Snow Shade Color", Color) = (0.60, 0.69, 0.80, 1)
        _MacroScale("Color Variation Scale", Range(0.01, 1)) = 0.12
        _MacroStrength("Color Variation Strength", Range(0, 1)) = 0.18

        [Header(Wind Patterns)]
        _WindScale("Wind Pattern Scale", Range(0.1, 5)) = 0.65
        _WindStrength("Wind Pattern Strength", Range(0, 1)) = 0.12
        _WindAngle("Wind Angle", Range(0, 360)) = 35

        [Header(Surface Detail)]
        _GrainScale("Snow Grain Scale", Range(1, 100)) = 24
        _NormalStrength("Normal Strength", Range(0, 1)) = 0.12
        _DetailDistance("Detail Fade Distance", Range(5, 100)) = 30

        [Header(Crystalline Shimmer)]
        _SparkleColor("Sparkle Color", Color) = (0.85, 0.94, 1, 1)
        _SparkleScale("Sparkle Scale", Range(5, 150)) = 45
        _SparkleDensity("Sparkle Density", Range(0, 1)) = 0.15
        _SparkleStrength("Sparkle Strength", Range(0, 3)) = 0.8
        _SparkleSharpness("Sparkle Sharpness", Range(8, 256)) = 96

        [Header(Lighting)]
        _AmbientStrength("Ambient Strength", Range(0, 2)) = 1
        _DiffuseWrap("Diffuse Softness", Range(0, 1)) = 0.35

        [Header(Snow Tracks)]
        _SS_Compaction("Compressed Snow Darkening", Range(0, 0.6)) = 0.20
        _SS_Powder("Rim Brightening", Range(0, 0.6)) = 0.15
        _SS_Polish("Shimmer Reduction In Tracks", Range(0, 1)) = 0.68
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "SnowSpindrift.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor, _ShadeColor, _SparkleColor;
            float _MacroScale, _MacroStrength, _WindScale, _WindStrength, _WindAngle;
            float _GrainScale, _NormalStrength, _DetailDistance;
            float _SparkleScale, _SparkleDensity, _SparkleStrength, _SparkleSharpness;
            float _AmbientStrength, _DiffuseWrap;
            float _SS_Compaction, _SS_Powder, _SS_Polish;
        CBUFFER_END
        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        ENDHLSL

        Pass
        {
            Name "SnowForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #pragma target 4.5 DOTS_INSTANCING_ON
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            // Shared globals are deliberately outside Properties and UnityPerMaterial.
            TEXTURE2D(_SS_TrailField);
            SAMPLER(sampler_SS_TrailField);
            float4 _SS_TrailMap;       // corner XZ, reciprocal span, metres per texel
            float4 _SS_TrailProfile;   // depth, rim height, enabled, debug

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
            };

            float SnowHash(float2 p)
            {
                float3 q = frac(p.xyx * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float SnowNoise(float2 p)
            {
                float2 c = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(SnowHash(c), SnowHash(c + float2(1,0)), u.x),
                            lerp(SnowHash(c + float2(0,1)), SnowHash(c + 1.0), u.x), u.y);
            }

            float SnowLayers(float2 p)
            {
                return SnowNoise(p) * 0.65 + SnowNoise(p * 2.03) * 0.25 + SnowNoise(p * 4.07) * 0.10;
            }

            float2 ReadSnow(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_SS_TrailField, sampler_SS_TrailField, uv, 0).rg;
            }

            float TrailHeight(float2 uv)
            {
                return dot(ReadSnow(uv), float2(-_SS_TrailProfile.x, _SS_TrailProfile.y));
            }

            void SampleTrail(float2 ground, out float2 mask, out float2 slope)
            {
                mask = 0.0;
                slope = 0.0;
                float2 uv = (ground - _SS_TrailMap.xy) * _SS_TrailMap.z;
                float2 edge = min(uv, 1.0 - uv);
                float border = min(edge.x, edge.y);
                UNITY_BRANCH
                if (_SS_TrailProfile.z > 0.5 && border > 0.0)
                {
                    // Fade the outer 6 percent of the window before reaching the clamp border.
                    float visible = smoothstep(0.0, 0.06, border);
                    float texel = _SS_TrailMap.w * _SS_TrailMap.z;
                    float2 dx = float2(texel, 0.0);
                    float2 dz = float2(0.0, texel);
                    mask = ReadSnow(uv) * visible;
                    // Height differences in world metres give a consistent normal at any resolution.
                    slope = float2(TrailHeight(uv + dx) - TrailHeight(uv - dx),
                                   TrailHeight(uv + dz) - TrailHeight(uv - dz))
                          * (visible / max(2.0 * _SS_TrailMap.w, 1e-5));
                }
            }

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = pos.positionCS;
                output.positionWS = pos.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 position = input.positionWS;
                float2 ground = position.xz;
                float3 viewDirection = GetWorldSpaceNormalizeViewDir(position);
                float cameraDistance = distance(GetCameraPositionWS(), position);
                float detailFade = 1.0 - smoothstep(_DetailDistance * 0.35, _DetailDistance, cameraDistance);
                float macro = SnowLayers(ground * _MacroScale);
                float s, c;
                sincos(radians(_WindAngle), s, c);
                float2 windUV = float2(ground.x*c - ground.y*s, ground.x*s + ground.y*c);
                float wind = SnowLayers(windUV * float2(0.22, 2.2) * _WindScale);
                float variation = saturate(macro * _MacroStrength + wind * _WindStrength);
                float3 snowColor = lerp(_BaseColor.rgb, _ShadeColor.rgb, variation);

                float2 mask, slope;
                SampleTrail(ground, mask, slope);
                // Keep the cut readable under diffuse twilight, even facing away from the sun.
                snowColor *= 1.0 - mask.x * _SS_Compaction + mask.y * _SS_Powder;
                float2 grainUV = ground * _GrainScale;
                float footprint = max(length(ddx(grainUV)), length(ddy(grainUV)));
                float grainFade = detailFade * (1.0 - smoothstep(0.25, 0.85, footprint));
                float2 grain = float2(SnowNoise(grainUV), SnowNoise(grainUV + float2(13.7, 29.1))) - 0.5;
                float2 perturb = grain * _NormalStrength * grainFade * (1.0 - 0.55 * mask.x) - slope;
                float3 normal = normalize(normalize(input.normalWS) + float3(perturb.x, 0, perturb.y));

                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = ComputeScreenPos(TransformWorldToHClip(position));
                #else
                    float4 shadowCoord = TransformWorldToShadowCoord(position);
                #endif
                Light mainLight = GetMainLight(shadowCoord);
                float diffuse = saturate((dot(normal, mainLight.direction) + _DiffuseWrap) / (1.0 + _DiffuseWrap));
                float attenuation = mainLight.shadowAttenuation * mainLight.distanceAttenuation;
                float3 ambient = max(SampleSH(normal), 0.0) * _AmbientStrength;
                float3 finalColor = snowColor * (ambient + mainLight.color * diffuse * attenuation);

                float2 sparkleUV = ground * _SparkleScale;
                float2 cell = floor(sparkleUV);
                float crystalMask = step(1.0 - _SparkleDensity, SnowHash(cell));
                float2 tilt = float2(SnowHash(cell + float2(17.2, 4.1)), SnowHash(cell + float2(8.3, 23.7))) - 0.5;
                float3 crystalNormal = normalize(normal + float3(tilt.x * 1.4, 0, tilt.y * 1.4));
                float3 halfDirection = SafeNormalize(mainLight.direction + viewDirection);
                float sparkle = pow(saturate(dot(crystalNormal, halfDirection)), _SparkleSharpness);
                float sparkleFootprint = max(length(ddx(sparkleUV)), length(ddy(sparkleUV)));
                float crystalShape = 1.0 - smoothstep(0.12, 0.12 + max(0.03, sparkleFootprint), length(frac(sparkleUV) - 0.5));
                float sparkleFade = detailFade * (1.0 - smoothstep(0.2, 0.75, sparkleFootprint));
                sparkle *= crystalMask * crystalShape * sparkleFade * _SparkleStrength * attenuation;
                finalColor += sparkle * _SparkleColor.rgb * mainLight.color * (1.0 - mask.x * _SS_Polish);

                if (_SS_TrailProfile.w > 0.5)
                    return half4(float3(0.025, 0.04, 0.065) + mask.x * float3(0.05,0.57,0.95)
                        + mask.y * float3(0.95,0.53,0.12), 1.0);

                // Apply the turbulent layer of wind-driven surface snow.
                finalColor = ApplySnowSpindrift(finalColor, position);
                
                // Keep V.1.2A's corrected per-pixel radial fog at every camera heading.
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                    finalColor = MixFog(finalColor, ComputeFogFactorZ0ToFar(cameraDistance));
                #endif
                return half4(finalColor, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask 0
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #pragma target 4.5 DOTS_INSTANCING_ON
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            float4 DepthVert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return TransformObjectToHClip(input.positionOS.xyz);
            }
            half4 DepthFrag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
    FallBack Off
}
