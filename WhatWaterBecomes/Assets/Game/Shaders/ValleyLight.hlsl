#ifndef WWB_VALLEY_LIGHT
#define WWB_VALLEY_LIGHT
#include "SkyLighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

// Drift two scales of soft cloud shade across the terrain. Project along
// the sun rather than sliding the pattern over the sides of steep ridges.
float cloudNoise(float2 p)
{
    float2 a = floor(p), f = frac(p);
    float2 u = f*f*(3-2*f);
    return lerp(lerp(hash21(a),hash21(a+float2(1,0)),u.x),
                lerp(hash21(a+float2(0,1)),hash21(a+1),u.x),u.y);
}

half cloudShadow(float3 world)
{
    float3 sun = skySun();
    float2 p = world.xz-sun.xz*(world.y/max(.24,sun.y));
    p += _Time.y*float2(.45,.29);
    float cover = cloudNoise(.058*p+float2(1.8,.48));
    cover += .43*(cloudNoise(.133*p+7.3)-.5);
    return 1-.88*smoothstep(.26,.72,cover);
}

half terrainShadow(float3 world)
{
    #if defined(_MAIN_LIGHT_SHADOWS) || defined(_MAIN_LIGHT_SHADOWS_CASCADE) || defined(_MAIN_LIGHT_SHADOWS_SCREEN)
        float4 coord = TransformWorldToShadowCoord(world,false);
        half amount = SampleMainLightRealtimeShadow(coord,false);
        return lerp(amount,1,GetMainLightShadowFade(world));
    #else
        return 1;
    #endif
}

half canopyShadow(float3 world)
{
    return terrainShadow(world)*cloudShadow(world);
}

// Falloff in the low valley and a lit veil between ridges. Both are smooth
// over the 75 cm terrain mesh. Keep orthographic map views clear.
half valleyMist(float3 world)
{
    if (unity_OrthoParams.w>.5) return 0;
    float d = max(0,distance(world,_WorldSpaceCameraPos)-29);
    float low = 1-smoothstep(0,24,world.y);
    return .88*(1-exp2(-d*(.0018+.0023*low+.000084*d)));
}

half3 valleyHaze(half3 color,float3 world)
{
    return lerp(color,half3(.39,.60,.76),valleyMist(world));
}

half3 valleyAmbient(float3 n,half occlusion)
{
    half sky = saturate(n.y*.62+.38);
    half3 ambient = lerp(half3(.082,.122,.21),half3(.104,.445,.751),sky);
    return ambient*occlusion*occlusion;
}
#endif
