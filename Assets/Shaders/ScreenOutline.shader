// Full-screen black outline: compares depth and surface normals between pixels around each
// pixel (a Roberts cross) and paints the line colour where they jump. Run by OutlineFeature
// after the scene is drawn. The depth test is relative to distance, so a line stays about as
// sensitive far away as near.
Shader "Hidden/FireGame/ScreenOutline"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        Pass
        {
            Name "Outline"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blitter.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"

            float4 _OutlineColor;
            // x: thickness in pixels, y: relative depth threshold, z: normal threshold, w: line strength
            float4 _OutlineParams;

            float EyeDepth(float2 uv)
            {
                return LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);

                float2 o = _OutlineParams.x * _BlitTexture_TexelSize.xy;
                float2 uv0 = uv + float2(-o.x, -o.y);
                float2 uv1 = uv + float2( o.x,  o.y);
                float2 uv2 = uv + float2(-o.x,  o.y);
                float2 uv3 = uv + float2( o.x, -o.y);

                // depth jump, relative to the centre's distance
                float center = EyeDepth(uv);
                float d0 = EyeDepth(uv0), d1 = EyeDepth(uv1), d2 = EyeDepth(uv2), d3 = EyeDepth(uv3);
                float depthEdge = sqrt((d1 - d0) * (d1 - d0) + (d3 - d2) * (d3 - d2)) / max(center, 0.001);

                // normal jump
                float3 n0 = SampleSceneNormals(uv0), n1 = SampleSceneNormals(uv1);
                float3 n2 = SampleSceneNormals(uv2), n3 = SampleSceneNormals(uv3);
                float3 a = n1 - n0, b = n3 - n2;
                float normalEdge = sqrt(dot(a, a) + dot(b, b));

                float edge = max(step(_OutlineParams.y, depthEdge), step(_OutlineParams.z, normalEdge));
                return lerp(color, half4(_OutlineColor.rgb, 1), edge * _OutlineParams.w);
            }
            ENDHLSL
        }
    }
}
