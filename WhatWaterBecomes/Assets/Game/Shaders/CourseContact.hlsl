#ifndef WWB_COURSE_CONTACT
#define WWB_COURSE_CONTACT
#include "SkyLighting.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"

float4 _CoursePlayer;
float _WetCount;
float4 _WetPoint[6];  // world-space contact, age in seconds
float4 _WetNormal[6]; // horizontal normal, energy, tangential speed

void RevealPlayer(float3 world, float2 pixel)
{
    // Keep the landing splash visible behind a wall, from any orbit.
    float3 view = GetWorldSpaceNormalizeViewDir(world);
    float3 offset = world - _CoursePlayer.xyz;
    float front = dot(offset.xz,view.xz);
    float3 ray = offset - float3(0,1.05,0);
    float radius = length(ray-view*dot(ray,view));
    // Rising treads in front of the feet are still part of the walk.
    // Give the silhouette and its wake more room under a high crossing.
    float clearance = offset.y - min(1.15,.56*length(offset.xz));
    float opening = .8*smoothstep(.78,2.2,clearance);
    float reveal = saturate(_CoursePlayer.w)*smoothstep(.12,.44,clearance)
                 * smoothstep(.06,.55,front)*(1-smoothstep(1.29,1.98,radius-opening));
    clip(InterleavedGradientNoise(pixel,0)-reveal);
}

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
        if (dot(delta,delta)>=13 || dot(n.xz,contact.xy)<=.45) continue;
        float x = dot(delta.xz,float2(contact.y,-contact.x));
        float trail = sin(11*x+.67*sin(27*x))+.52*sin(18*x);
        float down = max(0,trail)*smoothstep(.13,1.4,age);
        float2 at = float2(x-.47*contact.w,delta.y+.21*age+.83*down);
        float size = (1.07+1.18*contact.z)*(1-pow(1-saturate(age*6),3));
        float edge = length(at)+.11*trail+.065*sin(15*at.y+trail)-size;
        float wet = (1-smoothstep(-.12,.05,edge))*(1-smoothstep(.36,1.65,age));
        float surface = 1-smoothstep(.32,.92,abs(dot(delta.xz,contact.xy)));
        wet *= surface;
        float glint = pow(saturate(1-abs(edge+.12)*12),2);
        coating = max(coating,wet);
        sparkle = max(sparkle,wet*glint);

        // Light focused through the impact travels out across the
        // struck face, then drains into the longer wet streaks.
        float surge = 1-pow(1-saturate(age/.32),3);
        float2 offsetUV = float2(x-.64*contact.w*surge,delta.y);
        float chop = .08*sin(12*x+8*delta.y+trail-14*age)+.044*trail;
        float d = length(offsetUV)+chop-(1.46+1.67*contact.z)*surge;
        float crest = exp2(-34*d*d)+.44*exp2(-58*(d+.46)*(d+.46));
        float flash = exp2(-.82*dot(offsetUV,offsetUV)-23*age);
        float beam = surface*(1-smoothstep(.14,.38,age))*(.75+.25*trail);
        lightBand = max(lightBand,beam*(.81*crest+1.45*flash));
    }
    color = lerp(color,.69*waterTransmission(color,1.45),coating);
    color += WaterGlint*(.52*sparkle+.72*lightBand);
    return color;
}
#endif
