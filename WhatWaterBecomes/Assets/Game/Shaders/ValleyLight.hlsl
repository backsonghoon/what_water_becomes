#ifndef WWB_VALLEY_LIGHT
#define WWB_VALLEY_LIGHT
#include "SkyLighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

// Soft, drifting cloud shade shared by the meadow and the water.
// The sun projects the same shadow onto slopes at different heights.
half cloudShadow(float3 world)
{
    float3 sun=skySun();
    float2 p=(world.xz-sun.xz*(world.y/max(.24,sun.y)))*.024
             +_Time.y*float2(.0091,.0066);
    float2 a=floor(p),t=frac(p);
    t=t*t*(3-2*t);
    float cover=lerp(lerp(hash21(a),hash21(a+float2(1,0)),t.x),
                     lerp(hash21(a+float2(0,1)),hash21(a+1),t.x),t.y);
    return 1-.33*smoothstep(.19,.73,cover);
}

half canopyShadow(float3 world)
{
    float4 coord = TransformWorldToShadowCoord(world,false);
    half amount = SampleMainLightRealtimeShadow(coord,false);
    return lerp(amount,1,GetMainLightShadowFade(world))*cloudShadow(world);
}

// Pale atmospheric perspective between the near bank and distant ridges.
half3 valleyHaze(half3 color,float3 world)
{
    // An orthographic editor map has no distance-dependent perspective.
    if (unity_OrthoParams.w>.5) return color;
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
