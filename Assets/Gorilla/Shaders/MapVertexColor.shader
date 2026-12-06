// Low-poly map shader: colour comes from the mesh's vertex colours (no textures), lit by the sun
// with shadows and fog. Other lights are per-vertex, so it stays cheap on Quest.
Shader "Gorilla/MapVertexColor"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 150

        CGPROGRAM
        #pragma surface surf Lambert noforwardadd addshadow
        #pragma target 3.0

        fixed4 _Color;

        struct Input
        {
            fixed4 color : COLOR;
        };

        void surf (Input IN, inout SurfaceOutput o)
        {
            o.Albedo = IN.color.rgb * _Color.rgb;
        }
        ENDCG
    }
    Fallback "Legacy Shaders/VertexLit"
}
