#ifndef WWB_COURSE_CONTACT
#define WWB_COURSE_CONTACT
#include "SkyLighting.hlsl"

float4 _CoursePlayer;
float _WetCount;
float4 _WetPoint[6];  // world-space contact, age in seconds
float4 _WetNormal[6]; // horizontal normal, fraction of dash travelled, tangent

// Short-lived marks left by the mouth jet. Adjacent marks share a
// footprint, so holding the key can never deepen or darken the ground.
float _JetMarkCount;
float4 _JetMarkPoints[16];  // world point, normalized age
float4 _JetMarkNormals[16]; // local support normal, slide speed
float4 _JetMarkBounds;      // coarse XZ limits for the whole spray

float JetMoisture(float3 world, float3 n)
{
    if (_JetMarkCount<.5 || any(world.xz<_JetMarkBounds.xy) || any(world.xz>_JetMarkBounds.zw)) return 0;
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

half3 WetSurface(float3 world, float3 n, half3 color)
{
    // Leave only draining rivulets on the surface. The crest, including
    // its highlights, belongs to the water mesh as it lifts off the wall.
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
    float moisture = JetMoisture(world,n);
    color *= lerp(1.,.80*waterTransmission(1.45),coating);
    return color*(1-.34*moisture);
}
#endif
