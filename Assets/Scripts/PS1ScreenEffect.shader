// Full-screen PS1 look for URP: low resolution pixels, reduced colour depth and ordered (Bayer) dithering.
// Use it as the Pass Material of a "Full Screen Pass Renderer Feature" on your URP Renderer.
Shader "PS1/Screen Effect"
{
    Properties
    {
        _Resolution ("Vertical Resolution (0 = off)", Float) = 240
        _ColorDepth ("Colour Levels Per Channel", Range(2, 256)) = 32
        _DitherStrength ("Dither Strength", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off
        ZTest Always
        Cull Off
        Blend Off

        Pass
        {
            Name "PS1 Screen"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float _Resolution;
            float _ColorDepth;
            float _DitherStrength;

            static const float Bayer[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                // chunky pixels
                float2 res = _Resolution > 0.0
                    ? float2(_Resolution * (_ScreenParams.x / _ScreenParams.y), _Resolution)
                    : _ScreenParams.xy;
                float2 pixel = floor(input.texcoord * res);
                float2 uv = (pixel + 0.5) / res;

                half3 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv).rgb;

                // quantise in gamma space so darks band like the real thing, not into black
                #if !defined(UNITY_COLORSPACE_GAMMA)
                    col = LinearToSRGB(col);
                #endif

                int2 p = int2(pixel) & 3;
                float d = (Bayer[p.y * 4 + p.x] + 0.5) / 16.0 - 0.5;
                float levels = max(_ColorDepth - 1.0, 1.0);
                col = saturate(floor(saturate(col) * levels + 0.5 + d * _DitherStrength) / levels);

                #if !defined(UNITY_COLORSPACE_GAMMA)
                    col = SRGBToLinear(col);
                #endif
                return half4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
