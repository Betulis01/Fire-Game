// Screen-edge frost for FrostOverlayUI: a soft haze with fine ice grain, all from
// noise (no textures). _Amount 0..1 moves it in from the edges; the centre stays clear.
Shader "UI/FrostOverlay"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Amount ("Amount", Range(0, 1)) = 0
        _Strength ("Strength", Range(0, 1)) = 1
        _Aspect ("Aspect", Float) = 1.7778
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Cull Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float4 color : COLOR; float2 uv : TEXCOORD0; };

            float _Amount, _Strength, _Aspect;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;   // carries the HUD CanvasGroup's alpha
                o.uv = v.uv;
                return o;
            }

            float2 hash2(float2 p)
            {
                p = float2(dot(p, float2(127.1, 311.7)), dot(p, float2(269.5, 183.3)));
                return frac(sin(p) * 43758.5453);
            }

            float vnoise(float2 p)
            {
                float2 i = floor(p), u = frac(p);
                u = u * u * (3.0 - 2.0 * u);
                return lerp(lerp(hash2(i).x, hash2(i + float2(1, 0)).x, u.x),
                            lerp(hash2(i + float2(0, 1)).x, hash2(i + float2(1, 1)).x, u.x), u.y);
            }

            float fbm(float2 p)
            {
                float v = 0.0, a = 0.5;
                for (int i = 0; i < 5; i++) { v += a * vnoise(p); p = p * 2.03 + 7.1; a *= 0.5; }
                return v;
            }

            // a flat shade per Voronoi cell: faint ice facets
            float cells(float2 p)
            {
                float2 i = floor(p), u = frac(p);
                float best = 8.0, id = 0.0;
                for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++)
                {
                    float2 g = float2(x, y), o = hash2(i + g), r = g + o - u;
                    float l = dot(r, r);
                    if (l < best) { best = l; id = o.x; }
                }
                return id;
            }

            float4 frag(v2f IN) : SV_Target
            {
                float2 c = abs(IN.uv * 2.0 - 1.0);
                float2 q = IN.uv * float2(9.0 * _Aspect, 9.0);
                float edge = pow(pow(c.x, 3.2) + pow(c.y, 3.2), 1.0 / 3.2);
                float patchy = fbm(q * 0.55) - 0.5, fine = fbm(q * 2.6) - 0.5;
                float d = edge + patchy * 0.34 + fine * 0.13 - lerp(1.14, 0.68, pow(saturate(_Amount), 0.8));
                float body = smoothstep(0.0, 0.48, d);
                float grain = fbm(q * 5.0);
                float facet = cells(q * 4.5 + float2(fine * 2.5, patchy * 5.0));

                float a = pow(body, 0.85) * (0.86 + 0.18 * (grain - 0.5) + 0.1 * (facet - 0.5));
                a += smoothstep(-0.09, 0.05, d) * (1.0 - body) * smoothstep(0.45, 0.8, grain) * 0.22;
                a = saturate(a) * 0.9 * smoothstep(0.0, 0.12, _Amount);

                float3 col = lerp(float3(0.63, 0.76, 0.87), float3(0.95, 0.98, 1.0),
                                  saturate(body * 0.85 + (grain - 0.5) * 0.35 + (facet - 0.5) * 0.22));
                col += step(0.985, hash2(floor(IN.uv * float2(360.0 * _Aspect, 360.0))).x) * body * 0.12;
                col = min(col, 1.0);

                #ifndef UNITY_COLORSPACE_GAMMA
                // linear projects blend light colours heavier over a dark scene than the mock-up did
                col = GammaToLinearSpace(col);
                a = pow(a, 1.5);
                #endif

                a *= _Strength * IN.color.a;
                return float4(col * a, a);
            }
            ENDCG
        }
    }
}
