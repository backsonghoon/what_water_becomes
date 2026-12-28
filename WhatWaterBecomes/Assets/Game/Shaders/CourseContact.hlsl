#ifndef WWB_COURSE_CONTACT
#define WWB_COURSE_CONTACT
#include "SkyLighting.hlsl"

float4 _CoursePlayer;
float _WetCount;
float4 _WetPoint[6];  // world-space contact, age in seconds
float4 _WetNormal[6]; // horizontal normal, fraction of dash travelled, tangent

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
    return lerp(color,.80*waterTransmission(color,1.45),coating);
}
#endif
