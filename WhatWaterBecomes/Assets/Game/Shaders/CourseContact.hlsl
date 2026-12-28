#ifndef WWB_COURSE_CONTACT
#define WWB_COURSE_CONTACT
#include "SkyLighting.hlsl"

float4 _CoursePlayer;
float _WetCount;
float4 _WetPoint[6];  // world-space contact, age in seconds
float4 _WetNormal[6]; // horizontal normal, fraction of dash travelled, tangent

half3 WetSurface(float3 world, float3 n, half3 color)
{
    // A thin coating stays on the struck face after the sheet
    // breaks. Uneven rivulets fall faster than the drying fringe.
    float coating = 0, sparkle = 0, lightBand = 0;
    [loop] for (int j=0; j<(int)_WetCount; j++)
    {
        float3 delta = world-_WetPoint[j].xyz;
        float age = _WetPoint[j].w;
        float4 contact = _WetNormal[j];
        // Allow for the sideways sweep at grazing angles. Once the crest
        // fades, only the smaller patch of draining water needs shading.
        float limit = age<.38 ? 8.4+3.14*abs(contact.w) : 6.25;
        if (dot(delta,delta)>=limit*limit || dot(n.xz,contact.xy)<=.45) continue;
        float x = dot(delta.xz,float2(contact.y,-contact.x));
        float trail = sin(11*x+.67*sin(27*x))+.52*sin(18*x);
        float down = max(0,trail)*smoothstep(.13,1.4,age);
        float2 at = float2(x-.47*contact.w,delta.y+.21*age+.83*down);
        float size = (2.25+1.42*contact.z)*(1-pow(1-saturate(age/.18),3));
        float edge = length(at)+.11*trail+.065*sin(15*at.y+trail)-size;
        float wet = (1-smoothstep(-.12,.05,edge))*(1-smoothstep(.36,1.65,age));
        float surface = 1-smoothstep(.32,.92,abs(dot(delta.xz,contact.xy)));
        wet *= surface;
        float glint = pow(saturate(1-abs(edge+.12)*12),2);
        coating = max(coating,wet);
        sparkle = max(sparkle,wet*glint);

        // The reflected band follows the mean radius of WaterSplash.Front.
        float t = saturate(age/.43);
        float spread = 1-pow(1-t,3);
        float reach = .38+4.16*spread+2.76*contact.z*(spread+t*(1-spread));
        float2 offsetUV = float2(x-.43*contact.w*reach*spread,(delta.y+5.9*age*age)/.93);
        float chop = .08*sin(12*x+8*delta.y+trail-14*age)+.044*trail;
        float d = length(offsetUV)+chop-reach;
        float crest = exp2(-34*d*d)+.44*exp2(-58*(d+.46)*(d+.46));
        float flash = exp2(-.82*dot(offsetUV,offsetUV)-23*age);
        float beam = surface*(1-smoothstep(.14,.38,age))*(.75+.25*trail);
        lightBand = max(lightBand,beam*(.81*crest+1.45*flash));
    }
    color = lerp(color,.80*waterTransmission(color,1.45),coating);
    color += WaterGlint*(.52*sparkle+.72*lightBand);
    return color;
}
#endif
