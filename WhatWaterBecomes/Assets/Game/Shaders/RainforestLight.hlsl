#ifndef WWB_RAINFOREST_LIGHT
#define WWB_RAINFOREST_LIGHT
#include "ValleyLight.hlsl"

TEXTURE2D(_Habitat);
SAMPLER(sampler_Habitat);
// RG: sky visibility at the ground, contact light. BA: packed elevation.
float4x4 _WorldToHabitat;
float4 _RainforestWeather; // rain, gust, seconds, enabled
float3 _RainforestFocus;   // anchor for atmospheric perspective and weather
#define WWB_RAIN _RainforestWeather.x
#define WWB_CLOCK _RainforestWeather.z

float2 forestUV(float3 world)
{
    return mul(_WorldToHabitat,float4(world,1)).xz+.5;
}

float4 forestSample(float3 world)
{
    return SAMPLE_TEXTURE2D_LOD(_Habitat,sampler_Habitat,forestUV(world),0);
}

float forestHeight(float3 world)
{
    float2 h = forestSample(world).ba;
    return dot(h,float2(128,128./255.))-16;
}

// Depth is relative to the tracked clearing, so zooming out never puts
// an extra wall of fog between the player and the camera.
float forestDepth(float3 world)
{
    return dot(world-_RainforestFocus.xyz,-UNITY_MATRIX_V[2].xyz);
}

half forestFog(float3 world)
{
    float d = max(0,forestDepth(world)+3.5);
    float pool = cloudNoise(world.xz*.057+WWB_CLOCK*float2(-.016,.011));
    float low = saturate(.78-.083*(world.y-_RainforestFocus.y));
    float fog = .022+.013*WWB_RAIN+.031*low*pool;
    return saturate(1-exp2(-d*(fog+.00038*d)));
}

half3 forestAir(float3 world)
{
    float light = smoothstep(-2,19,world.y-_RainforestFocus.y);
    half3 air = lerp(half3(.153,.361,.348),half3(.81,.94,.78),light);
    return air*lerp(1.09,.80,WWB_RAIN);
}

half canopySun(float3 world,half opening)
{
    float2 p = world.xz-skySun().xz*world.y;
    float time = WWB_CLOCK*.05;
    float n = cloudNoise(.256*p+time)+.42*cloudNoise(.77*p-time);
    half holes = smoothstep(.55,.95,n);
    return (.11+1.33*holes)*opening*(1-.74*WWB_RAIN);
}
#endif
