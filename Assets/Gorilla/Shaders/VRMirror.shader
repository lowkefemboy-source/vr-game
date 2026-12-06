// Shows the per-eye reflection textures rendered by VRMirror.cs (single-pass instanced / multiview ready).
Shader "Gorilla/VRMirror"
{
    Properties
    {
        _LeftEyeTex ("Left Eye", 2D) = "black" {}
        _RightEyeTex ("Right Eye", 2D) = "black" {}
        _Tint ("Tint", Color) = (0.93, 0.96, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            sampler2D _LeftEyeTex;
            sampler2D _RightEyeTex;
            fixed4 _Tint;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 screen : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.screen = ComputeNonStereoScreenPos(o.pos);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 uv = i.screen.xy / i.screen.w;
                fixed4 c = unity_StereoEyeIndex == 0 ? tex2D(_LeftEyeTex, uv) : tex2D(_RightEyeTex, uv);
                return fixed4(c.rgb * _Tint.rgb, 1);
            }
            ENDCG
        }
    }
}
