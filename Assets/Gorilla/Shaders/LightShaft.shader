// Soft beams of low sun through the trees: additive, fading out up close and into the forest fog.
Shader "Gorilla/LightShaft"
{
    Properties
    {
        _MainTex ("Beam (alpha)", 2D) = "white" {}
        _Color ("Colour (alpha = strength)", Color) = (1, 0.78, 0.5, 0.07)
        _Fade ("Fade-in distance (m)", Float) = 6
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha One
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "ForestFog.cginc"

            sampler2D _MainTex;
            fixed4 _Color;
            float _Fade;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float fade : TEXCOORD1;
                float3 wp : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.fade = saturate((distance(o.wp, _WorldSpaceCameraPos) - 1.5) / _Fade);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                half3 fc;
                half f = ForestFogAmount(i.wp, fc);
                fixed a = tex2D(_MainTex, i.uv).a * _Color.a * i.fade * (1 - f * 0.85);
                return fixed4(_Color.rgb, a);
            }
            ENDCG
        }
    }
}
