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

static const float3 SunDir = float3(-.585,.525,.618);
float3 airLight(float3 d)
{
    float altitude = smoothstep(-.45,.305,d.y);
    float3 base = lerp(float3(.59,.817,1.),float3(.018,.164,.536),altitude);
    base = lerp(base,float3(.009,.066,.26),smoothstep(.4,1.,d.y));
    base = lerp(base,float3(.107,.385,.81),smoothstep(.45,1.,-d.y));
    float sun = saturate(dot(d,SunDir));
    return base + float3(1.,.84,.64)*(.137*pow(sun,7)+.48*pow(sun,58)+5*pow(sun,2200));
}

// General sky illumination shared by refracted and reflected rays. A lower
// frequency version of the clouds keeps the moving surface free of shimmer.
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
    lit += float3(.17,.12,.09)*pow(saturate(dot(d,SunDir)),9);
    return lerp(air,lit,smoothstep(.49,.599,n)*.89);
}
float3 skyBackdrop(float3 d)
{
    float3 p = cloudCoord(d);
    float n = cloudBase(d,p);
    float l = cloudBase(d,p+.28*SunDir);
    float3 q = 4.25*p+17.7;
    n += .129*skyNoise(q) + .065*skyNoise(2.04*q)
       + .035*skyNoise(4.11*q) + .017*skyNoise(8.29*q);
    l += .129*skyNoise(q+.65*SunDir)+.065*skyNoise(2.04*q+SunDir);
    return cloudColor(d,n,n-l-.017);
}

float3 lightField(float3 d)
{
    float3 p = cloudCoord(d);
    float n = cloudBase(d,p)+.113;
    float3 c = cloudColor(d,n,n-.5);
    float light = smoothstep(-.075,.336,d.y);
    // Contrast from the deep blue, shaded side of the water and the illuminated sky.
    c *= lerp(float3(.012,.033,.065),float3(1.2,1.48,1.77),light);
    float glint = saturate(dot(d,SunDir));
    float rim = saturate(dot(d,normalize(float3(.71,.23,.67))));
    float back = saturate(dot(d,normalize(float3(-.74,.59,-.32))));
    c += float3(1,.9,.76)*(pow(glint,280)*75+pow(back,550)*52);
    c += float3(.62,.94,1)*(pow(rim,78)*2.5+pow(rim,680)*18);
    return c;
}
#endif
