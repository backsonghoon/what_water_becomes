#ifndef COURSE_WATER_INCLUDED
#define COURSE_WATER_INCLUDED

float4 _CourseTarget;

// A small, world-locked ring and a single travelling ripple mark the click.
// Use surface height too, so a raised pad never paints a second mark below it.
half3 destinationRipple(half3 color, float3 world)
{
    float3 offset = world-_CourseTarget.xyz;
    if (_CourseTarget.w<=0 || dot(offset,offset)>.93) return color;
    float t = _CourseTarget.w;
    float d = length(offset);
    float pulse = saturate(t*2.3);
    float ring = 1-smoothstep(.016,.058,abs(d-.35-.037*sin(6*t)));
    float wake = (1-pulse)*(1-smoothstep(.025,.084,abs(d-.31-.53*pulse)));
    float core = 1-smoothstep(.051,.125,d);
    return color+half3(.37,.89,1.12)*(.69*ring+.84*wake+.92*core);
}
#endif
