// The mine's rock (Blender surface-nets mesh, no good UVs): the rock texture projected from three sides in world
// space, with its normal map, blended by the mesh's vertex colours: R = lava cavern (black basalt, a faint red glow
// in the cracks), G = crystal caves (cooler, bluish), B = the deep (greenish, darker); A = how open the spot is
// (dark in the creases). Floors get grit, roofs stay rougher. Lightmapped, fogged.
Shader "Gorilla/CaveRock"
{
    Properties
    {
        _MainTex ("Rock", 2D) = "white" {}
        [Normal] _BumpMap ("Rock normal", 2D) = "bump" {}
        _Basalt ("Basalt", 2D) = "white" {}
        [Normal] _BasaltN ("Basalt normal", 2D) = "bump" {}
        _Tile ("Tile size (m)", Float) = 3
        _Color ("Mine tint", Color) = (1, 0.95, 0.88, 1)
        _CrystalTint ("Crystal caves tint", Color) = (0.72, 0.8, 1, 1)
        _DeepTint ("Deep tint", Color) = (0.62, 0.72, 0.66, 1)
        _LavaGlow ("Lava crack glow", Color) = (1, 0.25, 0.04, 1)
        _Wet ("Wetness", Range(0, 1)) = 0.35
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0

        sampler2D _MainTex, _BumpMap, _Basalt, _BasaltN;
        float _Tile;
        fixed4 _Color, _CrystalTint, _DeepTint, _LavaGlow;
        half _Wet;

        struct Input
        {
            float3 wpos;
            float3 wnrm;
            float4 color : COLOR;
            float3 worldNormal;
            INTERNAL_DATA
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.wpos = mul(unity_ObjectToWorld, v.vertex).xyz;
            o.wnrm = UnityObjectToWorldNormal(v.normal);
        }

        // sample a texture from three sides, weighted by which way the surface faces
        void Tri(sampler2D tex, sampler2D nrm, float3 p, float3 w, float3 n, out fixed3 col, out float3 wn)
        {
            float2 ux = p.zy, uy = p.xz, uz = p.xy;
            col = tex2D(tex, ux).rgb * w.x + tex2D(tex, uy).rgb * w.y + tex2D(tex, uz).rgb * w.z;
            float3 tx = UnpackNormal(tex2D(nrm, ux)), ty = UnpackNormal(tex2D(nrm, uy)), tz = UnpackNormal(tex2D(nrm, uz));
            // whiteout blend of the three tangent-space normals into world space
            tx = float3(tx.xy + n.zy, abs(tx.z) * n.x);
            ty = float3(ty.xy + n.xz, abs(ty.z) * n.y);
            tz = float3(tz.xy + n.xy, abs(tz.z) * n.z);
            wn = normalize(tx.zyx * w.x + ty.xzy * w.y + tz.xyz * w.z);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 n = normalize(IN.wnrm);
            float3 w = pow(abs(n), 4);
            w /= (w.x + w.y + w.z);
            float3 p = IN.wpos / _Tile;
            fixed3 rock, basalt;
            float3 nRock, nBasalt;
            Tri(_MainTex, _BumpMap, p, w, n, rock, nRock);
            Tri(_Basalt, _BasaltN, p * 1.3, w, n, basalt, nBasalt);
            half lava = IN.color.r, crystal = IN.color.g, deep = IN.color.b, open = IN.color.a;
            fixed3 tint = _Color.rgb;
            tint = lerp(tint, _CrystalTint.rgb, crystal);
            tint = lerp(tint, _DeepTint.rgb, deep);
            fixed3 alb = lerp(rock * tint, basalt, lava);
            float3 wn = normalize(lerp(nRock, nBasalt, lava));
            alb *= lerp(0.35, 1.0, open);                                   // dark in the creases
            alb *= lerp(0.92, 1.08, saturate(n.z * 0.5 + 0.5));             // floors a touch lighter (grit)
            o.Albedo = alb;
            // the surface shader wants a tangent-space normal: measure the world normal against the mesh's own basis
            float3 bt = WorldNormalVector(IN, float3(1, 0, 0));
            float3 bb = WorldNormalVector(IN, float3(0, 1, 0));
            float3 bn = WorldNormalVector(IN, float3(0, 0, 1));
            o.Normal = normalize(float3(dot(wn, bt), dot(wn, bb), dot(wn, bn)));
            half crack = saturate(1 - dot(basalt, 2.5));
            o.Emission = _LavaGlow.rgb * crack * crack * lava * 0.6;
            o.Smoothness = _Wet * (0.4 + 0.6 * (1 - open)) * (1 - lava * 0.5);
            o.Metallic = 0;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
