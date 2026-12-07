// Gorilla / monster / gore gorilla skin that takes real damage. Up to 8 wounds (set per renderer by WoundSkin.cs)
// push the actual surface in (a crater, with swollen torn lips) and paint it the way a real wound looks: bruised
// and bloodied skin, a torn pale edge, yellow fat, dark red muscle, black-red blood pooled in the deepest part,
// blood running down. A body being torn in half (_Split) stretches toward the two hands pulling it, thins in the
// middle and shows raw tissue there before it rips.
Shader "Gorilla/WoundSkin"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = 1
        _MetallicGlossMap ("Metallic (R) Smoothness (A)", 2D) = "black" {}
        _GlossMapScale ("Smoothness scale", Range(0, 1)) = 1
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        _OcclusionStrength ("Occlusion strength", Range(0, 1)) = 0.8
        _MeatTex ("Raw wound", 2D) = "red" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard vertex:vert addshadow
        #pragma target 3.5
        #pragma multi_compile_instancing
        #include "UnityStandardUtils.cginc"

        sampler2D _MainTex, _BumpMap, _MetallicGlossMap, _OcclusionMap, _MeatTex;
        fixed4 _Color;
        half _BumpScale, _GlossMapScale, _OcclusionStrength;

        float4 _Wounds[8];      // xyz world centre, w radius in metres (0 = unused)
        float4 _WoundAxis[8];   // xyz the way a gash runs, w how much longer than wide (1 = round)
        float4 _WoundDepth[8];  // x depth in metres, y how open (0..1, it opens up quickly)
        float4 _Split;          // xyz centre of a body being torn in half, w blend width (0 = not being torn)
        float4 _SplitAxis;      // xyz from half B toward half A, w how torn the stretched middle looks (0..1)
        float4 _StretchA, _StretchB;   // xyz how far each side has been pulled

        struct Input
        {
            float2 uv_MainTex;
            float3 restPos;
        };

        float WoundDist(float3 p, int i)
        {
            float3 v = p - _Wounds[i].xyz;
            float along = dot(v, _WoundAxis[i].xyz);
            float3 perp = v - _WoundAxis[i].xyz * along;
            float r = max(_Wounds[i].w, 1e-4);
            float a = along / (r * max(_WoundAxis[i].w, 1.0));
            return sqrt(a * a + dot(perp, perp) / (r * r));
        }

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
            float3 wn = normalize(mul((float3x3)unity_ObjectToWorld, v.normal));
            o.restPos = wp;
            float3 disp = 0;
            [loop] for (int i = 0; i < 8; i++)
            {
                if (_Wounds[i].w <= 0) continue;
                float d = WoundDist(wp, i);
                float open = _WoundDepth[i].y;
                float crater = saturate(1 - d);
                crater = crater * crater * (3 - 2 * crater);
                disp -= wn * _WoundDepth[i].x * crater * open;                                     // the hole
                disp += wn * _WoundDepth[i].x * 0.3 * open * saturate(1 - abs(d - 1.0) * 4);       // swollen torn lips
            }
            if (_Split.w > 0)
            {
                float s = dot(wp - _Split.xyz, _SplitAxis.xyz);
                float wA = smoothstep(-_Split.w, _Split.w, s);
                disp += _StretchA.xyz * wA + _StretchB.xyz * (1 - wA);                            // each side follows its hand
                float mid = 1 - abs(wA * 2 - 1);
                float pulled = saturate(length(_StretchA.xyz - _StretchB.xyz) * 1.6);
                disp -= wn * mid * pulled * _Split.w * 0.45;                                        // and the middle necks in
            }
            v.vertex.xyz += mul((float3x3)unity_WorldToObject, disp);
        }

        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            float n = tex2D(_MeatTex, IN.restPos.xz * 6.0 + IN.restPos.y * 2.5).r;    // ragged edges
            float w = 0, bruise = 0, runs = 0;
            [loop] for (int i = 0; i < 8; i++)
            {
                if (_Wounds[i].w <= 0) continue;
                float open = _WoundDepth[i].y;
                float d = WoundDist(IN.restPos, i) + (n - 0.5) * 0.38;
                w = max(w, saturate(1.12 - d) * open);
                bruise = max(bruise, saturate((1.9 - d) * 0.9) * open);
                float3 v = IN.restPos - _Wounds[i].xyz;                                          // blood running down
                float r = _Wounds[i].w;
                float drip = saturate(1 - length(v.xz) / (r * (0.25 + n * 0.4)));               // a ragged streak straight down
                runs = max(runs, drip * saturate(-v.y / (r * 0.5)) * saturate(1 + v.y / (r * 4.5)) * open);
            }
            if (_Split.w > 0)
            {
                float s = dot(IN.restPos - _Split.xyz, _SplitAxis.xyz);
                float mid = saturate(1 - abs(s) / (_Split.w * 0.7));
                w = max(w, mid * _SplitAxis.w * (0.55 + 0.45 * n));
                bruise = max(bruise, mid * saturate(_SplitAxis.w * 2.5));
            }
            fixed3 meat = tex2D(_MeatTex, IN.uv_MainTex * 2.0).rgb;
            fixed3 col = c.rgb;
            col = lerp(col, col * fixed3(0.5, 0.2, 0.22), saturate(bruise));                                       // bruised, bloodied skin
            col = lerp(col, fixed3(0.38, 0.03, 0.02), saturate(runs) * 0.9);                                       // blood running down
            col = lerp(col, fixed3(0.88, 0.62, 0.55), smoothstep(0.08, 0.17, w) * (1 - smoothstep(0.2, 0.3, w)));  // torn skin edge
            col = lerp(col, fixed3(0.9, 0.76, 0.4), smoothstep(0.24, 0.33, w) * (1 - smoothstep(0.37, 0.48, w)));  // yellow fat
            col = lerp(col, meat * fixed3(0.95, 0.36, 0.33), smoothstep(0.4, 0.55, w));                          // red muscle
            col = lerp(col, fixed3(0.14, 0.0, 0.01), smoothstep(0.74, 1.0, w));                                    // deep pooled blood
            fixed4 mg = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            o.Albedo = col;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale * (1 - saturate(w * 2)));
            o.Metallic = mg.r * (1 - saturate(w * 3));
            o.Smoothness = lerp(mg.a * _GlossMapScale, 0.9, saturate(max(smoothstep(0.3, 0.6, w), runs * 0.8)));
            o.Occlusion = lerp(1, tex2D(_OcclusionMap, IN.uv_MainTex).g, _OcclusionStrength) * (1 - smoothstep(0.6, 1.0, w) * 0.5);
        }
        ENDCG
    }
    FallBack "Standard"
}
