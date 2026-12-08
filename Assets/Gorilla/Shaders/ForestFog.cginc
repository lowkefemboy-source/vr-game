// Big Forest air: fog that glows warm looking toward the low sun and stays cool blue away from it, and is thicker
// down in the hollows than up in the canopy. The ForestAtmosphere component sets these globals.
#ifndef GORILLA_FOREST_FOG
#define GORILLA_FOREST_FOG

float4 _ForestSunDir;       // xyz: toward the sun
float4 _ForestFogSun;       // rgb: fog colour looking into the sun
float4 _ForestFogShade;     // rgb: fog colour away from the sun; a = 1 once the globals are set
float4 _ForestFogParams;    // x density, y height falloff, z height where it is thickest, w how tight the sun glow is

half ForestFogAmount(float3 wp, out half3 fogCol)
{
    float3 d = wp - _WorldSpaceCameraPos;
    float dist = length(d);
    half sun = pow(saturate(dot(d / max(dist, 1e-4), _ForestSunDir.xyz)), _ForestFogParams.w);
    fogCol = lerp(_ForestFogShade.rgb, _ForestFogSun.rgb, sun);
    float h = 0.5 * (wp.y + _WorldSpaceCameraPos.y) - _ForestFogParams.z;
    float f = dist * _ForestFogParams.x * exp2(-max(h, 0) * _ForestFogParams.y);
    return (half)saturate(1 - exp2(-f * f)) * step(0.5, _ForestFogShade.a);
}

void ForestFogApply(float3 wp, inout fixed4 color)
{
    half3 fc;
    half f = ForestFogAmount(wp, fc);
#ifdef UNITY_PASS_FORWARDADD
    color.rgb *= 1 - f;
#else
    color.rgb = lerp(color.rgb, fc, f);
#endif
}

#endif
