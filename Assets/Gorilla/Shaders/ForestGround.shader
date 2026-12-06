// Big Forest ground: leaf litter, moss, rock and dirt path blended by the mesh's vertex colours
// (R moss, G rock, B path), each tiled in metres. Lightmapped, fogged.
Shader "Gorilla/ForestGround"
{
    Properties
    {
        _MainTex ("Leaf litter", 2D) = "white" {}
        _Tex1 ("Moss", 2D) = "white" {}
        _Tex2 ("Rock", 2D) = "white" {}
        _Tex3 ("Path", 2D) = "white" {}
        _Tiles ("Tile sizes in metres", Vector) = (4, 3, 5, 3)
        _Color ("Tint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Lambert vertex:vert
        #pragma target 3.0

        sampler2D _MainTex, _Tex1, _Tex2, _Tex3;
        float4 _Tiles;
        fixed4 _Color;

        struct Input
        {
            float2 metres;
            float4 color : COLOR;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.metres = v.texcoord.xy;
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            float2 uv = IN.metres;
            fixed3 litter = tex2D(_MainTex, uv / _Tiles.x).rgb;
            fixed3 moss = tex2D(_Tex1, uv / _Tiles.y).rgb;
            fixed3 rock = tex2D(_Tex2, uv / _Tiles.z).rgb;
            fixed3 path = tex2D(_Tex3, uv / _Tiles.w).rgb;
            // sharper, more natural edges: the blend weight bites in where the texture is bright/dark
            float wm = saturate((IN.color.r - 0.5) * 1.6 + 0.5 + (dot(moss, 0.33) - 0.3) * 0.6);
            float wr = saturate((IN.color.g - 0.5) * 1.8 + 0.5 + (dot(rock, 0.33) - 0.4) * 0.5);
            float wp = saturate((IN.color.b - 0.5) * 1.8 + 0.5);
            fixed3 c = lerp(litter, moss, wm * step(0.02, IN.color.r));
            c = lerp(c, rock, wr * step(0.02, IN.color.g));
            c = lerp(c, path, wp * step(0.02, IN.color.b));
            o.Albedo = c * _Color.rgb;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
