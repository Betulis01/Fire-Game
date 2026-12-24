// Draws into SnowField's trail texture. Vertex positions are already in texture space (0..1).
Shader "Hidden/FireGame/SnowStamp"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always

        CGINCLUDE
        #include "UnityCG.cginc"

        struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
        struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float value : TEXCOORD1; };

        v2f vert(appdata v)
        {
            v2f o;
            float2 p = v.vertex.xy * 2.0 - 1.0;
            #if UNITY_UV_STARTS_AT_TOP
            p.y = -p.y;
            #endif
            o.pos = float4(p, 0.5, 1.0);
            o.uv = v.uv;
            o.value = v.color.r;
            return o;
        }
        ENDCG

        // 0: stamp. Max, so walking over a print never digs deeper than the print.
        Pass
        {
            BlendOp Max
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target
            {
                return i.value * (1.0 - smoothstep(0.55, 1.0, length(i.uv)));
            }
            ENDCG
        }

        // 1: clear a strip that scrolled into the window
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target { return 0; }
            ENDCG
        }

        // 2: refill: subtract one level
        Pass
        {
            BlendOp RevSub
            Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 frag(v2f i) : SV_Target { return i.value; }
            ENDCG
        }
    }
}
