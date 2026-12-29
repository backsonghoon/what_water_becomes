#ifndef WWB_VALLEY_LIGHT
#define WWB_VALLEY_LIGHT
#include "SkyLighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

half canopyShadow(float3 world)
{
    float4 coord = TransformWorldToShadowCoord(world,false);
    half amount = SampleMainLightRealtimeShadow(coord,false);
    return lerp(amount,1,GetMainLightShadowFade(world));
}

// Pale atmospheric perspective between the near bank and distant ridges.
half3 valleyHaze(half3 color,float3 world)
{
    float d = max(0,distance(world,_WorldSpaceCameraPos)-46);
    half mist = 1-exp2(-.0034*d-.000051*d*d);
    return lerp(color,half3(.375,.644,.709),mist*.87);
}

half3 valleySun(half3 albedo,float3 world,float3 n,half wrap)
{
    half shade = canopyShadow(world);
    half light = saturate((dot(n,skySun())+wrap)/(1+wrap));
    half3 ambient = lerp(half3(.206,.225,.289),half3(.49,.60,.72),saturate(n.y*.55+.46));
    half3 sunlight = half3(1.10,1.01,.77)*shade*light;
    return albedo*(ambient+sunlight);
}
#endif
