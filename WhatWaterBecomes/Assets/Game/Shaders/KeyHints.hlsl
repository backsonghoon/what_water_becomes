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

float letterS(float2 p)
{
    if (p.y<0) p = -p;
    float curve = arcStroke(p-float2(-.65,2.75),2.75,float2(-1,0),0);
    return min(curve,min(stroke(p,float2(-.65,5.5),float2(3.1,5.5)),
                         stroke(p,float2(-.65,0),float2(.65,0))));
}

float letterA(float2 p)
{
    return min(stroke(float2(abs(p.x),p.y),float2(0,5.5),float2(3.8,-5.5)),
               stroke(p,float2(-2.45,-1.9),float2(2.45,-1.9)));
}

// The order here follows the raw W, A, S, D values in _MoveKeys.
float directionLabel(float2 p, int index)
{
    if (index==0) // W
    {
        p.x = abs(p.x);
        return min(stroke(p,float2(6,5.5),float2(3.7,-5.5)),
                   stroke(p,float2(3.7,-5.5),float2(0,2.5)));
    }
    if (index==1) return letterA(p);
    if (index==2) return letterS(p);
    float stem = stroke(p,float2(-3.5,-5.5),float2(-3.5,5.5));
    float bar = stroke(float2(p.x,abs(p.y)),float2(-3.5,5.5),float2(-1,5.5));
    return min(min(stem,bar),arcStroke(p+float2(1,0),5.5,float2(1,0),0)); // D
}

float keyLabel(float2 p, bool dash)
{
    int column = clamp((int)floor(p.x/11+2.5),0,4);
    p.x -= (column-2)*11;
    float2 q = float2(p.x,abs(p.y));
    float bar = stroke(q,float2(-3.3,5.5),float2(3.3,5.5));
    float stem = stroke(p,float2(-3.3,-5.5),float2(-3.3,5.5));
    float middle = stroke(p,float2(-3.3,0),float2(3.3,0));
    if (column==0) return letterS(p);
    if (dash) // H I F T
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
    if (column==2) return letterA(p);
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

float spinGlyph(float2 p)
{
    if (p.y<0)
    {
        p = (p+float2(0,15))/1.3;
        float stem = stroke(p,float2(1,-5.5),float2(1,5.5));
        float cap = stroke(p,float2(1,5.5),float2(-2.7,2.5));
        return 1.3*min(min(stem,cap),stroke(p,float2(-2.7,-5.5),float2(4.2,-5.5)));
    }
    p.y -= 14;
    float2 axis = float2(.8,-.6);
    if (dot(p,axis)<0) p = -p;
    float sweep = arcStroke(p,9,axis,2.4);
    float tip = min(stroke(p,float2(7.1,5.5),float2(6.4,.1)),
                    stroke(p,float2(7.1,5.5),float2(12.3,4.5)));
    return min(sweep,tip)-.2;
}

float jetGlyph(float2 p)
{
    if (p.y<0)
    {
        p = (p+float2(0,15))/1.3;
        float hook = arcStroke(p-float2(0,1.95),3.55,float2(.36,.93295),-1.32);
        float slope = stroke(p,float2(2.61,-.46),float2(-3.55,-5.5));
        return 1.3*min(hook,min(slope,stroke(p,float2(-3.55,-5.5),float2(3.7,-5.5))));
    }
    p.y = abs(p.y-14);
    float core = stroke(p,float2(-11,0),float2(9,0));
    float rim = stroke(p,float2(-9,3.4),float2(3.5,6.4));
    float spray = min(length(p-float2(9,8))-.58,length(p-float2(13,3))-.35);
    return min(min(core-.56,rim-.25),spray);
}

// Same dark backplate, margin and text scale as PCGameKit's FPS overlay.
// All key geometry uses bottom-left panel coordinates, including pointer hits.
float4 movementPanel(float2 pixel, float unit)
{
    float2 at = pixel/unit-16;
    float aa = .68/unit;
    float plate = roundedBox(at-float2(185,47),float2(185,47),5);
    float4 c = float4(.003,.008,.014,1)*(.93*fillShape(plate,aa));
    float divider = roundedBox(at-float2(140,47),float2(.55,34),.5);
    c = lerp(c,float4(.47,.66,.78,1),.28*fillShape(divider,aa));

    bool upper = at.y>47;
    float4 key = upper ? _JumpKey : _DashKey;
    float2 p = at-key.xy;
    float held = 0, over = 0, mark = 0;
    float2 extent = key.zw;
    bool action = at.x>140;
    if (at.x>265.5)
    {
        bool jet = at.x>314.5;
        key = jet ? _JetKey : _SpinKey;
        p = at-key.xy;
        extent = key.zw;
        held = jet ? _Pouring : _Spinning;
        over = _Control.z==(jet ? 4 : 3) ? 1 : 0;
        mark = jet ? jetGlyph(p) : spinGlyph(p);
    }
    else if (action)
    {
        held = upper ? _Control.x : _Control.y;
        over = _Control.z==(upper ? 2 : 1) ? 1 : 0;
        if (p.x < -16)
        {
            float2 icon = (p+float2(33,0))/.72;
            mark = (upper ? jumpGlyph(icon) : dashGlyph(icon))*.72;
        }
        else mark = keyLabel(p-float2(13,0),!upper);
    }
    else
    {
        int column = upper ? 1 : clamp((int)floor((at.x-7.5)/41),0,2);
        int index = upper ? 0 : column+1;
        p.x = at.x-(28+41*column);
        extent.x = 18;
        held = _MoveKeys[index];
        mark = directionLabel(p/1.17,index)*1.17;
    }

    float d = roundedBox(p,extent,5);
    float3 accent = float3(.25,.87,1.);
    float3 face = lerp(float3(.035,.065,.09)+over*.055,accent,held);
    float3 edge = lerp(float3(.30,.47,.58),accent,max(held,over));
    float3 ink = lerp(float3(.88,.95,1.),float3(.004,.026,.043),held);
    float mask = fillShape(d,aa);
    c = lerp(c,float4(face,1),mask);
    c = lerp(c,float4(edge,1),fillShape(abs(d)-.55,aa)*(.53+.4*over));
    float weight = (action ? .91 : 1.12)+.14*held+.18*max(0,aa-.68);
    return lerp(c,float4(ink,1),mask*fillShape(mark-weight,aa));
}

float4 DrawHints(float2 uv)
{
    float2 pixel = uv*_ScreenParams.xy;
    // Discard the empty part of the overlay before evaluating the key strokes.
    float unit = clamp(floor(_ScreenParams.y/64.),14.,32.)/16.;
    unit = max(.01,min(unit,min(_ScreenParams.x/400.,_ScreenParams.y/200.)));
    float4 c = 0;
    [branch] if (all(pixel < float2(388,112)*unit))
        c = movementPanel(pixel,unit);

    return c;
}
#endif
