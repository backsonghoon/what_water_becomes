#ifndef WATER_HINTS_INCLUDED
#define WATER_HINTS_INCLUDED

// Signed distances in the same bottom-left design coordinates as the pointer.
float stroke(float2 p, float2 a, float2 b)
{
    float2 ab = b - a;
    float2 ap = p - a;
    return length(ap - ab * saturate(dot(ap, ab) / dot(ab, ab)));
}

// A round-ended arc cut from a circle by dot(p, facing) >= edge.
float arcStroke(float2 p, float radius, float2 facing, float edge)
{
    float d = length(p);
    float y = dot(p, facing);
    if (radius * y >= edge * d) return abs(d - radius);
    float x = abs(p.x * facing.y - p.y * facing.x);
    return length(float2(x - sqrt(radius * radius - edge * edge), y - edge));
}

float roundedBox(float2 p, float2 extent, float radius)
{
    float2 v = abs(p) - extent + radius;
    return min(max(v.x, v.y), 0.) + length(max(v, 0.)) - radius;
}

float fillShape(float d, float aa) { return 1 - smoothstep(-aa, aa, d); }

// Rounded, proportional number outlines. The 6 and 9 share a rotated glyph.
float digitGlyph(float2 p, int key)
{
    if (key == 0) return abs(roundedBox(p,float2(4,6.45),4));
    if (key == 1)
        return min(stroke(p,float2(-2.8,4),float2(1,6.45)),
                   stroke(p,float2(1,6.45),float2(1,-6.45)));
    if (key == 2)
    {
        float d = arcStroke(p-float2(0,2.7),3.8,float2(.366,.9306),-1.39);
        d = min(d, stroke(p,float2(2.78,.11),float2(-3.85,-6.4)));
        return min(d, stroke(p,float2(-3.85,-6.4),float2(4,-6.4)));
    }
    if (key == 3)
    {
        p.y = abs(p.y);
        float d = arcStroke(p-float2(.08,3.26),3.26,float2(.832,.5548),-1.81);
        return min(d, stroke(p,float2(-.9,0),float2(.4,0)));
    }
    if (key == 4)
    {
        float d = stroke(p,float2(2.35,6.4),float2(2.35,-6.4));
        d = min(d,stroke(p,float2(-4.35,-2.3),float2(2.35,6.4)));
        return min(d,stroke(p,float2(-4.35,-2.3),float2(4.6,-2.3)));
    }
    if (key == 5)
    {
        float d = arcStroke(p+float2(0,2.6),3.9,float2(1,0),-3.2);
        d = min(d,stroke(p,float2(-3.2,-.37),float2(-2.7,6.4)));
        return min(d,stroke(p,float2(-2.7,6.4),float2(3.4,6.4)));
    }
    if (key == 6 || key == 9)
    {
        if (key == 9) p = -p;
        p.y += 2.75;
        float d = abs(length(p)-3.75);
        return min(d,arcStroke(p-float2(5.35,0),9.1,float2(-.79,.6131),7.18));
    }
    if (key == 7)
        return min(stroke(p,float2(-4,6.35),float2(4,6.35)),
                   stroke(p,float2(4,6.35),float2(-1.7,-6.4)));
    return min(abs(length(p-float2(0,3.46))-3.04),
               abs(length(p+float2(0,3.07))-3.47));
}

// Blend adjoining contours before outlining the droplet and its limbs.
float joinContours(float a, float b, float radius)
{
    float h = max(radius-abs(a-b),0.);
    return min(a,b)-.25*h*h/radius;
}

float characterGlyph(float2 p)
{
    float cap = max(length(p-float2(3.8,.65))-13.1,max(-p.y,p.x-3.8));
    cap = joinContours(cap,length(p-float2(3.8,11.87))-1.94,1.65);
    float body = roundedBox(p+float2(0,3.05),float2(9.4,7.95),4.8);
    body = joinContours(body,cap,4.6);
    p.x = abs(p.x);
    float arm = stroke(p,float2(6.7,1.1),float2(11.65,-3.36))-2.3;
    float foot = stroke(p,float2(5.5,-10.67),float2(6.6,-10.4))-2.63;
    body = joinContours(joinContours(body,arm,1.5),foot,.8);
    float eye = length((p-float2(2.56,.55))*float2(1,.51))-.08;
    return min(abs(body),eye);
}

float formGlyph(float2 p, int key)
{
    if (key == 1)
    {
        float d = abs(length(p)-11.35);
        d = min(d,arcStroke(p,7.85,float2(-.707107,.707107),6.65));
        return min(d,length(p-float2(-7.7,.1))-.19);
    }
    // Most icons share the diagonal of the floating form.
    float2 q = .70710678 * float2(p.x-p.y,p.x+p.y);
    if (key == 2)
    {
        q.x = abs(q.x);
        float d = stroke(q,float2(0,17),float2(3.2,11.7));
        d = min(d,stroke(q,float2(3.2,11.7),float2(2.6,-4)));
        d = min(d,stroke(q,float2(0,-4),float2(7.3,-4)));
        d = min(d,stroke(q,float2(7.3,-4),float2(8.1,-2.65)));
        d = min(d,stroke(q,float2(0,-4),float2(0,-12.7)));
        return min(d,abs(length(q+float2(0,14.6))-1.9));
    }
    if (key == 3)
    {
        q.x = abs(q.x);
        float d = stroke(q,float2(0,17.5),float2(4.25,5.95));
        d = min(d,stroke(q,float2(4.25,5.95),float2(0,2.65)));
        d = min(d,stroke(q,float2(0,2.65),float2(0,-17.2)));
        return min(d,stroke(q,float2(0,-.7),float2(2.1,-.7)));
    }
    if (key == 4)
    {
        // Opposing crescent outlines.
        q = float2(.866*p.x-.5*p.y,.5*p.x+.866*p.y);
        float d = stroke(q,float2(0,-14),float2(0,11.2));
        q = float2(abs(q.x),abs(q.y-6.15));
        d = min(d,stroke(q,float2(0,2.55),float2(4,2.55)));
        d = min(d,stroke(q,float2(4,2.55),float2(9.5,7.65)));
        return min(d,arcStroke(q+float2(.1,0),12.28,float2(1,0),9.6));
    }
    if (key == 5)
    {
        float d = stroke(q,float2(0,-16.8),float2(0,3));
        q.x = abs(q.x);
        d = min(d,stroke(q,float2(0,-14.3),float2(1.95,-14.3)));
        q.y -= 8.25;
        d = min(d,abs(roundedBox(q,float2(10.45,5.25),1.45)));
        return min(d,stroke(q,float2(6.55,-5.25),float2(6.55,5.25)));
    }
    if (key == 6)
    {
        // Two offset arcs meet at the tip of a sweeping crescent.
        float d = stroke(p,float2(-6,-13),float2(4.5,13));
        d = min(d,arcStroke(p-float2(1.051,-1.183),13.077,float2(-.47059,.88235),5.421));
        d = min(d,arcStroke(p-float2(-.341,-4.989),12.036,float2(-.32591,.9454),6.626));
        return min(d,stroke(p,float2(9,9.2),float2(7,4.55)));
    }
    if (key == 7)
    {
        float d = stroke(q,float2(0,-17),float2(0,-3.25));
        q.y -= 6.5;
        d = min(d,abs(length(q)-2.52));
        // Reflect eight sectors into the first half of a spike.
        float2 a = abs(q);
        float2 b = abs(float2(a.x-a.y,a.x+a.y))*.70710678;
        float x = max(max(a.x,a.y),b.y);
        float y = min(min(a.x,a.y),b.x);
        return min(d,stroke(float2(x,y),float2(9.95,0),float2(5.92,2.452)));
    }
    if (key == 8)
    {
        q.x = abs(q.x);
        float d = arcStroke(q+float2(0,10.7),19.55,float2(0,1),10.7);
        d = min(d,stroke(q,float2(16.35,0),float2(0,-11.75)));
        d = min(d,stroke(q,float2(0,-13.4),float2(0,15.35)));
        return min(d,stroke(q,float2(0,15.35),float2(3.5,11.95)));
    }
    q = float2(abs(.866*p.x-.5*p.y),.5*p.x+.866*p.y);
    float d = stroke(q,float2(0,-14.5),float2(0,14.6));
    d = min(d,stroke(q,float2(0,14.6),float2(2.25,11.35)));
    d = min(d,stroke(q,float2(0,.3),float2(5.55,3.45)));
    d = min(d,stroke(q,float2(5.55,3.45),float2(8.25,11)));
    return min(d,stroke(q,float2(8.25,11),float2(4.85,9.2)));
}

float soundGlyph(float2 p)
{
    float d = 99;
    [unroll] for (int k=0; k<5; k++)
    {
        float h = _Control.z>.5 ? 1. : 2.5 + 4.2*sin(.785398*k) + 1.28*sin(_Time.y*3.4+k*2.4);
        d = min(d, roundedBox(p-float2((k-2)*4.25,0),float2(.95,h),.9));
    }
    return d;
}

float resetGlyph(float2 p)
{
    float d = arcStroke(p,8.2,float2(1,0),-6.8);
    d = min(d,stroke(p,float2(-7,4.28),float2(-7.2,9.45)));
    d = min(d,stroke(p,float2(-7,4.28),float2(-1.7,4.28)));
    return d-.95;
}

// Composite opaque ink with fractional coverage over transparent black.
// Each layer preserves RGB premultiplied by the accumulated coverage.
float4 DrawHints(float2 uv)
{
    float4 c = 0;
    float scale = max(.01,min(_ScreenParams.x/700.,max(.68,_ScreenParams.y/900.)));
    float2 size = _ScreenParams.xy / scale;
    float2 at = uv * size;
    float aa = .67 / scale;
    float2 p = at - float2(size.x*.5,60);
    // Only the nearest slot is evaluated. Icon and digit work stays in the strip.
    [branch] if (abs(p.y)<42 && abs(p.x)<325)
    {
        int slot = (int)floor(p.x/65.+5.);
        int key = slot == 9 ? 0 : slot+1;
        p.x -= 65.*(slot-4.5);
        float chosen = _Control.x == key ? 1. : 0.;
        float hover = _Control.y == key ? 1. : 0.;
        float panel = roundedBox(p,float2(29,35),13);
        float mask = fillShape(panel,aa);
        float vertical = saturate(.5+p.y/70.);
        float3 border = lerp(float3(.51,.69,.8),float3(.21,.88,1.28),chosen);
        float3 glass = float3(.006,.015,.027)+float3(.008,.013,.018)*vertical;
        glass += float3(.013,.124,.185)*chosen*(.77+.39*vertical);
        glass += float3(.018,.044,.055)*hover;
        c = lerp(c,float4(glass,1),mask*(.91+.045*chosen));
        float rim = (.027+.02*hover+.11*chosen) * exp2(-abs(panel)*.39);
        c = lerp(c,float4(border,1),rim*mask);
        float outline = fillShape(abs(panel)-(.54+.29*chosen),aa);
        c = lerp(c,float4(border,1),outline*saturate(.34+.59*chosen+.25*hover));
        float3 ink = lerp(float3(.75,.86,.96),float3(.68,1.27,1.5),chosen);
        float weight = .94+.11*chosen+.12*saturate(aa-.68);
        if (p.y > -7)
        {
            float2 mark = p-float2(0,10);
            float icon = key == 0 ? characterGlyph(mark) : formGlyph(mark,key);
            c = lerp(c,float4(ink,1),fillShape(icon-weight,aa));
        }
        else
        {
            float number = digitGlyph(p+float2(0,17.25),key);
            c = lerp(c,float4(ink*(.93+.07*chosen),1),fillShape(number-weight*.88,aa));
        }
        float dash = roundedBox(p+float2(0,34.25),float2(9+2*_Surge,1.03),1);
        c = lerp(c,float4(ink,1),chosen*fillShape(dash,aa));
    }

    float2 tool = at-size+float2(52,51);
    [branch] if (abs(tool.y)<25 && tool.x>-79 && tool.x<25)
    {
        bool reset = tool.x < -27;
        if (reset) tool.x += 54;
        float d = length(tool)-21.5;
        float over = _Control.y == (reset ? 11 : 10) ? 1. : 0.;
        float3 ink = float3(.9,1.,1.07);
        c = lerp(c,float4(.005,.021,.043,1),.86*fillShape(d,aa));
        c = lerp(c,float4(ink,1),(.42+.54*over)*fillShape(abs(d)-.58,aa));
        float glyph = reset ? resetGlyph(tool) : soundGlyph(tool);
        c = lerp(c,float4(ink,1),fillShape(glyph,aa));
    }
    return c;
}
#endif
