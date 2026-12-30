
Shader "Snowstorm/SnowGround"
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
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "SnowForward"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            Cull Back

            HLSLPROGRAM

            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _ShadeColor;
                float4 _SparkleColor;

                float _MacroScale;
                float _MacroStrength;

                float _WindScale;
                float _WindStrength;
                float _WindAngle;

                float _GrainScale;
                float _NormalStrength;
                float _DetailDistance;

                float _SparkleScale;
                float _SparkleDensity;
                float _SparkleStrength;
                float _SparkleSharpness;

                float _AmbientStrength;
                float _DiffuseWrap;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            // Generate a repeatable random value from a position.
            float Hash(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            // Blend neighboring random values into smooth noise.
            float Noise(float2 p)
            {
                float2 cell = floor(p);
                float2 f = frac(p);

                float2 u = f * f * (3.0 - 2.0 * f);

                float a = Hash(cell);
                float b = Hash(cell + float2(1, 0));
                float c = Hash(cell + float2(0, 1));
                float d = Hash(cell + float2(1, 1));

                return lerp(
                    lerp(a, b, u.x),
                    lerp(c, d, u.x),
                    u.y
                );
            }

            // Combine different noise scales for natural variation.
            float LayeredNoise(float2 p)
            {
                return Noise(p) * 0.65
                     + Noise(p * 2.03) * 0.25
                     + Noise(p * 4.07) * 0.10;
            }

            float2 Rotate(float2 p, float angle)
            {
                float s = sin(angle);
                float c = cos(angle);

                return float2(
                    p.x * c - p.y * s,
                    p.x * s + p.y * c
                );
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;

                VertexPositionInputs positions =
                    GetVertexPositionInputs(input.positionOS.xyz);

                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;

                output.normalWS =
                    TransformObjectToWorldNormal(input.normalOS);

                output.fogFactor =
                    ComputeFogFactor(positions.positionCS.z);

                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 position = input.positionWS;
                float2 ground = position.xz;

                float3 viewDirection =
                    GetWorldSpaceNormalizeViewDir(position);

                float cameraDistance =
                    distance(GetCameraPositionWS(), position);

                // If the player looks far away, gradually remove
                // fine surface details to reduce visual flickering.
                float detailFade = 1.0 - smoothstep(
                    _DetailDistance * 0.35,
                    _DetailDistance,
                    cameraDistance
                );

                // Broad variations across the snowfield.
                float macro = LayeredNoise(
                    ground * _MacroScale
                );

                // Stretch the noise along the wind direction.
                float2 windUV = Rotate(
                    ground,
                    radians(_WindAngle)
                );

                windUV *= float2(0.22, 2.2) * _WindScale;

                float wind = LayeredNoise(windUV);

                float variation = saturate(
                    macro * _MacroStrength
                    + wind * _WindStrength
                );

                float3 snowColor = lerp(
                    _BaseColor.rgb,
                    _ShadeColor.rgb,
                    variation
                );

                // Give the snow subtle surface grain without
                // modifying the actual ground geometry.
                float2 grainUV = ground * _GrainScale;

                float grainFootprint = max(
                    length(ddx(grainUV)),
                    length(ddy(grainUV))
                );

                float grainFade = detailFade *
                    (1.0 - smoothstep(0.25, 0.85, grainFootprint));

                float grainX = Noise(grainUV) - 0.5;

                float grainZ = Noise(
                    grainUV + float2(13.7, 29.1)
                ) - 0.5;

                float3 normal = normalize(input.normalWS);

                normal = normalize(
                    normal + float3(grainX, 0, grainZ)
                    * _NormalStrength * grainFade
                );

                // Sample the main directional light and shadows.
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 shadowCoord = ComputeScreenPos(
                        TransformWorldToHClip(position)
                    );
                #else
                    float4 shadowCoord =
                        TransformWorldToShadowCoord(position);
                #endif

                Light mainLight = GetMainLight(shadowCoord);

                float diffuse = saturate(
                    (dot(normal, mainLight.direction)
                    + _DiffuseWrap)
                    / (1.0 + _DiffuseWrap)
                );

                float attenuation =
                    mainLight.shadowAttenuation
                    * mainLight.distanceAttenuation;

                float3 ambient =
                    max(SampleSH(normal), 0.0)
                    * _AmbientStrength;

                float3 lighting =
                    ambient
                    + mainLight.color * diffuse * attenuation;

                float3 finalColor = snowColor * lighting;

                // Each crystal has a stable world-space position
                // and a slightly different reflective orientation.
                float2 sparkleUV = ground * _SparkleScale;
                float2 sparkleCell = floor(sparkleUV);

                float randomValue = Hash(sparkleCell);

                float crystalMask = step(
                    1.0 - _SparkleDensity,
                    randomValue
                );

                float2 crystalOffset = float2(
                    Hash(sparkleCell + float2(17.2, 4.1)),
                    Hash(sparkleCell + float2(8.3, 23.7))
                ) - 0.5;

                float3 crystalNormal = normalize(
                    normal + float3(
                        crystalOffset.x * 1.4,
                        0,
                        crystalOffset.y * 1.4
                    )
                );

                float3 halfDirection = SafeNormalize(
                    mainLight.direction + viewDirection
                );

                // If a crystal faces the correct angle,
                // it briefly catches the light.
                float sparkle = pow(
                    saturate(dot(crystalNormal, halfDirection)),
                    _SparkleSharpness
                );

                // Keep crystals small within their world-space cells.
                float crystalRadius =
                    length(frac(sparkleUV) - 0.5);

                float sparkleFootprint = max(
                    length(ddx(sparkleUV)),
                    length(ddy(sparkleUV))
                );

                float crystalShape = 1.0 - smoothstep(
                    0.12,
                    0.12 + max(0.03, sparkleFootprint),
                    crystalRadius
                );

                float sparkleFade = detailFade *
                    (1.0 - smoothstep(
                        0.2, 0.75, sparkleFootprint
                    ));

                sparkle *= crystalMask
                         * crystalShape
                         * sparkleFade
                         * _SparkleStrength
                         * attenuation;

                finalColor +=
                    sparkle * _SparkleColor.rgb * mainLight.color;

                // Calculate fog using actual world-space distance
                // instead of interpolated camera-space depth.
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)

                    float radialFog = ComputeFogFactorZ0ToFar(
                    cameraDistance
                    );
                finalColor = MixFog(finalColor, radialFog);

                #endif

                return half4(finalColor, 1.0);
            }

            ENDHLSL
        }
    }

    FallBack Off
}
