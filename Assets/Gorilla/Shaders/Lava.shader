// Lava: a slow glowing river. Two layers of the noise texture drift against each other; hot cracks glow yellow,
// cooler crust stays dark red. Emissive (also lights the cave in the lighting bake), fogged.
Shader "Gorilla/Lava"
{
    Properties
    {
        _MainTex ("Noise", 2D) = "gray" {}
        _Hot ("Hot", Color) = (1, 0.75, 0.25, 1)
        _Warm ("Warm", Color) = (1, 0.28, 0.04, 1)
        _Crust ("Crust", Color) = (0.12, 0.03, 0.02, 1)
        _Glow ("Glow", Float) = 3
        _Flow ("Flow speed", Float) = 0.04
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        CGPROGRAM
        #pragma surface surf Lambert
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Hot, _Warm, _Crust;
        half _Glow, _Flow;

        struct Input
        {
            float2 uv_MainTex;
            float3 worldPos;
        };

        void surf(Input IN, inout SurfaceOutput o)
        {
            float2 uv = IN.worldPos.xz * 0.18;
            float t = _Time.y * _Flow;
            half a = tex2D(_MainTex, uv + float2(t, t * 0.6)).r;
            half b = tex2D(_MainTex, uv * 1.7 - float2(t * 0.7, -t * 1.1)).r;
            half heat = saturate((a * 0.6 + b * 0.4) * 1.8 - 0.25);
            fixed3 c = lerp(_Crust.rgb, _Warm.rgb, smoothstep(0.2, 0.6, heat));
            c = lerp(c, _Hot.rgb, smoothstep(0.7, 0.95, heat));
            o.Albedo = c * 0.2;
            o.Emission = c * _Glow * (0.45 + heat * 1.2);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
