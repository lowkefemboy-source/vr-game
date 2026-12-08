// Fir sprays, leaves, ferns and grass: alpha-cut cards seen from both sides, swaying in the wind.
// Vertex colour: R = how much it sways (0 at the branch, 1 at the tip), G = colour variation, B = darkening inside.
// The low sun (ForestAtmosphere) glows through the leaves when you look toward it and catches the outer sprays
// on the sunny side of each tree; the forest fog colours them by distance.
Shader "Gorilla/Foliage"
{
    Properties
    {
        _MainTex ("Albedo (alpha = shape)", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _TintVar ("Colour variation", Color) = (0.82, 0.95, 0.68, 1)
        _Cutoff ("Alpha cutoff", Range(0, 1)) = 0.45
        _Wind ("Wind strength", Float) = 0.1
        _Transl ("Glow with the sun behind", Range(0, 2)) = 0.8
        _SunWrap ("Sun on the sunny side", Range(0, 1)) = 0.35
    }
    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" "IgnoreProjector" = "True" }
        Cull Off

        CGPROGRAM
        #pragma surface surf Lambert alphatest:_Cutoff vertex:vert addshadow finalcolor:fogcolor nofog
        #pragma multi_compile_instancing
        #pragma target 3.0
        #include "ForestFog.cginc"

        sampler2D _MainTex;
        fixed4 _Color, _TintVar;
        float _Wind;
        half _Transl, _SunWrap;

        struct Input
        {
            float2 uv_MainTex;
            float4 color : COLOR;
            float3 worldPos;
            float3 viewDir;                          // tells front from back (VFACE with worldPos won't compile for the Quest)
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
            fixed3 alb = c.rgb * _Color.rgb * tint * IN.color.b;
            o.Albedo = alb;
            o.Alpha = c.a;
            o.Normal = IN.viewDir.z >= 0 ? float3(0, 0, 1) : float3(0, 0, -1);
            // the low sun: shining through the leaves toward you, and on the outer sprays of the sunny side up high
            float3 root = mul(unity_ObjectToWorld, float4(0, 0, 0, 1)).xyz;
            float3 v = normalize(IN.worldPos - _WorldSpaceCameraPos);
            half through = pow(saturate(dot(v, _ForestSunDir.xyz)), 5) * _Transl;
            float2 out2 = IN.worldPos.xz - root.xz;
            half side = saturate(dot(out2 / max(length(out2), 0.01), normalize(_ForestSunDir.xz + 1e-4)) * 0.6 + 0.4);
            half high = saturate((IN.worldPos.y - root.y) / 18);
            half tip = saturate((IN.color.b - 0.55) * 2.2);
            o.Emission = alb * _ForestFogSun.rgb * (through * (0.35 + 0.65 * tip) + _SunWrap * tip * side * side * (0.3 + 0.7 * high))
                         * step(0.5, _ForestFogShade.a);
        }

        void fogcolor(Input IN, SurfaceOutput o, inout fixed4 color)
        {
            ForestFogApply(IN.worldPos, color);
        }
        ENDCG
    }
    FallBack "Legacy Shaders/Transparent/Cutout/VertexLit"
}
