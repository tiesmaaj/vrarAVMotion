// Unlit, constant-luminance dot/quad shader for the RDK, fixation cross and photodiode patch.
// Final colour = _Color x vertex colour (per-dot colours for mixed polarity).
// _Round = 1: antialiased disc inscribed in the quad. _Round = 0: solid quad (fixation arms).
// Supports single-pass instanced stereo (Quest) in the Built-in Render Pipeline.
Shader "AVMotion/Dot"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Round ("Round (1) or square (0)", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off
        ZTest Always
        Cull Off
        Lighting Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Round;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv * 2.0 - 1.0;
                o.color = v.color;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 c = _Color * i.color;   // per-vertex colour (white if the mesh has none)
                if (_Round > 0.5)
                {
                    float r = length(i.uv);
                    float aa = max(fwidth(r), 1e-4);
                    c.a *= 1.0 - smoothstep(1.0 - aa, 1.0, r);
                }
                return c;
            }
            ENDCG
        }
    }
}
