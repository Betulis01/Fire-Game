// Per-model black outline (inverted hull), drawn by the outline copies ModelOutline makes of
// each model renderer. Front faces are culled, so only the back of the hull shows, pushed out
// past the model's silhouette by a fixed number of screen pixels. The push follows the
// smoothed normal that the model import baked into the tangents (ModelImportRules), so hard
// edges don't split the line open; a mesh without one falls back to its own normals.
Shader "FireGame/ModelOutline"
{
    Properties
    {
        _OutlineColor ("Color", Color) = (0, 0, 0, 1)
        _OutlineWidth ("Width (screen px)", Float) = 2
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;   // xyz: the smoothed normal
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                float3 n = input.tangentOS.xyz;
                if (dot(n, n) < 1e-6) n = input.normalOS;

                float4 cs = TransformObjectToHClip(input.positionOS.xyz);
                float2 dir = mul((float3x3)UNITY_MATRIX_VP, TransformObjectToWorldNormal(n)).xy;
                float len = length(dir);
                // a fixed pixel width at any distance: the push is in clip space, scaled by w
                if (len > 1e-5) cs.xy += dir / len * (_OutlineWidth * 2.0 / _ScreenParams.xy) * cs.w;

                output.positionCS = cs;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return _OutlineColor;
            }
            ENDHLSL
        }
    }
}
