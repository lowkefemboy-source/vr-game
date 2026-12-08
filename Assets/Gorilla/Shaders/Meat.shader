// Raw, wet meat: torn cut faces, organs, tissue strings, guts.
// Albedo alpha = how wet (smooth) each spot is. On a cut face the mesh's vertex colour says where the skin
// edge is (R: 0 at the cut skin edge, 1 inside) and where it is deep in a fold (G: 0 deep, 1 open); meshes
// without vertex colours read white, so they get neither.
Shader "Gorilla/Meat"
{
    Properties
    {
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo (A = wetness)", 2D) = "white" {}
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Bumpiness", Float) = 1
        _Wet ("Wetness", Range(0, 1)) = 0.9
        _SkinColor ("Cut skin edge", Color) = (0.2, 0.13, 0.11, 1)
        _FatColor ("Fat under the skin", Color) = (0.9, 0.75, 0.42, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex, _BumpMap;
        fixed4 _Color, _SkinColor, _FatColor;
        half _BumpScale, _Wet;

        struct Input
        {
            float2 uv_MainTex;
            float4 color : COLOR;
        };

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex);
            half edge = 1 - IN.color.r;                       // 1 right at the cut skin edge
            half jitter = (c.g - 0.12) * 0.6;
            half skin = smoothstep(0.78, 0.86, edge + jitter * 0.15);
            half fat = smoothstep(0.34, 0.44, edge + jitter * 0.35) * (1 - skin);
            half fascia = smoothstep(0.28, 0.33, edge + jitter * 0.35) * (1 - fat - skin);
            fixed3 alb = c.rgb * _Color.rgb;
            alb = lerp(alb, fixed3(0.78, 0.55, 0.5), fascia * 0.6);
            alb = lerp(alb, _FatColor.rgb * (0.8 + 0.5 * c.r), fat);
            alb = lerp(alb, _SkinColor.rgb, skin);
            half deep = 1 - IN.color.g;
            o.Albedo = alb * (1 - 0.4 * deep);
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            o.Smoothness = lerp(c.a, 0.45, skin) * _Wet * lerp(1, 0.8, fat);
            o.Metallic = 0;
            o.Occlusion = 1 - 0.4 * deep;
        }
        ENDCG
    }
    FallBack "Standard"
}
