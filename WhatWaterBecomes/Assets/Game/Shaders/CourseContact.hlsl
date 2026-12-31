#ifndef WWB_COURSE_CONTACT
#define WWB_COURSE_CONTACT
#include "SkyLighting.hlsl"

float4 _CoursePlayer;
float _WetCount;
float4 _WetPoint[6];  // world-space contact, age in seconds
float4 _WetNormal[6]; // horizontal normal, fraction of dash travelled, tangent

// Measure distance in the plane perpendicular to the sun. Only receivers
// below the jet see it. Evaluate at vertices, never once per screen pixel.
float _JetShadowCount;
float4 _JetShadowPath[9]; // JetSurface.ShadowSamples
half jetShadow(float3 world)
{
    #if defined(WWB_SCENE_COLOR)
    float3 delta = world-_CoursePlayer.xyz;
    float dist2 = dot(delta,delta);
    if (_JetShadowCount<2 || dist2>1024) return 0;
    float3 sun = skySun();
    float shade = 0;
    [loop] for (int j=1;j<(int)_JetShadowCount;j++)
    {
        float4 a = _JetShadowPath[j-1], b = _JetShadowPath[j];
        if (b.w<0) continue;
        float3 span = b.xyz-a.xyz;
        float3 axis = span-sun*dot(span,sun);
        float t = saturate(dot(world-a.xyz,axis)/max(.0001,dot(axis,axis)));
        float3 ray = a.xyz+span*t-world;
        float height = dot(ray,sun);
        float radius = lerp(abs(a.w),b.w,t);
        float spread = radius+.12+.086*max(0,height);
        float3 d = ray-sun*height;
        float edge = saturate(1-dot(d,d)/(.0001+2.6*spread*spread));
        float density = saturate(2*height)*radius/spread;
        shade = max(shade,edge*edge*density);
    }
    return shade*saturate((1024-dist2)/448);
    #else
    return 0;
    #endif
}

// Short-lived marks left by the mouth jet. Adjacent marks share a
// footprint, so holding the key can never deepen or darken the ground.
float _JetMarkCount;
float4 _JetMarkPoints[16];  // world point, normalized age
float4 _JetMarkNormals[16]; // local support normal, slide speed
float4 _JetMarkBounds;      // coarse XZ limits for the whole spray

float JetMoisture(float3 world, float3 n)
{
    if (_JetMarkCount<.5 || any(world.xz<_JetMarkBounds.xy) || any(world.xz>_JetMarkBounds.zw)) return 0;
    n = normalize(n);
    float coverage = 0;
    [loop] for (int j=0; j<(int)_JetMarkCount; j++)
    {
        float3 offset = world-_JetMarkPoints[j].xyz;
        float3 normal = _JetMarkNormals[j].xyz;
        if (dot(offset,offset)>4 || dot(n,normal)<.62) continue;
        float age = _JetMarkPoints[j].w;
        float speed = saturate(.24*_JetMarkNormals[j].w);
        float gap = dot(offset,normal);
        float3 plane = offset-normal*gap;
        float3 down = normal*normal.y-float3(0,1,0);
        float lengthSq = dot(down,down);
        down *= rsqrt(max(.0001,lengthSq));
        float along = dot(plane,down);
        float across = dot(plane,cross(down,normal));
        float fringe = .068*sin(17*across+2*along)+.04*sin(31*across-4*along);
        float size = (.74+.45*smoothstep(0,.12,age))*(1-.69*smoothstep(.27,1,age));
        // Long, narrowing fingers downhill and a soft, uneven rim on flats.
        float r = length(plane-.24*speed*along*down);
        r += speed*(.37*abs(across)+fringe)+.053*sin(dot(world,float3(9,4,7)));
        float wet = (1-smoothstep(.5*size,size,r))*(1-smoothstep(.07,.30,abs(gap)));
        coverage = max(coverage,wet*(1-smoothstep(.16,1,age)));
    }
    return coverage;
}

float wallCoating(float3 world, float3 n)
{
    // Leave only draining rivulets on the surface. The crest, including
    // its highlights, belongs to the water mesh as it lifts off the wall.
    if (_WetCount<.5) return 0;
    n = normalize(n);
    float coating = 0;
    [loop] for (int j=0; j<(int)_WetCount; j++)
    {
        float3 delta = world-_WetPoint[j].xyz;
        float4 contact = _WetNormal[j];
        if (dot(delta,delta)>=49 || dot(n.xz,contact.xy)<=.45) continue;
        float age = _WetPoint[j].w;
        float x = dot(delta.xz,float2(contact.y,-contact.x))-.47*contact.w;
        float trail = sin(11*x+.67*sin(27*x))+.52*sin(18*x);
        float down = smoothstep(.06,1.36,age);
        float y = delta.y+.48*age+down*(.38+.94*max(0,trail));
        float size = (2.25+1.42*contact.z)*(1-pow(1-saturate(age/.18),3));
        float edge = length(float2(x,y))+.22*trail+.28*sin(3*x+1.3*y)+.1*sin(9*y+trail);
        float wet = 1-smoothstep(.61*size,size+.16,edge);
        wet *= 1-smoothstep(.32,.92,abs(dot(delta.xz,contact.xy)));
        coating = max(coating,wet*(1-smoothstep(.24,1.65,age)));
    }
    return coating;
}

half3 WetSurface(float3 world, float3 n, half3 color)
{
    color *= lerp(1.,.80*waterTransmission(1.45),wallCoating(world,n));
    return color*(1-.34*JetMoisture(world,n));
}
#endif
