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

// Five evenly spaced, single-stroke capitals below each action.
float keyLabel(float2 p, int key)
{
    if (key==0) return abs(roundedBox(p,float2(4,6.45),4));
    int column = clamp((int)floor(p.x/11+2.5),0,4);
    p.x -= (column-2)*11;
    float2 q = float2(p.x,abs(p.y));
    float bar = stroke(q,float2(-3.3,5.5),float2(3.3,5.5));
    float stem = stroke(p,float2(-3.3,-5.5),float2(-3.3,5.5));
    float middle = stroke(p,float2(-3.3,0),float2(3.3,0));
    if (column==0) // S
    {
        if (p.y<0) p = -p;
        float curve = arcStroke(p-float2(-.65,2.75),2.75,float2(-1,0),0);
        return min(curve,min(stroke(p,float2(-.65,5.5),float2(3.1,5.5)),
                             stroke(p,float2(-.65,0),float2(.65,0))));
    }
    if (key==1) // H I F T
    {
        if (column==1) return min(middle,stroke(abs(p),float2(3.3,0),float2(3.3,5.5)));
        if (column==2) return min(stroke(q,float2(-2.65,5.5),float2(2.65,5.5)),abs(p.x)+max(0,q.y-5.5));
        float top = stroke(p,float2(-3.3,5.5),float2(3.3,5.5));
        if (column==3) return min(stem,min(top,middle));
        return min(top,stroke(p,float2(0,-5.5),float2(0,5.5)));
    }
    if (column==1) // P
    {
        float bowl = arcStroke(p-float2(.55,2.75),2.75,float2(1,0),0);
        return min(min(stem,bowl),stroke(float2(p.x,abs(p.y-2.75)),float2(-3.3,2.75),float2(.55,2.75)));
    }
    if (column==2) // A
        return min(stroke(float2(abs(p.x),p.y),float2(0,5.5),float2(3.8,-5.5)),
                   stroke(p,float2(-2.45,-1.9),float2(2.45,-1.9)));
    if (column==3) // C
        return max(abs(roundedBox(p,float2(3.5,5.5),3.25)),min(p.x+1,4.7-abs(p.y)));
    return min(bar,min(stem,middle)); // E
}

float jumpGlyph(float2 p)
{
    p.x = abs(p.x);
    float arrow = min(stroke(p,float2(0,12),float2(8,4)),
                      stroke(p,float2(0,12),float2(0,-5)));
    float wave = stroke(p,float2(0,-10),float2(8,-10));
    wave = min(wave,stroke(p,float2(8,-10),float2(12,-8)));
    return min(arrow-.54,wave);
}

float dashGlyph(float2 p)
{
    // Two forward chevrons with a short, split wake.
    p.y = abs(p.y);
    float tip = stroke(p,float2(-4,10),float2(5,0));
    tip = min(tip,stroke(p,float2(5,10),float2(14,0)));
    float wake = stroke(p,float2(-15,0),float2(-1,0));
    wake = min(wake,stroke(p,float2(-11,5),float2(-5,5)));
    return min(tip-.55,wake);
}

float ballGlyph(float2 p)
{
    float d = abs(length(p)-11.35);
    d = min(d,arcStroke(p,7.85,float2(-.707107,.707107),6.65));
    return min(d,length(p-float2(-7.7,.1))-.19);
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
    // Keep centres and radii in step with WaterMorph.HitTest.
    [branch] if (abs(p.y)<42 && abs(p.x)<119)
    {
        int key = p.x < -32.5 ? 2 : p.x < 53.5 ? 1 : 0;
        p.x -= key==2 ? -75.5 : key==1 ? 10.5 : 86;
        float chosen = _Control.x == key ? 1. : 0.;
        float hover = _Control.y == key ? 1. : 0.;
        float panel = roundedBox(p,float2(key==0 ? 29 : 39.5,35),13);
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
            float icon = key==2 ? jumpGlyph(mark) : key==1 ? dashGlyph(mark) : ballGlyph(mark);
            c = lerp(c,float4(ink,1),fillShape(icon-weight,aa));
        }
        else
        {
            float label = keyLabel(p+float2(0,17.25),key);
            c = lerp(c,float4(ink*(.93+.07*chosen),1),fillShape(label-weight*.91,aa));
        }
        float dash = roundedBox(p+float2(0,34.25),float2(9+2*_Surge,1.03),1);
        c = lerp(c,float4(ink,1),chosen*fillShape(dash,aa));
    }

    float2 tool = at-size+float2(52,51);
    [branch] if (all(abs(tool)<25))
    {
        float d = length(tool)-21.5;
        float over = _Control.y == 11 ? 1. : 0.;
        float3 ink = float3(.9,1.,1.07);
        c = lerp(c,float4(.005,.021,.043,1),.86*fillShape(d,aa));
        c = lerp(c,float4(ink,1),(.42+.54*over)*fillShape(abs(d)-.58,aa));
        float glyph = resetGlyph(tool);
        c = lerp(c,float4(ink,1),fillShape(glyph,aa));
    }
    return c;
}
#endif
