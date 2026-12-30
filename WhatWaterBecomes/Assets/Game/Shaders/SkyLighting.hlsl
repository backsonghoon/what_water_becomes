#ifndef OPEN_SKY_INCLUDED
#define OPEN_SKY_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

float hash21(float2 p)
{
    float3 q = frac(p.xyx * float3(.1031,.11369,.13787));
    q += dot(q,q.yzx+19.19);
    return frac((q.x+q.y)*q.z);
}

float bell(float x) { return exp2(-x*x); }

// Float hash and trilinear value noise in direction space, continuous over
// all six cube faces. There is no ray-plane intersection or ground hemisphere.
float skyNoise(float3 p)
{
    float3 cell = floor(p);
    float3 f = frac(p);
    f *= f*(3.-2.*f);
    float2 h = cell.xy + cell.z*float2(37,73);
    float4 a = float4(hash21(h), hash21(h+float2(1,0)), hash21(h+float2(0,1)), hash21(h+1));
    h += float2(37,73);
    float4 b = float4(hash21(h), hash21(h+float2(1,0)), hash21(h+float2(0,1)), hash21(h+1));
    float4 c = lerp(a,b,f.z);
    return lerp(lerp(c.x,c.y,f.x),lerp(c.z,c.w,f.x),f.y);
}

// URP supplies the direction towards the scene's directional light in
// world space. Sky probes without a main light still need a horizon.
float3 skySun()
{
    return dot(_MainLightColor.rgb,_MainLightColor.rgb) > .0001
        ? _MainLightPosition.xyz : float3(0,1,0);
}
float3 airLight(float3 d)
{
    float altitude = smoothstep(-.45,.305,d.y);
    float3 base = lerp(float3(.59,.817,1.),float3(.018,.164,.536),altitude);
    base = lerp(base,float3(.009,.066,.26),smoothstep(.4,1.,d.y));
    base = lerp(base,float3(.107,.385,.81),smoothstep(.45,1.,-d.y));
    float sun = saturate(dot(d,skySun()));
    float energy = saturate(.5*max(_MainLightColor.r,max(_MainLightColor.g,_MainLightColor.b)));
    return base + energy*float3(1.,.98,.94)*(.12*pow(sun,7)+.42*pow(sun,58)+2*pow(sun,2100));
}

// Procedural clouds belong only to the optional Open Sky material.
float3 cloudCoord(float3 d)
{
    return d*float3(4.7,8.7,4.7)+float3(7.63,4.54,-2.38);
}
float cloudBase(float3 d, float3 p)
{
    float n = .535*skyNoise(p)+.251*skyNoise(2.07*p+10.7);
    return n + .065*saturate(-d.y) - .15*bell(length(d.xy-float2(0,.02))*4.9)*saturate(d.z);
}
float3 cloudColor(float3 d, float n, float light)
{
    float3 air = airLight(d);
    float thickness = smoothstep(.46,.69,n);
    float brightness = saturate(.57+light*4.5-thickness*.37);
    float3 lit = lerp(float3(.278,.42,.626),float3(1.37,1.33,1.22),brightness);
    lit += float3(.17,.12,.09)*pow(saturate(dot(d,skySun())),9);
    return lerp(air,lit,smoothstep(.49,.599,n)*.89);
}
float3 skyBackdrop(float3 d)
{
    float3 p = cloudCoord(d);
    float n = cloudBase(d,p);
    float l = cloudBase(d,p+.28*skySun());
    float3 q = 4.25*p+17.7;
    n += .129*skyNoise(q) + .065*skyNoise(2.04*q)
       + .035*skyNoise(4.11*q) + .017*skyNoise(8.29*q);
    l += .129*skyNoise(q+.65*skySun())+.065*skyNoise(2.04*q+skySun());
    return cloudColor(d,n,n-l-.017);
}

float3 lightField(float3 d)
{
    float light = smoothstep(-.075,.336,d.y);
    // Contrast from the deep blue, shaded side of the water and the illuminated sky.
    return airLight(d)*lerp(float3(.012,.033,.065),float3(1.2,1.48,1.77),light);
}

// The mobile and Web pipelines do not copy opaque colour. Keep both
// the character and the ground water on the same background path.
#if !defined(SHADER_API_MOBILE) && !defined(UNITY_PLATFORM_WEBGL) && !defined(SHADER_API_WEBGPU)
    #define WWB_SCENE_COLOR
#endif

// Optical coefficients of the unshaped water drop. The wake, fragments
// and coating on a wall share its medium. Only the path length varies.
static const float3 WaterScatter = float3(.0006,.0045,.008);
static const float3 WaterGlint = float3(.84,.949,1.);
static const float3 WaterRim = float3(.54,.90,1.);

float3 waterAbsorption(float path)
{
    return exp(-float3(.20,.10,.059)*path);
}

float3 waterTransmission(float3 behind, float path)
{
    return behind*exp(-path*float3(.085,.027,.008)) + WaterScatter*path;
}

float3 waterSky(float3 outgoing)
{
    return lerp(lightField(outgoing),airLight(outgoing),.34);
}
#endif
