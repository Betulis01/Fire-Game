// The soft warm halo around a flame (additive, faces the camera).
Shader "FireGame/FlameGlow"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 0.68, 0.38, 1)
        _Strength ("Strength", Range(0, 1)) = 0.16
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Strength;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half a = pow(saturate(1 - length(i.uv)), 2.4) * _Strength;
                return half4(_Color.rgb * a, 0);
            }
            ENDHLSL
        }
    }
}
