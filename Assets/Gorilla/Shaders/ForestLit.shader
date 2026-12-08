// Bark, rock, dead wood, planks and the rest of the Big Forest: standard lighting with a normal map, moss growing
// over whatever faces up (rocks, logs, branches, roots), and the forest fog.
Shader "Gorilla/ForestLit"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Bumpiness", Float) = 1
        _Glossiness ("Smoothness", Range(0, 1)) = 0.1
        _Metallic ("Metallic", Range(0, 1)) = 0
        _EmissionColor ("Glow", Color) = (0, 0, 0, 1)
        _MossTex ("Moss", 2D) = "white" {}
        _Moss ("Moss on top", Range(0, 1)) = 0
        _MossTile ("Moss tile size (m)", Float) = 1.3
        _MossTint ("Moss colour", Color) = (0.8, 0.85, 0.74, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard finalcolor:fogcolor nofog
        #pragma multi_compile_instancing
        #pragma target 3.0
        #include "ForestFog.cginc"

        sampler2D _MainTex, _BumpMap, _MossTex;
        fixed4 _Color, _EmissionColor, _MossTint;
        half _BumpScale, _Glossiness, _Metallic, _Moss, _MossTile;

        struct Input
        {
            float2 uv_MainTex;
            float3 worldPos;
            float3 worldNormal;
            INTERNAL_DATA
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            float3 wn = WorldNormalVector(IN, o.Normal);
            fixed3 moss = tex2D(_MossTex, IN.worldPos.xz / _MossTile).rgb * _MossTint.rgb;
            half m = saturate((wn.y - 0.5 + (moss.g - 0.35) * 0.7) * 5) * _Moss;
            o.Albedo = lerp(c.rgb, moss, m);
            o.Smoothness = lerp(_Glossiness, 0.04, m);
            o.Metallic = _Metallic * (1 - m);
            o.Emission = _EmissionColor.rgb;
        }

        void fogcolor(Input IN, SurfaceOutputStandard o, inout fixed4 color)
        {
            ForestFogApply(IN.worldPos, color);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
