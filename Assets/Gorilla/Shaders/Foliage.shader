// Fir sprays, leaves, ferns and grass: alpha-cut cards seen from both sides, swaying in the wind.
// Vertex colour: R = how much it sways (0 at the branch, 1 at the tip), G = colour variation, B = darkening inside.
Shader "Gorilla/Foliage"
{
    Properties
    {
        _MainTex ("Albedo (alpha = shape)", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _TintVar ("Colour variation", Color) = (0.82, 0.95, 0.68, 1)
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.45
        _Wind ("Wind strength", Float) = 0.1
    }
    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" "IgnoreProjector" = "True" }
        Cull Off

        CGPROGRAM
        #pragma surface surf Lambert alphatest:_Cutoff vertex:vert addshadow
        #pragma multi_compile_instancing
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color, _TintVar;
        float _Wind;

        struct Input
        {
            float2 uv_MainTex;
            float4 color : COLOR;
            float facing : VFACE;
        };

        void vert(inout appdata_full v)
        {
            float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
            float w = v.color.r * _Wind;
            float t = _Time.y;
            float3 sway = float3(sin(t * 1.3 + wp.x * 0.15 + wp.z * 0.1), 0, sin(t * 1.05 + wp.z * 0.13 + wp.x * 0.05)) * w
                        + float3(sin(t * 4.7 + wp.y * 3.0 + wp.x), 0.6 * sin(t * 5.3 + wp.z * 2.0), sin(t * 4.1 + wp.x * 2.0)) * w * 0.22;
            v.vertex.xyz += mul((float3x3)unity_WorldToObject, sway);
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex);
            fixed3 tint = lerp(fixed3(1, 1, 1), _TintVar.rgb, IN.color.g);
            o.Albedo = c.rgb * _Color.rgb * tint * IN.color.b;
            o.Alpha = c.a;
            o.Normal = IN.facing > 0 ? float3(0, 0, 1) : float3(0, 0, -1);
        }
        ENDCG
    }
    FallBack "Legacy Shaders/Transparent/Cutout/VertexLit"
}
