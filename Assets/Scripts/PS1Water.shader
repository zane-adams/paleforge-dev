// PS1-style water for URP (used by ShallowWater).
//  - Two low-res, point-filtered ripple layers sliding over each other, in a few flat colour bands.
//  - Vertex snapping and affine texture warp, matching PS1/Lit, so it wobbles and swims like the rest of the world.
//  - Gentle vertex waves and Gouraud shimmer (brighter on the crests), and the odd hard white sparkle.
//  - See-through, lit by the main light, ambient and lamps, with fog.
// The ripples are mapped in world space, so the mesh's UVs don't matter.
Shader "PS1/Water"
{
    Properties
    {
        _MainTex ("Ripple Texture", 2D) = "white" {}
        _DeepColor ("Deep Colour (alpha = murkiness)", Color) = (0.08, 0.11, 0.08, 0.8)
        _LightColor ("Ripple Colour", Color) = (0.3, 0.37, 0.28, 0.85)
        _SparkleColor ("Sparkle Colour", Color) = (0.85, 0.9, 0.8, 1)
        _SparkleThreshold ("Sparkle Threshold", Range(0, 1)) = 0.86
        _TileSize ("Ripple Size (metres)", Float) = 2
        _Scroll1 ("Scroll A", Vector) = (0.04, 0.02, 0, 0)
        _Scroll2 ("Scroll B", Vector) = (-0.03, 0.035, 0, 0)
        _Steps ("Colour Bands", Float) = 5
        _WaveHeight ("Vertex Wave Height", Float) = 0.015
        _WaveSpeed ("Vertex Wave Speed", Float) = 1.2
        _Shimmer ("Vertex Shimmer", Range(0, 1)) = 0.3

        [Header(PS1)]
        _SnapResolution ("Vertex Snap Grid (lines, 0 = off)", Float) = 240
        _AffineAmount ("Affine Texture Warp", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _FORWARD_PLUS _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _DeepColor;
                half4 _LightColor;
                half4 _SparkleColor;
                half _SparkleThreshold;
                float _TileSize;
                float4 _Scroll1;
                float4 _Scroll2;
                half _Steps;
                float _WaveHeight;
                float _WaveSpeed;
                half _Shimmer;
                float _SnapResolution;
                half _AffineAmount;
            CBUFFER_END

            float4 SnapVertex(float4 positionCS)
            {
                if (_SnapResolution <= 0.0 || positionCS.w <= 0.0) return positionCS;
                float2 grid = float2(_SnapResolution * (_ScreenParams.x / _ScreenParams.y), _SnapResolution) * 0.5;
                positionCS.xy /= positionCS.w;
                positionCS.xy = floor(positionCS.xy * grid + 0.5) / grid;
                positionCS.xy *= positionCS.w;
                return positionCS;
            }

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 uvAB : TEXCOORD0;
                float3 affineA : TEXCOORD1;   // uv * w and w: dividing later undoes perspective correction
                float3 affineB : TEXCOORD2;
                float3 positionWS : TEXCOORD3;
                half3 light : TEXCOORD4;      // lit per vertex (Gouraud)
                half shimmer : TEXCOORD5;
                half fogFactor : TEXCOORD6;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float3 ws = TransformObjectToWorld(v.positionOS.xyz);
                float t = _Time.y * _WaveSpeed;
                float w = sin(ws.x * 1.7 + t) * cos(ws.z * 1.3 + t * 0.8);
                ws.y += w * _WaveHeight;

                o.positionCS = SnapVertex(TransformWorldToHClip(ws));
                o.positionWS = ws;

                float2 baseUV = ws.xz / max(_TileSize, 0.01);
                float2 uvA = baseUV + _Scroll1.xy * _Time.y;
                float2 uvB = baseUV * 0.73 + float2(0.37, 0.11) + _Scroll2.xy * _Time.y;
                o.uvAB = float4(uvA, uvB);
                float q = o.positionCS.w;
                o.affineA = float3(uvA * q, q);
                o.affineB = float3(uvB * q, q);

                half3 n = half3(0, 1, 0);
                Light main = GetMainLight();
                o.light = SampleSH(n) + main.color * main.distanceAttenuation * saturate(dot(n, main.direction));
                o.shimmer = 1.0 + w * _Shimmer;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uvA = lerp(i.uvAB.xy, i.affineA.xy / i.affineA.z, _AffineAmount);
                float2 uvB = lerp(i.uvAB.zw, i.affineB.xy / i.affineB.z, _AffineAmount);
                half a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvA).r;
                half b = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvB).r;

                half steps = max(_Steps, 2.0);
                half v = saturate((a + b) * 0.5 * i.shimmer);
                v = floor(v * (steps - 0.001)) / (steps - 1.0);   // flat colour bands, no smooth gradients
                half4 col = lerp(_DeepColor, _LightColor, v);

                half3 light = i.light;
                // lamps and muzzle flashes light the water too
                #if defined(_ADDITIONAL_LIGHTS) || defined(_ADDITIONAL_LIGHTS_VERTEX)
                    half3 n = half3(0, 1, 0);
                    InputData inputData = (InputData)0;
                    inputData.positionWS = i.positionWS;
                    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                    uint pixelLightCount = GetAdditionalLightsCount();
                    LIGHT_LOOP_BEGIN(pixelLightCount)
                        Light add = GetAdditionalLight(lightIndex, i.positionWS, half4(1, 1, 1, 1));
                        light += add.color * add.distanceAttenuation * saturate(dot(n, add.direction) * 0.5 + 0.5);
                    LIGHT_LOOP_END
                #endif

                col.rgb *= light;

                // hard little sparkles where both ripple layers peak
                half spark = step(_SparkleThreshold, (a + b) * 0.5 * i.shimmer);
                col.rgb = lerp(col.rgb, _SparkleColor.rgb * max(light, 0.35), spark * _SparkleColor.a);
                col.a = lerp(col.a, 1.0, spark * 0.5);

                col.rgb = MixFog(col.rgb, i.fogFactor);
                return col;
            }
            ENDHLSL
        }
    }

    FallBack Off
}
