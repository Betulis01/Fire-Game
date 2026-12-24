// Snow ground: URP lighting plus SnowField's trail texture and melt patches.
// Shading only (no vertices move). Everything is looked up by world XZ, so it works on the
// flat tiles and on a 3D terrain alike.
Shader "FireGame/Snow"
{
    Properties
    {
        _BaseColor ("Snow colour", Color) = (0.84, 0.88, 0.95, 1)
        _Smoothness ("Smoothness", Range(0, 1)) = 0.15
        _PressedTint ("Pressed snow tint", Color) = (0.70, 0.78, 0.93, 1)
        _MeltColor ("Melted ground", Color) = (0.17, 0.14, 0.11, 1)
        _Depth ("Apparent print depth (m)", Range(0, 0.2)) = 0.07
        _Rim ("Raised rim", Range(0, 1)) = 0.3
        _Sparkle ("Sparkle", Range(0, 3)) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _PressedTint;
            half4 _MeltColor;
            half _Smoothness;
            float _Depth;
            float _Rim;
            half _Sparkle;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #define MAX_MELT 8

            TEXTURE2D(_SnowTrailTex);
            SAMPLER(sampler_SnowTrailTex);
            float4 _SnowWindow;            // centre x, centre z, size, one texel in uv
            float4 _SnowMelt[MAX_MELT];    // x, z, radius
            int _SnowMeltCount;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            float SnowHash(float2 p)
            {
                float3 q = frac(float3(p.xyx) * 0.1031);
                q += dot(q, q.yzx + 33.33);
                return frac((q.x + q.y) * q.z);
            }

            float SnowNoise(float2 p)
            {
                float2 i = floor(p), u = frac(p);
                u = u * u * (3.0 - 2.0 * u);
                return lerp(lerp(SnowHash(i), SnowHash(i + float2(1, 0)), u.x),
                            lerp(SnowHash(i + float2(0, 1)), SnowHash(i + float2(1, 1)), u.x), u.y);
            }

            float Pressed(float2 uv)
            {
                return SAMPLE_TEXTURE2D_LOD(_SnowTrailTex, sampler_SnowTrailTex, uv, 0).r;
            }

            // surface height for a pressed amount: a dip, with a small lip pushed up at its edge
            float Profile(float p)
            {
                return _Rim * saturate(1.0 - abs(p - 0.15) / 0.15) - smoothstep(0.2, 0.8, p);
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 world = i.positionWS.xz;
                float3 normal = normalize(i.normalWS);
                float ragged = SnowNoise(world * 14.0) - 0.5;

                // trails
                float pressed = 0;
                if (_SnowWindow.z > 0)
                {
                    float2 off = abs(world - _SnowWindow.xy) / (_SnowWindow.z * 0.5);
                    float fade = 1.0 - smoothstep(0.85, 0.97, max(off.x, off.y));
                    if (fade > 0)
                    {
                        float2 uv = (world + ragged * 0.035) / _SnowWindow.z;
                        float e = _SnowWindow.w * 1.5;
                        float l = Pressed(uv - float2(e, 0)), r = Pressed(uv + float2(e, 0));
                        float d = Pressed(uv - float2(0, e)), u = Pressed(uv + float2(0, e));
                        pressed = Pressed(uv) * fade;

                        float2 slope = float2(Profile(r) - Profile(l), Profile(u) - Profile(d))
                                       * (_Depth * fade / (2.0 * e * _SnowWindow.z));
                        normal = normalize(normal + float3(-slope.x, 0, -slope.y));
                    }
                }

                // melt around fires, with a ragged edge
                float melt = 0;
                float wobble = (SnowNoise(world * 2.3) - 0.5) * 0.45 + ragged * 0.12;
                for (int k = 0; k < _SnowMeltCount; k++)
                {
                    float radius = _SnowMelt[k].z;
                    float dist = distance(world, _SnowMelt[k].xy) + wobble * min(radius, 1.0);
                    melt = max(melt, 1.0 - smoothstep(radius * 0.7, radius, dist));
                }
                pressed *= 1.0 - melt;

                half3 albedo = _BaseColor.rgb * lerp(half3(1, 1, 1), _PressedTint.rgb, smoothstep(0.15, 0.85, pressed));
                // slush ring, then bare ground
                albedo = lerp(albedo, albedo * half3(0.62, 0.66, 0.72), smoothstep(0.0, 0.5, melt));
                albedo = lerp(albedo, _MeltColor.rgb * (0.85 + 0.3 * SnowNoise(world * 9.0)), smoothstep(0.45, 1.0, melt));

                InputData input = (InputData)0;
                input.positionWS = i.positionWS;
                input.positionCS = i.positionCS;
                input.normalWS = normal;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
                input.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                input.bakedGI = SampleSH(normal);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo;
                surface.smoothness = _Smoothness;
                surface.occlusion = 1.0 - 0.25 * smoothstep(0.3, 1.0, pressed);
                surface.alpha = 1;

                half4 color = UniversalFragmentPBR(input, surface);

                // glints on untouched snow: tiny world cells that wink as the view shifts
                float2 cell = floor(world * 45.0);
                float view = dot(input.viewDirectionWS.xz, float2(9.0, 13.0));
                float glint = step(0.985, SnowHash(cell)) * step(0.8, frac(SnowHash(cell + 17.0) + view));
                color.rgb += color.rgb * glint * _Sparkle * (1.0 - melt) * (1.0 - saturate(pressed * 3.0));

                color.rgb = MixFog(color.rgb, InitializeInputDataFog(float4(i.positionWS, 1), i.fogFactor));
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };

            float4 vert(Attributes v) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(v);
                return TransformObjectToHClip(v.positionOS.xyz);
            }

            half frag(float4 positionCS : SV_POSITION) : SV_Target { return positionCS.z; }
            ENDHLSL
        }
    }
}
