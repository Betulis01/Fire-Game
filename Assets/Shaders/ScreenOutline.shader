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
            float _OutlineDebug;   // 0 off, 1 depth, 2 normals, 3 edge mask only

            float EyeDepth(float2 uv)
            {
                // clamped to the far plane so the sky (depth 0 with reversed Z) stays finite
                return min(LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams), _ProjectionParams.z);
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
                if (!(edge >= 0.0)) edge = 0.0;   // NaN guard

                // debug views, to see which input is wrong
                if (_OutlineDebug > 2.5) return half4(edge, edge, edge, 1);
                if (_OutlineDebug > 1.5) return half4(SampleSceneNormals(uv) * 0.5 + 0.5, 1);
                if (_OutlineDebug > 0.5) { float v = saturate(center / 50.0); return half4(v, v, v, 1); }

                return lerp(color, half4(_OutlineColor.rgb, 1), edge * _OutlineParams.w);
            }
            ENDHLSL
        }
    }
}
